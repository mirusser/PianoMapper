#!/usr/bin/env bash
# Sets up PianoMapper.Server inside the VM that proxmox-vm.sh created. See deploy/home/README.md.
#
# Usage, as root inside the VM. Both can be run again, for example after a change to this file:
#   bash setup-vm.sh server IMAGE   installs updates and Podman, and runs the server and its database
#   bash setup-vm.sh funnel         signs the VM in to Tailscale and opens the server's public address
#
# IMAGE is where new versions of the server appear, for example ghcr.io/OWNER/pianomapper-server:latest. The VM looks
# there every five minutes. A version that does not start is replaced by the one before.
set -euo pipefail

readonly data="/var/lib/pianomapper"
# The containers' users are these numbers higher outside them, where they own nothing but their own directory.
readonly server_users="1000000" database_users="1100000"

fail() {
    echo "$1" >&2
    exit 1
}

# This VM opens strangers' files, so it gets nothing to run while it can reach its host.
check_wall() {
    local gateway port
    gateway="$(ip -4 route show default | awk '{print $3; exit}')"
    for port in 22 8006; do
        ! timeout 3 bash -c "</dev/tcp/${gateway}/${port}" 2>/dev/null ||
            fail "This VM can reach port ${port} of its host. Run proxmox-vm.sh check there. Nothing was changed."
    done
}

server() {
    local image="$1"
    [[ -n "${image}" ]] || fail "Name the server's image, for example ghcr.io/OWNER/pianomapper-server:latest"
    check_wall

    cloud-init status --wait >/dev/null || true
    export DEBIAN_FRONTEND=noninteractive
    apt-get --quiet update
    apt-get --quiet --yes upgrade
    apt-get --quiet --yes install --no-install-recommends podman aardvark-dns nftables ca-certificates curl unattended-upgrades
    # Debian installs its security updates every day by itself, but some need a restart.
    cat >/etc/apt/apt.conf.d/52pianomapper <<'CONFIG'
Unattended-Upgrade::Automatic-Reboot "true";
Unattended-Upgrade::Automatic-Reboot-Time "04:00";
CONFIG

    # In Debian 13 this profile, which forbids nothing, stops processes of one container from signalling each other when
    # NoNewPrivileges is on. The database then never gets ready. Containers keep the profile that does restrict them.
    if [[ ! -e /etc/apparmor.d/disable/crun ]]; then
        ln -s /etc/apparmor.d/crun /etc/apparmor.d/disable/crun
        apparmor_parser --remove /etc/apparmor.d/crun
    fi

    # Two imports at once can need 4 GB, which is what is left when Proxmox takes memory back.
    if [[ ! -e /swapfile ]]; then
        fallocate --length 2G /swapfile
        chmod 600 /swapfile
        mkswap /swapfile
        swapon /swapfile
        echo "/swapfile none swap sw 0 0" >>/etc/fstab
    fi

    # 1654 is the user of the server's image, 70 that of the database's.
    install --directory --mode 755 "${data}"
    install --directory --mode 700 --owner $((server_users + 1654)) --group $((server_users + 1654)) "${data}/keys"
    install --directory --mode 700 --owner $((database_users + 70)) --group $((database_users + 70)) "${data}/database"

    # CloudFront proves with this secret that a request came through the site's address. The server refuses all others.
    podman secret exists pianomapper-proxy-secret ||
        od -An -N32 -v -tx1 /dev/urandom | tr -d ' \n' | podman secret create pianomapper-proxy-secret - >/dev/null

    mkdir -p /etc/containers/systemd /etc/systemd/system/podman-auto-update.timer.d
    cat >/etc/containers/systemd/pianomapper.network <<'UNIT'
[Network]
NetworkName=pianomapper
UNIT
    cat >/etc/containers/systemd/pianomapper-database.network <<'UNIT'
[Network]
NetworkName=pianomapper-database
Internal=true
UNIT
    cat >/etc/containers/systemd/pianomapper-database.container <<UNIT
[Unit]
Description=Database of PianoMapper.Server

[Container]
ContainerName=pianomapper-database
Image=docker.io/library/postgres:17-alpine
AutoUpdate=registry
# Only the server is on this network, and nothing leads out of it.
Network=pianomapper-database.network
Volume=${data}/database:/var/lib/postgresql/data
Environment=POSTGRES_USER=pianomapper POSTGRES_HOST_AUTH_METHOD=trust
User=70:70
UIDMap=0:${database_users}:65536
GIDMap=0:${database_users}:65536
DropCapability=all
NoNewPrivileges=true
ReadOnly=true
Tmpfs=/run/postgresql:mode=1777
HealthCmd=pg_isready --username pianomapper
HealthStartupCmd=pg_isready --username pianomapper
HealthStartupInterval=2s
Notify=healthy

[Service]
Restart=always
RestartSec=5
TimeoutStartSec=600

[Install]
WantedBy=multi-user.target
UNIT
    cat >/etc/containers/systemd/pianomapper-server.container <<UNIT
[Unit]
Description=PianoMapper.Server
Wants=pianomapper-database.service
After=pianomapper-database.service

[Container]
ContainerName=pianomapper-server
Image=${image}
AutoUpdate=registry
# Funnel's end of the connection is on this machine, so nothing else needs to reach the port.
PublishPort=127.0.0.1:8080:8080
Network=pianomapper.network
Network=pianomapper-database.network
Volume=${data}/keys:/keys
Environment="ConnectionStrings__PianoMapper=Host=pianomapper-database;Database=pianomapper;Username=pianomapper"
Secret=pianomapper-proxy-secret,type=env,target=ScoreImports__ProxySecret
UIDMap=0:${server_users}:65536
GIDMap=0:${server_users}:65536
DropCapability=all
NoNewPrivileges=true
ReadOnly=true
Tmpfs=/tmp:mode=1777
Tmpfs=/home/app:mode=1777
# An import that grows beyond this ends, instead of taking the whole VM down.
PodmanArgs=--memory=5g
# Imports that are running get as long to finish as the image's own shutdown timeout.
StopTimeout=300
HealthCmd=bash -c "</dev/tcp/127.0.0.1/8080" health
HealthStartupCmd=bash -c "</dev/tcp/127.0.0.1/8080" health
HealthStartupInterval=2s
Notify=healthy

[Service]
Restart=always
RestartSec=5
TimeoutStartSec=600
TimeoutStopSec=330

[Install]
WantedBy=multi-user.target
UNIT
    cat >/etc/systemd/system/podman-auto-update.timer.d/pianomapper.conf <<'UNIT'
[Timer]
OnCalendar=
OnCalendar=*:0/5
RandomizedDelaySec=0
UNIT

    systemctl daemon-reload
    echo "Starting the database and the server. The first time downloads both..."
    systemctl restart pianomapper-database pianomapper-server
    systemctl enable --now podman-auto-update.timer
    systemctl restart podman-auto-update.timer

    local secret
    secret="$(podman secret inspect --showsecret --format '{{.SecretData}}' pianomapper-proxy-secret)"
    [[ "$(answer --header "X-PianoMapper-Proxy-Secret: ${secret}")" == "200" ]] || fail "The server does not answer. See: journalctl -u pianomapper-server"
    [[ "$(answer)" == "403" ]] || fail "The server answers requests that did not come through CloudFront. Don't open the funnel."
    echo "The server runs, and refuses requests without the proxy secret."
}

