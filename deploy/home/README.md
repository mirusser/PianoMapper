# PianoMapper.Server on a PC at home

Image import and AI review run in a VM on a Proxmox VE host at home. The site itself is on S3 and CloudFront: see [the deployment guide](../../docs/deployment.md).

```text
browser ── HTTPS ── CloudFront ── /api/* ── HTTPS ── Tailscale Funnel ── encrypted tunnel ── VM on the Proxmox host
```

The home network needs no open port, and its address stays unknown to visitors. Funnel is in beta, and its speed limit is not published. So steps 1 to 5 are a trial with your own files. Step 6 opens it to others.

| File | Runs on | What it does |
| --- | --- | --- |
| `proxmox-vm.sh` | the Proxmox host, as root | creates and walls off the VM, or removes it again |
| `setup-vm.sh` | the VM | server, database, updates, Tailscale |
| `measure.sh` | the desktop | times a 10 MB upload and an import |

## The VM

Debian 13 with 8 processor cores, 8 GB of memory and a 20 GB disk. A 5-page PDF and an image at once took 75 seconds with 2 cores, 55 with 4 and 50 with 8, and 2 GB of memory each time. Two dense PDFs at once needed 4.5 GB. When the host runs low, Proxmox takes back up to 4 GB from this VM, and other VMs go first when the processor is busy.

It is alone on a bridge of its own, with a private address range that nothing else on the host uses:

- It can open connections to the internet, and to nothing on private networks or on the Proxmox host. The Tailscale policy in step 4 keeps it away from your other Tailscale devices.
- Nothing can open connections to it, except to its SSH, through port 2222 of the Proxmox host and only with your key.
- The server and its database run in containers without any privileges, on a read-only file system. The server refuses every request without a secret that only CloudFront adds.

The rules are one nftables table that matches only this bridge. Proxmox's own firewall would work too, but only after switching it on for the whole host. In a test, that cut another VM off from a DNS service on the host and blocked other services of the host. It may be on or off for this VM.

## Setting it up

Replace `PROXMOX` with the host's address or SSH alias, and `OWNER` with the owner of the GitHub repository.

### 1. Create the VM (you, 5 minutes)

Read `proxmox-vm.sh` first, because it runs as root. `check` changes nothing. `create` shows the same, and starts after you type `yes`.

```bash
scp deploy/home/proxmox-vm.sh ~/.ssh/id_ed25519.pub root@PROXMOX:
ssh root@PROXMOX
bash proxmox-vm.sh check
bash proxmox-vm.sh create id_ed25519.pub
```

`create` ends with an SSH command and a line for `known_hosts`. The host's password is not needed again.

### 2. Connect the desktop (Claude)

Add the `known_hosts` line from step 1, and this to `~/.ssh/config`:

```text
Host pianomapper-vm
    HostName PROXMOX
    Port 2222
    User pianomapper
    IdentityFile ~/.ssh/id_ed25519
```

Check the wall from inside, with a device at home that has a web page, such as the router. This must print `blocked`:

```bash
ssh pianomapper-vm "timeout 3 bash -c '</dev/tcp/ROUTER/80' && echo REACHED || echo blocked"
```

### 3. Set up the server (Claude)

For the trial, the image comes straight from the desktop:

```bash
make publish-release
docker build --tag ghcr.io/OWNER/pianomapper-server:latest --file deploy/aws/server/Dockerfile \
    PianoMapper.Server/bin/Release/net11.0/publish-aot
ssh pianomapper-vm "cloud-init status --wait; sudo apt-get update && sudo apt-get install --yes podman"
docker save ghcr.io/OWNER/pianomapper-server:latest | gzip | ssh pianomapper-vm "gunzip | sudo podman load"
scp deploy/home/setup-vm.sh pianomapper-vm:
ssh pianomapper-vm sudo bash setup-vm.sh server ghcr.io/OWNER/pianomapper-server:latest
```

### 4. Connect Tailscale (you in the browser, 10 minutes, with Claude at the terminal)

