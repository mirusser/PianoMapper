#!/usr/bin/env bash
# Hosts the browser app on AWS as a static HTTPS site, as deploy/aws/site.yaml describes. The site passes image import on to
# the server at home, which has scripts of its own in deploy/home.
#
# Usage: scripts/deploy-aws.sh setup|upload|remove
#   setup   creates or updates the AWS resources and prints the site's address
#   upload  puts the build from `make publish-release` online
#   remove  deletes the site and everything else setup created
#
# The first setup needs SERVER_DOMAIN and PROXY_SECRET. Each one also reads PRICING_PLAN, DOMAIN_NAME, HOSTED_ZONE_ID and
# ALERT_EMAIL. One that is not set keeps its current value. See docs/deployment.md.
set -euo pipefail

readonly stack_name="pianomapper"
# CloudFront takes its certificates, web ACLs and pricing plans from this Region only.
readonly region="us-east-1"

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
readonly repo_root

fail() {
    echo "$1" >&2
    exit 1
}

# Names the account first: the credentials in use may belong to another one than you think.
confirm() {
    account="$(aws sts get-caller-identity --query Account --output text)"
    echo "AWS account ${account}: $1"
    local answer=""
    read -r -p "Type yes to continue: " answer || true
    [[ "${answer}" == "yes" ]] || fail "Nothing was changed."
}

stack_status() {
    aws cloudformation describe-stacks --region "${region}" --stack-name "${stack_name}" \
        --query "Stacks[0].StackStatus" --output text 2>/dev/null || true
}

stack_output() {
    aws cloudformation describe-stacks --region "${region}" --stack-name "${stack_name}" \
        --query "Stacks[0].Outputs[?OutputKey=='$1'].OutputValue | [0]" --output text
}

delete_stack() {
    aws cloudformation delete-stack --region "${region}" --stack-name "${stack_name}"
    aws cloudformation wait stack-delete-complete --region "${region}" --stack-name "${stack_name}"
}

# An account has one identity provider for GitHub. This stack creates it unless something else already did.
must_create_oidc_provider() {
    ! aws iam get-open-id-connect-provider --open-id-connect-provider-arn \
        "arn:aws:iam::${account}:oidc-provider/token.actions.githubusercontent.com" >/dev/null 2>&1 ||
        aws cloudformation describe-stack-resource --region "${region}" --stack-name "${stack_name}" \
            --logical-resource-id GitHubOidcProvider >/dev/null 2>&1
}

setup() {
    confirm "create or update the ${stack_name} stack"

    local current
    current="$(stack_status)"
    [[ -n "${current}" && "${current}" != "ROLLBACK_COMPLETE" || -n "${SERVER_DOMAIN:-}" && -n "${PROXY_SECRET:-}" ]] ||
        fail "The first setup needs the server's address in SERVER_DOMAIN and its secret in PROXY_SECRET. See deploy/home/README.md."

    # A stack whose creation failed cannot be updated, only deleted.
    if [[ "${current}" == "ROLLBACK_COMPLETE" ]]; then
        echo "Deleting what the failed setup left behind..."
        delete_stack
    fi

    local parameters=("CreateGitHubOidcProvider=$(must_create_oidc_provider && echo true || echo false)")
    [[ -v PRICING_PLAN ]] && parameters+=("PricingPlan=${PRICING_PLAN}")
    [[ -v DOMAIN_NAME ]] && parameters+=("DomainName=${DOMAIN_NAME}")
    [[ -v HOSTED_ZONE_ID ]] && parameters+=("HostedZoneId=${HOSTED_ZONE_ID}")
    [[ -v ALERT_EMAIL ]] && parameters+=("AlertEmail=${ALERT_EMAIL}")
    [[ -n "${SERVER_DOMAIN:-}" ]] && parameters+=("ServerDomainName=${SERVER_DOMAIN}")
    [[ -n "${PROXY_SECRET:-}" ]] && parameters+=("ProxySecret=${PROXY_SECRET}")

    echo "Setting up the AWS resources. The first time takes a few minutes..."
    if ! aws cloudformation deploy --region "${region}" --stack-name "${stack_name}" \
        --template-file "${repo_root}/deploy/aws/site.yaml" --capabilities CAPABILITY_IAM --no-fail-on-empty-changeset \
        --parameter-overrides "${parameters[@]}"; then
        aws cloudformation describe-stack-events --region "${region}" --stack-name "${stack_name}" \
            --query "StackEvents[?contains(ResourceStatus, 'FAILED')].[LogicalResourceId, ResourceStatusReason]" \
            --output text >&2 || true
        fail "Setup failed. If FreePlan is the first failure, run it again with PRICING_PLAN=pay-as-you-go."
    fi

    echo "Site: $(stack_output SiteUrl)"
    echo "GitHub variable AWS_DEPLOY_ROLE_ARN: $(stack_output DeployRoleArn)"
}

