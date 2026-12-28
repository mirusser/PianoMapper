#!/usr/bin/env bash
# Creates the VM for PianoMapper.Server on a Proxmox VE host. The VM gets a network of its own, from which it reaches the
# internet but not the host, the home network or other VMs. See deploy/home/README.md.
#
# Usage, as root on the Proxmox host:
#   bash proxmox-vm.sh check            shows what it finds and what create would do, and changes nothing
#   bash proxmox-vm.sh create KEY.pub   does the same, asks, and creates the VM for the owner of that SSH key
#   bash proxmox-vm.sh remove           asks, and undoes everything create did
#
# It never touches another VM, an existing bridge, /etc/network/interfaces or Proxmox's own firewall. What it adds: the VM,
# /etc/pianomapper-vm, one systemd service, and while that runs, one bridge and one nftables table.
# STORAGE and SSH_PORT replace its own choices, for example: STORAGE=local bash proxmox-vm.sh check
set -euo pipefail

# One fixed build of Debian 13, so that the checksum is that of a file somebody has tried. The VM updates itself later.
readonly image_url="https://cloud.debian.org/images/cloud/trixie/20261217-2695/debian-13-genericcloud-amd64-20261217-2695.qcow2"
readonly image_sha512="95353a3ba8480eb3560ccbb6cff82738d9d0fb066cc30fff9ce8d6978468f8cb82d5b935b8f150d3f481f33dba62be6b2236e7a79111e33569762269867a2e42"

readonly name="pianomapper"
readonly bridge="pianomapper0"
readonly memory="8192"
readonly ssh_port="${SSH_PORT:-2222}"
readonly files="/etc/pianomapper-vm"
readonly service="/etc/systemd/system/pianomapper-vm-network.service"

problems=0

fail() {
    echo "$1" >&2
    exit 1
}

problem() {
    echo "PROBLEM: $1"
    problems=$((problems + 1))
}

confirm() {
    local answer=""
    read -r -p "Type yes to $1: " answer || true
    [[ "${answer}" == "yes" ]] || fail "Nothing was changed."
}

# Picks the first range that no route of the host leads to, apart from the one to the internet.
choose_network() {
    local range routes
    for range in 10.213.77 172.29.213 192.168.213; do
        routes="$(ip -4 route show table all root "${range}.0/24"; ip -4 route show table all match "${range}.0/24")"
        if ! grep --quiet --invert-match '^default' <<<"${routes:-default}"; then
            host_address="${range}.1"
            vm_address="${range}.2"
            return
        fi
    done
    problem "every address range this script knows is in use on this host."
}

inspect() {
    echo "== Proxmox"
    pveversion
    echo "Datacenter firewall: $(pve-firewall status)"
    echo
    echo "== Virtual machines and memory"
    qm list
    vm_id="$(pvesh get /cluster/nextid)"
    local total available running
    read -r total available < <(free --mebi | awk '/^Mem:/ {print $2, $7}')
    running="$(qm list | awk '$3 == "running" {sum += $4} END {print sum + 0}')"
    echo "The host has ${total} MB, of which ${available} MB are available. Running VMs may use up to ${running} MB, and with the new one $((running + memory)) MB."
    ((available >= memory + 2048 && total >= running + memory + 2048)) ||
        problem "too little memory for a VM with ${memory} MB next to what is running."
    echo
    echo "== Storage for VM disks (sizes in KB)"
    local storages free
    storages="$(pvesm status --content images)"
    echo "${storages}"
    storage="${STORAGE:-$(awk '$3 == "active" {print $6, $1}' <<<"${storages}" | sort --numeric-sort | awk 'END {print $2}')}"
    free="$(awk -v name="${storage}" '$1 == name && $3 == "active" {print $6}' <<<"${storages}")"
    ((${free:-0} >= 30 * 1024 * 1024)) || problem "the storage '${storage}' is not active or has less than 30 GB free."
    echo
    echo "== Network"
    ip -4 route show
    uplink_address="$(ip -4 route get 1.1.1.1 | sed -n 's/.* src \([0-9.]*\).*/\1/p')"
    choose_network
    echo "Address translation and forwarding that other things have set up, which stay as they are:"
    local rules
    rules="$(iptables-legacy-save; nft list ruleset)"
    grep --extended-regexp -- '^:FORWARD|^-A.*(MASQUERADE|SNAT|DNAT|FORWARD)|hook (forward|postrouting|prerouting)|masquerade|[sd]nat ' <<<"${rules}" ||
        echo "(none)"
    [[ "$(sysctl --values net.ipv4.ip_forward)" == "1" ]] ||
        problem "the host does not forward traffic (net.ipv4.ip_forward is 0), so the VM would have no internet."
    ! grep --quiet --extended-regexp -- '^:FORWARD DROP|^-A FORWARD -j (DROP|REJECT)|hook forward .*policy drop' <<<"${rules}" ||
        problem "the host drops forwarded traffic by default, so the VM would have no internet."
    [[ -z "$(ss --tcp --listening --numeric --no-header "sport = :${ssh_port}")" ]] &&
        ! grep --quiet --word-regexp -- "dport ${ssh_port}" <<<"${rules}" ||
        problem "port ${ssh_port} is in use. Choose another one with SSH_PORT."
    echo
    echo "== What create does"
    echo "1. Downloads Debian 13 (330 MB) and verifies its checksum."
    echo "2. Adds the bridge ${bridge} with the address ${host_address:-?}, for this VM alone, with these rules:"
    echo "   - The VM may open connections to the internet, and to nothing on private networks or on this host."
    echo "   - Nothing may open connections to the VM, except to its SSH, through port ${ssh_port} of this host."
    echo "3. Creates VM ${vm_id} '${name}' on ${storage}: 8 processor cores, $((memory / 1024)) GB of memory, a 20 GB disk, started with the host."
}