1. **You**, in the [Tailscale admin console](https://login.tailscale.com/admin/acls/file) under **Access controls**. A new tailnet lets every device reach every other one. Give the VM a tag that may reach nothing, by merging this into the policy. The change is the `src` of the rule that has `"*"` now: `autogroup:member` stands for the devices of people. If you have other tagged devices that open connections, add a rule for them.

   ```json
   "tagOwners": {"tag:pianomapper": ["autogroup:admin"]},
   "grants":    [{"src": ["autogroup:member"], "dst": ["*"], "ip": ["*"]}],
   "nodeAttrs": [{"target": ["tag:pianomapper"], "attr": ["funnel"]}],
   "tests":     [{"src": "tag:pianomapper", "deny": ["TAILSCALE-ADDRESS-OF-YOUR-DESKTOP:22"]}]
   ```

   Tailscale refuses to save a policy that fails its `tests`. An older policy has `acls` instead of `grants`. There, change `"src"` in the same way.
2. **You**, under **DNS**: check that MagicDNS is on, and select **Enable HTTPS**. This puts the tailnet's name and `pianomapper` in a public list of certificates, and the name of every other device that gets one. To hide a telling tailnet name, pick a random one on that page first.
3. **Claude**: `ssh pianomapper-vm sudo bash setup-vm.sh funnel`. It prints a link.
4. **You** open the link, sign in and approve the device with its tag. The script then checks that the VM reaches none of your devices that are online, and only then opens the public address, `https://pianomapper.TAILNET.ts.net`. It can take ten minutes until that is known everywhere.

### 5. Measure (Claude)

```bash
export PROXY_SECRET="$(ssh pianomapper-vm "sudo podman secret inspect --showsecret --format '{{.SecretData}}' pianomapper-proxy-secret")"
bash deploy/home/measure.sh https://pianomapper.TAILNET.ts.net score.pdf
```

For a comparison without Funnel, run `ssh -N -L 8080:127.0.0.1:8080 pianomapper-vm` in another terminal and measure `http://127.0.0.1:8080`. Once CloudFront is connected, measure the site's own address without `PROXY_SECRET`.

A phone photo is 2 to 5 MB. If 10 MB take longer than about a minute, look for another way in before building on this. In our test they took four seconds, on a line that uploads 27 Mbit/s.

### 6. Before others use it

1. **You**: update the Proxmox host. Version 8 has had no security updates since August 2026, and the host is the last wall around this VM. Follow [Upgrade from 8 to 9](https://pve.proxmox.com/wiki/Upgrade_from_8_to_9), with a backup of the VMs that matter.
2. **You**: sign in to the host with a key instead of the root password. Use a new key **with a passphrase**: whatever runs on the desktop, Claude included, can use a key without one.

   ```bash
   ssh-keygen -t ed25519 -f ~/.ssh/proxmox
   ssh-copy-id -i ~/.ssh/proxmox.pub root@PROXMOX
   ssh -i ~/.ssh/proxmox root@PROXMOX "echo 'PermitRootLogin prohibit-password' >/etc/ssh/sshd_config.d/keys-only.conf && systemctl reload ssh"
   ```

   Keep that session open until a second one works. The web page still takes the password.
3. **You**: connect the site and turn on automatic deployment, as [the deployment guide](../../docs/deployment.md) describes. After that the VM looks for a new version every five minutes.

## Temporary: the whole app from the VM

Until the site is on AWS, the VM can serve it too, at `https://pianomapper.TAILNET.ts.net:8443`. It runs as a second container next to the server and starts with the VM. No firewall stands in front of it, and nothing asks for a password: anyone who has the address can use it. A first visit downloads about 30 MB over your home line.

It does not update itself. **To put a version online**, the first one or a newer one, run this in the repository:

```bash
make publish-release
published=PianoMapper.Server/bin/Release/net11.0/publish-aot
docker build --tag localhost/pianomapper-server:home --file deploy/aws/server/Dockerfile "$published"
docker build --tag localhost/pianomapper-app:latest --file - "$published/wwwroot" <<'EOF'
FROM localhost/pianomapper-server:home
COPY . /app/wwwroot
EOF
docker save localhost/pianomapper-app:latest | gzip | ssh pianomapper-vm "gunzip | sudo podman load"
```

**The first time**, make its container from the server's, and open the address. Tailscale's web mode tells the server the visitor's address, so this container needs no proxy secret:

```bash
ssh pianomapper-vm sudo bash <<'EOF'
cd /etc/containers/systemd
sed -e 's/^Description=.*/Description=Temporary: the whole PianoMapper app, until AWS serves the site/' \
    -e 's/^ContainerName=.*/ContainerName=pianomapper-app/' -e 's#^Image=.*#Image=localhost/pianomapper-app:latest#' \
    -e '/^AutoUpdate=/d' -e '/^Secret=/d' -e 's/^PublishPort=.*/PublishPort=127.0.0.1:8081:8080/' \
    -e '/^Volume=/a Environment="ForwardedHeaders__ForwardedHeaders=XForwardedFor, XForwardedHost, XForwardedProto" ForwardedHeaders__ForwardedProtoHeaderName=X-Forwarded-Proto' \
    pianomapper-server.container >pianomapper-app.container
systemctl daemon-reload
systemctl start pianomapper-app
tailscale funnel --bg --https=8443 http://127.0.0.1:8081
EOF
```

**After a newer version**, run `ssh pianomapper-vm sudo systemctl restart pianomapper-app`. Browsers show it once all tabs of the app are closed.

**To remove it**, first export your scores there under **Device storage**, because browsers keep them per address. The server for AWS keeps running:

```bash
ssh pianomapper-vm sudo bash <<'EOF'
tailscale funnel --https=8443 off
systemctl stop pianomapper-app
rm /etc/containers/systemd/pianomapper-app.container
systemctl daemon-reload
podman rmi localhost/pianomapper-app:latest
EOF
```

## Living with it

| | |
| --- | --- |
| Is the VM running and walled off? | on the host: `bash proxmox-vm.sh check` |
| Is the server running? | `ssh pianomapper-vm sudo podman ps` |
| Messages of the server | `ssh pianomapper-vm sudo journalctl --unit pianomapper-server --lines 100` |
| Take it off the internet | `ssh pianomapper-vm sudo tailscale funnel reset` |
| Remove the VM | on the host: `bash proxmox-vm.sh remove`, then delete the device in the Tailscale console |

- A new version waits up to five minutes for imports that are running, and refuses new ones meanwhile. One that does not start is replaced by the one before.
- Debian installs its security updates daily and restarts at 4:00 UTC if one needs it. Tailscale updates itself.
- `nft flush ruleset` or `systemctl reload nftables` on the host deletes the wall. Run `systemctl restart pianomapper-vm-network` afterwards. Starting or restarting `nftables.service` does that by itself.
- The desktop finds the VM through the host's address. If the router gives the host a new one, change `HostName`.