upload() {
    local published="${repo_root}/Pianoer.Server/bin/Release/net11.0/publish-aot/wwwroot"
    [[ -f "${published}/index.html" ]] || fail "There is no build to upload. Run: make publish-release"

    local bucket
    bucket="s3://$(stack_output BucketName)"

    staging="$(mktemp -d)"
    trap 'rm -rf "${staging}"' EXIT

    mkdir -p "${staging}/framework/_framework" "${staging}/site"
    cp -R "${published}/." "${staging}/site"

    # A fingerprint in the name means that the file never changes. CloudFront compresses nothing over 10 MB, and
    # dotnet.native is 28 MB, so the framework goes up as the Brotli copies the build already made.
    local compressed name
    while IFS= read -r compressed; do
        name="$(basename "${compressed}" .br)"
        mv "${compressed}" "${staging}/framework/_framework/${name}"
        rm "${staging}/site/_framework/${name}"
    done < <(find "${staging}/site/_framework" -regextype posix-extended -regex '.*\.[a-z0-9]{10}\.(wasm|js|dat)\.br')
    find "${staging}/site" \( -name '*.br' -o -name '*.gz' \) -delete

    # The page goes last: by then the bucket has every new framework file it asks for.
    echo "Uploading the site..."
    local permanent="public, max-age=31536000, immutable"
    copy_to_bucket framework --include "*.wasm" --content-type application/wasm --content-encoding br --cache-control "${permanent}"
    copy_to_bucket framework --include "*.js" --content-type text/javascript --content-encoding br --cache-control "${permanent}"
    copy_to_bucket framework --include "*.dat" --content-type application/octet-stream --content-encoding br --cache-control "${permanent}"
    # The sample recordings stay the same; their attribution can change between releases.
    copy_to_bucket site --include "audio/*.mp3" --cache-control "${permanent}"
    # As on Pianoer.Server (StaticAssetCachePolicy). CloudFront itself then keeps them for a second at most.
    copy_to_bucket site --include "*" --exclude "audio/*.mp3" --cache-control no-cache
    copy_to_bucket site --include "*.webmanifest" --content-type application/manifest+json --cache-control no-cache
    copy_to_bucket site --include "*.woff2" --content-type font/woff2 --cache-control no-cache

    # Everything is uploaded, so this only deletes what earlier versions left.
    cp -R "${staging}/framework/." "${staging}/site"
    aws s3 sync "${staging}/site" "${bucket}" --region "${region}" --delete --size-only --only-show-errors

    echo "Online: $(stack_output SiteUrl)"
}

# copy_to_bucket <staging directory> --include <pattern> <headers...>
copy_to_bucket() {
    aws s3 cp "${staging}/$1" "${bucket}" --region "${region}" --recursive --only-show-errors --exclude "*" "${@:2}"
}

remove() {
    confirm "delete the ${stack_name} site and everything else setup created"

    # CloudFormation deletes only an empty bucket. A setup that failed has none, and neither has a remove that is repeated.
    local bucket
    bucket="$(stack_output BucketName)"
    if [[ "${bucket}" != "None" ]] && aws s3api head-bucket --region "${region}" --bucket "${bucket}" >/dev/null 2>&1; then
        aws s3 rm "s3://${bucket}" --region "${region}" --recursive --only-show-errors
    fi

    echo "Deleting the AWS resources. CloudFront takes a few minutes..."
    delete_stack
    echo "Everything on AWS is deleted."
}

case "${1:-}" in
    setup) setup ;;
    upload) upload ;;
    remove) remove ;;
    *) fail "Usage: scripts/deploy-aws.sh setup|upload|remove" ;;
esac
