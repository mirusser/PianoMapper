#!/usr/bin/env bash
# Measures how fast a 10 MB upload and the import of one PDF are at a public address of the server.
#
# Usage: PROXY_SECRET=... bash measure.sh https://NAME.TAILNET.ts.net SCORE.pdf
#
# deploy/home/README.md shows how to read the secret. At the site's own CloudFront address, leave it out: CloudFront adds it.
set -euo pipefail

readonly address="${1:?Usage: PROXY_SECRET=... bash measure.sh ADDRESS SCORE.pdf}"
readonly pdf="${2:?Usage: PROXY_SECRET=... bash measure.sh ADDRESS SCORE.pdf}"

work="$(mktemp --directory)"
trap 'rm -rf "${work}"' EXIT

# What CloudFront adds. In a file, because everybody on this computer can see the arguments of a running command.
if [[ -n "${PROXY_SECRET:-}" ]]; then
    printf '%s\n' "X-PianoMapper-Proxy-Secret: ${PROXY_SECRET}" "CloudFront-Forwarded-Proto: https" >"${work}/headers"
else
    : >"${work}/headers"
fi

# request <curl arguments...>: prints the status, the seconds in total and the upload speed in bytes a second. It asks a
# public name server, because a computer in the same tailnet would get the VM's private address and bypass Funnel.
request() {
    curl --silent --show-error --max-time 600 --doh-url https://1.1.1.1/dns-query --header "@${work}/headers" --output "${work}/answer" \
        --write-out '%{http_code} %{time_total} %{speed_upload}' "$@"
}

# post <file>
post() {
    request --request POST --header "Content-Type: application/pdf" --header "X-PianoMapper-Source-Name: test.pdf" \
        --header "X-PianoMapper-Allow-Delayed-Answer: 1" --header "Expect:" --data-binary "@$1" "${address}/api/score-images/convert"
}

for _ in 1 2 3; do
    read -r status seconds _ <<<"$(request "${address}/api/score-images/capabilities")"
    [[ "${status}" == "200" ]] || { echo "${address} answers with status ${status} instead of 200." >&2; exit 1; }
    echo "Small request: ${seconds} seconds"
done

# The server reads all of it before it sees that this is no PDF, and answers with 422.
head --bytes 10M /dev/urandom >"${work}/upload"
read -r status seconds speed <<<"$(post "${work}/upload")"
[[ "${status}" == "422" ]] || { echo "The upload ended with status ${status} instead of 422." >&2; exit 1; }
echo "10 MB upload: ${seconds} seconds, $(awk -v speed="${speed}" 'BEGIN {printf "%.1f", speed * 8 / 1000000}') Mbit/s"

# An answer that took longer than 20 seconds has the real status in its text.
read -r status seconds _ <<<"$(post "${pdf}")"
if [[ "${status}" != "200" ]] || grep --quiet --max-count 1 --text '^ *{"statusCode":' "${work}/answer" &&
    ! grep --quiet --text '^ *{"statusCode":200,' "${work}/answer"; then
    echo "The import failed with status ${status} after ${seconds} seconds: $(head --bytes 60 "${work}/answer" | tr -cd '[:print:]')" >&2
    exit 1
fi
echo "Import of $(basename "${pdf}"): ${seconds} seconds"