answer() {
    curl --silent --max-time 10 --output /dev/null --write-out '%{http_code}' "$@" http://127.0.0.1:8080/api/score-images/capabilities
}

funnel() {
    check_wall
    if ! command -v tailscale >/dev/null; then
        curl --fail --silent --show-error --location --output /usr/share/keyrings/tailscale-archive-keyring.gpg \
            https://pkgs.tailscale.com/stable/debian/trixie.noarmor.gpg
        echo "deb [signed-by=/usr/share/keyrings/tailscale-archive-keyring.gpg] https://pkgs.tailscale.com/stable/debian trixie main" \
            >/etc/apt/sources.list.d/tailscale.list
        apt-get --quiet update
        apt-get --quiet --yes install tailscale
    fi

    # The first time this prints a link, and waits until somebody signs in there.
    tailscale up --advertise-tags=tag:pianomapper --hostname=pianomapper --accept-dns=false
    tailscale set --auto-update

    # The tailnet's policy decides whom this VM may reach. A new tailnet lets every device reach every other one.
    local address device state
    while read -r address device _ _ state; do
        [[ "${address}" == 100.* && "${device}" != "pianomapper" && "${state}" != offline* ]] || continue
        if tailscale ping --icmp --c=1 --timeout=3s "${address}" >/dev/null 2>&1; then
            tailscale down
            fail "This VM reaches ${device} over Tailscale, so it was disconnected again. Change the policy first: see deploy/home/README.md."
        fi
    done < <(tailscale status)

    # Not --https: that replaces the X-Forwarded-Host header, which the server compares with the browser's address.
    tailscale funnel --bg --tls-terminated-tcp=443 tcp://127.0.0.1:8080
    tailscale funnel status
}

[[ "$(id -u)" == "0" ]] || fail "Run this as root inside the VM."
case "${1:-}" in
    server) server "${2:-}" ;;
    funnel) funnel ;;
    *) fail "Usage: bash $0 server IMAGE | funnel" ;;
esac