show_created() {
    local id
    id="$(cat "${files}/vm-id")"
    qm list | awk -v id="${id}" 'NR == 1 || $1 == id'
    nft list table inet pianomapper || problem "the rules that wall off the VM are not loaded. Run: systemctl restart $(basename "${service}")"
}

network_rules() {
    cat <<RULES
# Replaces only its own table. Rules of other tables still apply on top of these.
table inet pianomapper
delete table inet pianomapper
table inet pianomapper {
    chain to_host {
        type filter hook input priority filter - 10
        iifname "${bridge}" ct state established accept comment "answers to the host itself"
        iifname "${bridge}" counter drop
    }
    chain through_host {
        type filter hook forward priority filter - 10
        ct state established,related accept
        oifname "${bridge}" ct status dnat accept comment "SSH, from the chain below"
        oifname "${bridge}" counter drop
        iifname "${bridge}" ip saddr ${vm_address} ip daddr != {
            0.0.0.0/8, 10.0.0.0/8, 100.64.0.0/10, 127.0.0.0/8, 169.254.0.0/16, 172.16.0.0/12,
            192.0.0.0/24, 192.168.0.0/16, 198.18.0.0/15, 224.0.0.0/3
        } accept
        iifname "${bridge}" counter drop
    }
    chain ssh_to_vm {
        type nat hook prerouting priority dstnat
        iifname != "${bridge}" fib daddr type local tcp dport ${ssh_port} dnat ip to ${vm_address}:22
    }
    chain vm_to_internet {
        type nat hook postrouting priority srcnat
        ip saddr ${vm_address} oifname != "${bridge}" masquerade
    }
}
RULES
}

# If the rules do not load at a start of the host, there is no bridge either, and the VM does not start. Starting or
# restarting nftables.service deletes all rules on the host, so this follows it every time.
network_service() {
    cat <<SERVICE
[Unit]
Description=Network of the PianoMapper VM
After=network.target nftables.service netfilter-persistent.service
Before=pve-guests.service

[Service]
Type=oneshot
ExecStart=nft --file ${files}/network.nft
ExecStart=-ip link add ${bridge} type bridge
ExecStart=sysctl --quiet --write net.ipv6.conf.${bridge}.disable_ipv6=1
ExecStart=ip address replace ${host_address}/30 dev ${bridge}
ExecStart=ip link set ${bridge} up

[Install]
WantedBy=multi-user.target nftables.service
SERVICE
}

