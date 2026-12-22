#!/usr/bin/env bash
set -euo pipefail

readonly audiveris_version="5.10.2"
readonly audiveris_package="Audiveris-${audiveris_version}-ubuntu24.04-x86_64.deb"
readonly audiveris_url="https://github.com/Audiveris/audiveris/releases/download/${audiveris_version}/${audiveris_package}"
readonly audiveris_sha256="cadb9fafc0be228718c2fbef2e802e04787241150398714251b00c51e31b5198"
readonly pdfbox_version="3.0.8"
readonly jbig2_version="3.0.5"
readonly pdfbox_sha512="768847238f683568507bf73570a2b6fedcbe58b25c7b4f97fba536ba110b290fe96ba065aed58629d41fb94857d76bc1978c2f31d294b553c69f287f71ee9600"
readonly jbig2_sha512="c527df3dbe7069314c683f5ede8b01af21932bb5c7f413c13b4f5b60162e48ab779f074c636598705b52546387ad19414f81541fadabfcaeed13ce7eb3d23e8b"
readonly tessdata_version="4.1.0"
readonly tessdata_file="eng.traineddata"
readonly tessdata_sha256="daa0c97d651c19fba3b25e81317cd697e9908c8208090c94c3905381c23fc047"

repo_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
readonly repo_root
readonly tools_directory="${repo_root}/.tools"
readonly audiveris_directory="${tools_directory}/audiveris-${audiveris_version}"
readonly local_audiveris="${audiveris_directory}/opt/audiveris/bin/Audiveris"
readonly local_oemer="${tools_directory}/oemer/venv/bin/oemer"
readonly pdfbox_directory="${tools_directory}/pdfbox-${pdfbox_version}"
readonly tessdata_directory="${tools_directory}/tessdata-${tessdata_version}"

require_command() {
    local command_name="$1"
    if ! command -v "${command_name}" >/dev/null 2>&1; then
        echo "Cannot start PianoMapper: '${command_name}' is required." >&2
        exit 1
    fi
}

start_postgres() {
    require_command docker
    if ! docker compose version >/dev/null 2>&1; then
        echo "Cannot start PianoMapper: the Docker Compose plugin is required." >&2
        exit 1
    fi

    echo "Starting PianoMapper PostgreSQL..."
    docker compose up --detach --wait postgres
}

install_audiveris() {
    if [[ "$(uname -s)" != "Linux" || "$(uname -m)" != "x86_64" ]]; then
        echo "Automatic Audiveris installation supports Linux x86_64 only." >&2
        echo "Install Audiveris manually and set Omr__AudiverisExecutable to its launcher path." >&2
        exit 1
    fi

    require_command ar
    require_command curl
    require_command sha256sum
    require_command tar
    require_command unzstd

    mkdir -p "${tools_directory}"
    installer_temporary_directory="$(mktemp -d "${tools_directory}/.audiveris-install.XXXXXX")"
    trap cleanup_installer EXIT

    local package_path="${installer_temporary_directory}/${audiveris_package}"
    echo "Installing Audiveris ${audiveris_version} (one-time download, about 68 MiB)..."
    curl --fail --location --show-error --output "${package_path}" "${audiveris_url}"
    printf '%s  %s\n' "${audiveris_sha256}" "${package_path}" | sha256sum --check

    (
        cd "${installer_temporary_directory}"
        ar x "${package_path}" data.tar.zst
    )
    mkdir -p "${audiveris_directory}"
    tar --extract \
        --use-compress-program=unzstd \
        --file "${installer_temporary_directory}/data.tar.zst" \
        --directory "${audiveris_directory}"

    if [[ ! -x "${local_audiveris}" ]]; then
        echo "Audiveris installation did not contain the expected launcher." >&2
        exit 1
    fi

    echo "Audiveris installed at ${local_audiveris}."
    cleanup_installer
    trap - EXIT
}

cleanup_installer() {
    if [[ -n "${installer_temporary_directory:-}" && -d "${installer_temporary_directory}" ]]; then
        rm -rf -- "${installer_temporary_directory}"
    fi
}

install_pdfbox() {
    local pdfbox_jar="pdfbox-app-${pdfbox_version}.jar"
    local jbig2_jar="jbig2-imageio-${jbig2_version}.jar"
    if [[ -f "${pdfbox_directory}/${pdfbox_jar}" && -f "${pdfbox_directory}/${jbig2_jar}" ]]; then
        return
    fi

    require_command curl
    require_command sha512sum
    mkdir -p "${tools_directory}"
    installer_temporary_directory="$(mktemp -d "${tools_directory}/.pdfbox-install.XXXXXX")"
    trap cleanup_installer EXIT
    echo "Installing PDFBox ${pdfbox_version} for AI PDF review..."
    curl --fail --location --show-error --output "${installer_temporary_directory}/${pdfbox_jar}" \
        "https://archive.apache.org/dist/pdfbox/${pdfbox_version}/${pdfbox_jar}"
    curl --fail --location --show-error --output "${installer_temporary_directory}/${jbig2_jar}" \
        "https://repo.maven.apache.org/maven2/org/apache/pdfbox/jbig2-imageio/${jbig2_version}/${jbig2_jar}"
    printf '%s  %s\n' "${pdfbox_sha512}" "${installer_temporary_directory}/${pdfbox_jar}" | sha512sum --check
    printf '%s  %s\n' "${jbig2_sha512}" "${installer_temporary_directory}/${jbig2_jar}" | sha512sum --check
    mkdir -p "${pdfbox_directory}"
    mv "${installer_temporary_directory}/${pdfbox_jar}" "${pdfbox_directory}/${pdfbox_jar}"
    mv "${installer_temporary_directory}/${jbig2_jar}" "${pdfbox_directory}/${jbig2_jar}"
    cleanup_installer
    trap - EXIT
}

