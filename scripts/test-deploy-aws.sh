#!/usr/bin/env bash
# Rehearses scripts/deploy-aws.sh on AWS Emulator, a local stand-in for AWS that runs in Docker: sets the site up,
# publishes the current build twice, checks what a browser gets, and removes everything. It cannot reach a real account, nor
# the server at home, so the server's image is tried by itself.
#
# Usage: make publish-release && scripts/test-deploy-aws.sh
set -euo pipefail

readonly image="pianomapper-aws-emulator"
readonly container="pianomapper-aws-emulator"
readonly server="pianomapper-rehearsal-server"
readonly port="${AWS_EMULATOR_PORT:-9297}"

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
readonly repo_root
readonly published="PianoMapper.Server/bin/Release/net11.0/publish-aot"

fail() {
    echo "FAILED: $1" >&2
    exit 1
}

expect() {
    [[ "$2" == *"$3"* ]] || fail "$1: expected '$3' in: $2"
    echo "ok: $1"
}

[[ -f "${repo_root}/${published}/wwwroot/index.html" ]] || fail "There is no build. Run: make publish-release"

work="$(mktemp -d)"
trap 'docker stop "${container}" "${server}" >/dev/null 2>&1 || true; rm -rf "${work}"' EXIT

# Always the emulator's latest release, as its documentation asks.
docker build --quiet --pull --no-cache --tag "${image}" - >/dev/null <<'DOCKERFILE'
FROM public.ecr.aws/amazonlinux/amazonlinux:2023-minimal
RUN curl -fsSLo /tmp/aws-emulator.rpm \
        "https://downloads.aws.com/aws-emulator/packages/aws-emulator/LTS/latest/aws-emulator-$(uname -m).rpm" \
    && rpm -i /tmp/aws-emulator.rpm && rm /tmp/aws-emulator.rpm
ENV HOME=/home/emulator PATH=/opt/aws-emulator/bin:$PATH
ENTRYPOINT ["aws-emulator"]
DOCKERFILE

# The host's network, because every distribution gets a port of its own. It listens on 127.0.0.1 only.
readonly files="${work}/emulator/${port}"
mkdir -p "${files}"
docker run --detach --rm --name "${container}" --network host --user "$(id -u):$(id -g)" \
    --cap-drop ALL --security-opt no-new-privileges --read-only --env EMULATOR_TELEMETRY=off \
    --volume "${files}:/home/emulator/.aws/emulator/${port}" "${image}" -b 127.0.0.1 -p "${port}" >/dev/null

# From here on the AWS CLI knows only the emulator and the keys it made up for this run.
unset AWS_ACCESS_KEY_ID AWS_SECRET_ACCESS_KEY AWS_SESSION_TOKEN AWS_PROFILE AWS_DEFAULT_PROFILE AWS_ROLE_ARN \
    AWS_WEB_IDENTITY_TOKEN_FILE AWS_CONTAINER_CREDENTIALS_RELATIVE_URI AWS_CONTAINER_CREDENTIALS_FULL_URI
export AWS_ENDPOINT_URL="https://127.0.0.1:${port}" AWS_CONFIG_FILE="${files}/config" AWS_PAGER="" \
    AWS_SHARED_CREDENTIALS_FILE="${files}/emulator_credentials" AWS_CA_BUNDLE="${files}/ca.pem" \
    AWS_EC2_METADATA_DISABLED=true AWS_REGION=us-east-1

for _ in {1..30}; do
    curl -sf --cacert "${AWS_CA_BUNDLE}" "${AWS_ENDPOINT_URL}/__admin/health" >/dev/null 2>&1 && break
    sleep 1
done
expect "the account is the emulator's" "$(aws sts get-caller-identity --query Account --output text)" "000000000000"

# The emulator does not know the FreePlan resource yet, so the rehearsal leaves it out. It also mixes up the ARN of an
# identity provider that a stack creates, so the account gets GitHub's beforehand.
readonly samples="PianoMapper.Tests/Fixtures/ai-score-import"
mkdir -p "${work}/scripts" "${work}/deploy/aws" "${work}/${published}"
cp "${repo_root}/scripts/deploy-aws.sh" "${work}/scripts"
sed '/^  FreePlan:$/,/^$/d' "${repo_root}/deploy/aws/site.yaml" >"${work}/deploy/aws/site.yaml"
cp -R "${repo_root}/${published}/." "${work}/${published}"
aws iam create-open-id-connect-provider --url https://token.actions.githubusercontent.com \
    --client-id-list sts.amazonaws.com >/dev/null