create() {
    local key="$1"
    [[ -f "${key}" ]] && ! grep --quiet "PRIVATE KEY" "${key}" && ssh-keygen -l -f "${key}" >/dev/null 2>&1 ||
        fail "Give the file with the public SSH key that may sign in to the VM, for example: bash $0 create id_ed25519.pub"
    [[ ! -e "${files}" ]] || fail "The VM exists already, or an earlier create stopped halfway. To start over: bash $0 remove"
    inspect
    ((problems == 0)) || fail "Nothing was changed. Solve the problems above first."
    echo
    confirm "create the VM"

    download="$(mktemp --directory /var/tmp/pianomapper.XXXXXX)"
    trap 'rm -rf "${download}"; [[ -v finished || ! -e "${files}" ]] || echo "It stopped halfway. To undo what it did: bash $0 remove" >&2' EXIT
    curl --fail --location --show-error --output "${download}/debian.qcow2" "${image_url}"
    sha512sum --check <<<"${image_sha512}  ${download}/debian.qcow2"

    mkdir "${files}"
    network_rules >"${files}/network.nft"
    network_service >"${service}"
    systemctl daemon-reload
    systemctl enable --now "$(basename "${service}")"

    # The model x86-64-v3 has what .NET and the recognizer use, and hides the processor's own virtualization from the VM.
    # With less than a fifth of the host's memory free, Proxmox takes back up to 4 GB from this VM, and in a contest for
    # the processor the other VMs get twice as much.
    echo "${vm_id}" >"${files}/vm-id"
    qm create "${vm_id}" --name "${name}" --description "PianoMapper.Server. Undo: bash proxmox-vm.sh remove" \
        --ostype l26 --cores 8 --cpu x86-64-v3 --cpuunits 50 --memory "${memory}" --balloon 4096 \
        --net0 "virtio,bridge=${bridge}" --ipconfig0 "ip=${vm_address}/30,gw=${host_address}" --nameserver "1.1.1.1 9.9.9.9" \
        --ciuser "${name}" --sshkeys "${key}" --ide2 "${storage}:cloudinit" \
        --scsihw virtio-scsi-single --scsi0 "${storage}:0,import-from=${download}/debian.qcow2,discard=on,iothread=1" \
        --boot order=scsi0 --serial0 socket --vga serial0 --onboot 1
    qm disk resize "${vm_id}" scsi0 20G
    qm start "${vm_id}"
    finished=1

    echo "Waiting for the VM..."
    local host_key=""
    for _ in {1..60}; do
        host_key="$(ssh-keyscan -T 5 -t ed25519 "${vm_address}" 2>/dev/null | grep ' ssh-ed25519 ')" && break
        sleep 5
    done
    [[ -n "${host_key}" ]] || fail "VM ${vm_id} runs, but its SSH does not answer. Look at its console in the Proxmox web page."
    echo "VM ${vm_id} is ready. From the computer with the SSH key: ssh -p ${ssh_port} ${name}@${uplink_address}"
    echo "Its host key, for the known_hosts file there:"
    echo "[${uplink_address}]:${ssh_port} ${host_key#* }"
}

remove() {
    [[ -e "${files}" ]] || fail "There is nothing to remove."
    local id config=""
    id="$(cat "${files}/vm-id" 2>/dev/null || true)"
    [[ -z "${id}" ]] || config="$(qm config "${id}" 2>/dev/null || true)"
    [[ -z "${config}" ]] || grep --quiet --line-regexp "name: ${name}" <<<"${config}" ||
        fail "VM ${id} is not called ${name}, so it may be another one. Nothing was changed."
    confirm "delete ${config:+VM ${id} with its disk, and }the network of the PianoMapper VM"

    if [[ -n "${config}" ]]; then
        qm stop "${id}"
        qm destroy "${id}" --purge
    fi
    systemctl disable --now "$(basename "${service}")" || true
    nft delete table inet pianomapper || true
    ip link delete "${bridge}" || true
    rm -rf "${files}" "${service}"
    systemctl daemon-reload
    echo "Everything is removed."
}

[[ "$(id -u)" == "0" ]] || fail "Run this as root on the Proxmox host."
case "${1:-}" in
    check)
        if [[ -e "${files}" ]]; then show_created; else inspect; fi
        echo
        ((problems == 0)) || fail "Nothing was changed. Problems: ${problems}."
        echo "Nothing was changed, and there is nothing in the way."
        ;;
    create) create "${2:-}" ;;
    remove) remove ;;
    *) fail "Usage: bash $0 check | create KEY.pub | remove" ;;
esac