# Audiveris needs this data to read printed words such as "Grave". The app works without it, so a failed download is
# reported to the caller instead of stopping the start.
install_tessdata() {
    if [[ -f "${tessdata_directory}/${tessdata_file}" ]]; then
        return
    fi

    mkdir -p "${tools_directory}"
    installer_temporary_directory="$(mktemp -d "${tools_directory}/.tessdata-install.XXXXXX")"
    trap cleanup_installer EXIT
    local download="${installer_temporary_directory}/${tessdata_file}"
    local status=0
    echo "Installing English text recognition data for Audiveris (one-time download, about 23 MB)..."
    curl --fail --location --show-error --connect-timeout 10 --output "${download}" \
        "https://github.com/tesseract-ocr/tessdata/raw/${tessdata_version}/${tessdata_file}" &&
        printf '%s  %s\n' "${tessdata_sha256}" "${download}" | sha256sum --check &&
        mkdir -p "${tessdata_directory}" &&
        mv "${download}" "${tessdata_directory}/${tessdata_file}" || status=$?
    cleanup_installer
    trap - EXIT
    return "${status}"
}

# Optional AI image review settings (AiScoreReview__* variables; learners bring their own OpenRouter key) kept outside the
# repository. Without the file, startup is unchanged. A variable already set in the environment, for example
# `AiScoreReview__Enabled=false make`, wins over the file. Only the file name is printed, never a value.
load_ai_review_settings() {
    local settings_file="${XDG_CONFIG_HOME:-${HOME}/.config}/pianomapper-ai.env"
    if [[ ! -f "${settings_file}" ]]; then
        return
    fi

    # `export -p` prints `declare -x NAME="value"`, which would declare locals inside this function, so restore them
    # with `export` instead.
    local preset_variables
    preset_variables="$(export -p | sed -n -e 's/^declare -x \(AiScoreReview__\)/export \1/p' \
        -e 's/^declare -x \(Omr__\)/export \1/p')"
    echo "Loading AI review settings from ${settings_file}"
    set -a
    # shellcheck source=/dev/null
    . "${settings_file}"
    set +a
    eval "${preset_variables}"
}

run_aot_release=false
if [[ "${1:-}" == "--aot" ]]; then
    run_aot_release=true
    shift
fi

cd "${repo_root}"

load_ai_review_settings

prebuilt=false
if [[ -z "${ConnectionStrings__PianoMapper:-}" ]]; then
    if [[ "${run_aot_release}" == false && "$#" -eq 0 ]]; then
        # PostgreSQL and the normal development build are independent, but both must succeed before the server starts.
        dotnet build PianoMapper.Server/PianoMapper.Server.csproj &
        build_pid=$!
        trap 'kill "${build_pid}" 2>/dev/null || true; wait "${build_pid}" 2>/dev/null || true' EXIT
        start_postgres
        wait "${build_pid}"
        trap - EXIT
        prebuilt=true
    else
        start_postgres
    fi
fi

audiveris_executable="${Omr__AudiverisExecutable:-}"
if [[ -z "${audiveris_executable}" ]]; then
    if command -v audiveris >/dev/null 2>&1; then
        audiveris_executable="audiveris"
    else
        if [[ ! -x "${local_audiveris}" ]]; then
            install_audiveris
        fi
        audiveris_executable="${local_audiveris}"
    fi
fi

if ! command -v "${audiveris_executable}" >/dev/null 2>&1; then
    echo "Could not find Audiveris at '${audiveris_executable}'." >&2
    exit 1
fi

export Omr__AudiverisExecutable="${audiveris_executable}"

if [[ -z "${TESSDATA_PREFIX:-}" ]]; then
    if install_tessdata; then
        export TESSDATA_PREFIX="${tessdata_directory}"
    else
        echo "Could not install the text recognition data. Scores are imported without reading printed words." >&2
    fi
fi

if [[ "${AiScoreReview__Enabled:-false}" == true ]]; then
    if [[ -z "${Omr__PdfRendererClassPath:-}" ]]; then
        install_pdfbox
        export Omr__PdfRendererClassPath="${pdfbox_directory}/pdfbox-app-${pdfbox_version}.jar:${pdfbox_directory}/jbig2-imageio-${jbig2_version}.jar"
    fi
    if [[ -z "${Omr__JavaExecutable:-}" ]]; then
        resolved_audiveris="$(command -v "${audiveris_executable}")"
        bundled_java="$(dirname "$(readlink -f "${resolved_audiveris}")")/../lib/runtime/bin/java"
        if [[ -x "${bundled_java}" ]]; then
            export Omr__JavaExecutable="${bundled_java}"
        elif command -v java >/dev/null 2>&1; then
            export Omr__JavaExecutable="$(command -v java)"
        else
            echo "AI review of PDFs is unavailable: Java was not found."
        fi
    fi
fi

# The alternate recognizer is optional and never installed implicitly: it is used only when scripts/install-oemer.sh has
# created the repo-local copy, or when Omr__OemerExecutable is already set.
if [[ -z "${Omr__OemerExecutable:-}" && -x "${local_oemer}" ]]; then
    export Omr__OemerExecutable="${local_oemer}"
fi

if [[ "${run_aot_release}" == true ]]; then
    exec "${repo_root}/scripts/publish-aot.sh" --run "$@"
fi

# The server needs the .NET development certificate for HTTPS. Creates one when it is missing or expired (yearly).
dotnet dev-certs https --quiet

if [[ "${prebuilt}" == true ]]; then
    exec dotnet run --project PianoMapper.Server/PianoMapper.Server.csproj --no-build
fi

exec dotnet run --project PianoMapper.Server/PianoMapper.Server.csproj "$@"