readonly deploy="${work}/scripts/deploy-aws.sh"

# An address that no server has: to a visitor, that is the PC at home while it is off.
readonly secret="0123456789abcdef0123456789abcdef"
SERVER_DOMAIN=server.invalid PROXY_SECRET="${secret}" "${deploy}" setup <<<yes
"${deploy}" upload

output() {
    aws cloudformation describe-stacks --stack-name pianomapper --output text \
        --query "Stacks[0].Outputs[?OutputKey=='$1'].OutputValue"
}
site="$(output SiteUrl)"
bucket="$(output BucketName)"
request() {
    curl -s --cacert "${AWS_CA_BUNDLE}" "$@"
}

page="$(request -i "${site}/")"
expect "the page opens" "${page}" " 200"
expect "the page is the published one" "${page}" "$(head -n 1 "${repo_root}/${published}/wwwroot/index.html")"
expect "the content security policy is sent" "${page,,}" "content-security-policy: default-src 'self'"
expect "the page is asked for again on every visit" "${page,,}" "cache-control: no-cache"

native="$(basename "${repo_root}/${published}"/wwwroot/_framework/dotnet.native.*.wasm)"
headers="$(request -o "${work}/native.br" -D - -H "Accept-Encoding: br" "${site}/_framework/${native}")"
expect "the runtime is sent as Brotli" "${headers,,}" "content-encoding: br"
expect "the runtime is WebAssembly" "${headers,,}" "content-type: application/wasm"
cmp "${work}/native.br" "${repo_root}/${published}/wwwroot/_framework/${native}.br"

expect "with the server off, an import gets the error page the app knows" \
    "$(request -o /dev/null -w '%{http_code} %{content_type}' -X POST --data-binary x "${site}/api/score-images/convert")" \
    "502 text/html"
expect "the bucket itself is closed" \
    "$(request -o /dev/null -w '%{http_code}' "${AWS_ENDPOINT_URL}/${bucket}/index.html")" "403"

# What the VM at home runs, and what CloudFront adds to a request.
docker build --quiet --tag "${server}" --file "${repo_root}/deploy/aws/server/Dockerfile" "${repo_root}/${published}" >/dev/null
docker run --detach --rm --name "${server}" --publish 127.0.0.1::8080 --cap-drop ALL \
    --security-opt no-new-privileges --env ScoreImports__ProxySecret="${secret}" "${server}" >/dev/null
address="$(docker port "${server}" 8080)"
import_sample() {
    curl -s -o /dev/null -w '%{http_code} %{content_type}' --retry 20 --retry-delay 1 --retry-all-errors --max-time 60 \
        --header "X-Forwarded-Host: example.cloudfront.net" --header "CloudFront-Forwarded-Proto: https" \
        --header "X-PianoMapper-Visitor-Address: 203.0.113.7" --header "X-PianoMapper-Proxy-Secret: $2" \
        --header "Content-Type: image/png" --header "X-PianoMapper-Source-Name: sample.png" --header "Origin: $1" \
        --data-binary "@${repo_root}/${samples}/clean.png" "http://${address}/api/score-images/convert"
}
expect "the server imports an image" "$(import_sample https://example.cloudfront.net "${secret}")" \
    "200 application/vnd.recordare.musicxml"
expect "but not for another website" "$(import_sample https://example.com "${secret}")" "403"
expect "and not past the site's web firewall" "$(import_sample https://example.cloudfront.net wrong)" "403"

# The next version: one framework file has another fingerprint, and one file changed.
mv "${work}/${published}/wwwroot/_framework/${native}" "${work}/${published}/wwwroot/_framework/dotnet.native.0123456789.wasm"
mv "${work}/${published}/wwwroot/_framework/${native}.br" "${work}/${published}/wwwroot/_framework/dotnet.native.0123456789.wasm.br"
echo "second version" >"${work}/${published}/wwwroot/index.html"
"${deploy}" upload
sleep 2
expect "an update is online at once" "$(request "${site}/")" "second version"
runtimes="$(aws s3 ls "s3://${bucket}/_framework/" | grep -o 'dotnet\.native\..*\.wasm')"
[[ "${runtimes}" == "dotnet.native.0123456789.wasm" ]] || fail "the old runtime was not deleted: ${runtimes}"
echo "ok: the old version's files are gone"

"${deploy}" remove <<<yes
expect "nothing is left" "[$(aws s3 ls)$(aws cloudfront list-distributions --query 'DistributionList.Items[].Id' --output text)]" "[None]"
echo "The rehearsal passed."
