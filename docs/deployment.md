# Putting Pianoer online

The browser app runs on AWS as a static site: a private S3 bucket behind CloudFront. It is always online, at a trusted HTTPS address such as `https://d111111abcdef8.cloudfront.net`, which is what Web MIDI and the offline app need. Image import and AI review need `Pianoer.Server`, which runs [on a PC at home](../deploy/home/README.md).

| Always online | Only while the PC at home is on |
| --- | --- |
| Practice, MIDI, sounds, MusicXML import, saved scores, progress, offline use, backups | Image and PDF import, AI review |

```text
browser ── HTTPS ── CloudFront ─┬─ S3 bucket with the app
                                └─ /api/* ── HTTPS ── Tailscale Funnel ── encrypted tunnel ── VM on the PC at home
```

## Cost

About **$0.03 a month** on AWS. Prices are for us-east-1, checked on 2026-12-27, without tax. The server costs only the PC's electricity, and Tailscale is free for personal use.

| | Cost |
| --- | --- |
| CloudFront [Free plan](https://docs.aws.amazon.com/AmazonCloudFront/latest/DeveloperGuide/flat-rate-pricing-plan.html): 100 GB and 1 million requests a month, certificate, web firewall, DNS | $0, with no charge for going over |
| [S3](https://aws.amazon.com/s3/pricing/) storage, 32 MB | $0.001 a month |
| S3 requests: $0.005 per 1,000 uploads, $0.0004 per 1,000 reads | $0.001 per deployment, under $0.01 for 50 first visits |

**Unexpected traffic.** A first visit downloads about 30 MB in about 450 requests, so the Free plan covers roughly 2,000 first visits a month. CloudFront never bills more than $0 on this plan. Far above the allowance AWS may slow the site down. One address can make at most 10,000 requests in five minutes. Only S3 reads could still grow, at $0.40 per million.

`ALERT_EMAIL` adds a free email alert for when the AWS account has spent over $5, and again over $10, in a month.

## First deployment

You need [the server at home](../deploy/home/README.md) with its public address, Linux x86_64 with the [AWS CLI](https://docs.aws.amazon.com/cli/latest/userguide/getting-started-install.html) version 2, and an AWS account you can administer.

1. Sign in with `aws login`, and check that `aws sts get-caller-identity` shows the right account.
2. Run `aws freetier get-account-plan-state --region us-east-1`. CloudFront's Free plan is closed to accounts on the *Free account plan* that new AWS accounts can start with. If `accountPlanType` is `FREE`, [upgrade the account](https://docs.aws.amazon.com/awsaccountbilling/latest/aboutv2/free-tier-plans.html). You keep the remaining credits. A `ResourceNotFoundException` is fine if the account is from before July 15, 2025: [these plans don't apply to it](https://aws.amazon.com/blogs/aws/aws-free-tier-update-new-customers-can-get-started-and-explore-aws-with-up-to-200-in-credits/).
3. Build the app, create the AWS resources, and upload the site. `setup` shows the account and asks before it changes anything.

   ```bash
   make publish-release
   export SERVER_DOMAIN=pianomapper.TAILNET.ts.net ALERT_EMAIL=you@example.com
   export PROXY_SECRET="$(ssh pianomapper-vm "sudo podman secret inspect --showsecret --format '{{.SecretData}}' pianomapper-proxy-secret")"
   scripts/deploy-aws.sh setup
   scripts/deploy-aws.sh upload
   ```
4. Open the address and import an image.

`setup` prints the address. Run it again after changing `deploy/aws/site.yaml` or a setting. Settings that you leave out keep their value.

If you don't want to upgrade the account yet, use `PRICING_PLAN=pay-as-you-go scripts/deploy-aws.sh setup`. (AWS closes a Free account plan after six months at the latest, unless you upgrade.) It is also $0 up to 1 TB and 10 million requests a month, but beyond that it bills from $0.085 per GB without a limit, and it has no web firewall. A site on the Free plan can only switch after you cancel the plan under **Manage plan** in the CloudFront console.

## The server at home

[Its own guide](../deploy/home/README.md) describes the VM, how to set it up and how to look after it.

While the PC is off or has no internet, the site stays online. An image import then says that import is switched off right now. That should take a few seconds, and half a minute at most. A page that was open meanwhile needs a reload to find a remembered OpenRouter key.

The VM's disk keeps the database with the encrypted OpenRouter keys and the scores of the last 7 days' AI imports. Learners' scores and progress are in their browsers, not on the server.

How long imports take depends on the score. On two cores of the VM, one dense page took 71 seconds and five easier ones 97. On eight cores, 20 pages took three minutes.

## Limits on imports

One PDF and one image are read at a time. The others wait in a line for their own kind, in which visitors take turns, and the app shows how many are ahead. So an image never waits for a PDF. Each browser can have one import, running or waiting. Two more limits are settings of the server:

| Setting | Default | Meaning |
| --- | --- | --- |
| `ScoreImports__PerAddress` | 4 | Imports from one internet address, running and waiting ones together |
| `ScoreImports__Waiting` | 6 | Imports that wait, PDFs and images from everybody together. PDFs that wait don't keep out an image whose turn is free. |

Everybody on the same Wi-Fi shares one internet address, and so do some customers of one mobile network. **Before a demo**, raise both to the number of guests:

```bash
ssh pianomapper-vm 'sudo mkdir -p /etc/containers/systemd/pianomapper-server.container.d
printf "[Container]\nEnvironment=ScoreImports__PerAddress=20 ScoreImports__Waiting=20\n" |
    sudo tee /etc/containers/systemd/pianomapper-server.container.d/limits.conf
sudo systemctl daemon-reload && sudo systemctl restart pianomapper-server'
```

To go back to 4 and 6, delete `limits.conf` and run the last line again. A restart waits up to five minutes for imports that are running and refuses new ones, so do it before the guests arrive. More places only make the line longer: with 20 images of 30 seconds each, the last guest waits ten minutes.

One import ends when it uses too much of the server, and the app tells the learner to import a smaller part of the score:

| Limit | Value | Setting |
| --- | --- | --- |
| Time to read one score, without the wait in the line | 5 minutes | `ScoreImports__TimeLimitSeconds` |
| Memory for one reading | 1 GB | `Omr__MemoryLimitMegabytes` |
| Time for the upload | 2 minutes | `ScoreImports__UploadTimeLimitSeconds` |

They come with the [server's image](../deploy/aws/server/Dockerfile), and `limits.conf` wins over them. On two cores of a desktop PC, Audiveris read 20 pages in three minutes and within the memory. Importing five scanned pages next to two images took almost four minutes, because short PDFs are read twice. To allow more time, raise `Omr__TimeoutSeconds` and `ASPNETCORE_SHUTDOWNTIMEOUTSECONDS` too: they are for one reading and for a new version that waits for running imports. `make` has [neither of the first two limits](make.md#environment-variables).

The web firewall comes before all this. It blocks an address that makes more than 10,000 requests in five minutes, until it slows down. A first visit makes about 450, and during an import the app asks for its place 12 times a minute. For more than 20 guests behind one address, raise the limit of `LimitRequestsPerAddress` in `deploy/aws/site.yaml` and run `setup` again. The Free plan refuses rules that look at the path, so the server cannot have a lower limit of its own. AWS counts roughly and takes a moment to react, so this stops a flood, not a short burst. With `PRICING_PLAN=pay-as-you-go` there is no firewall.

[Server routes](http-api.md#the-import-line) describes how the server tells visitors apart.

## Automatic deployment

`.github/workflows/deploy.yml` tests every push to `master`. Then it uploads the site to AWS and publishes the server's image on `ghcr.io`. The VM looks there every five minutes, so GitHub needs no access to your home. For those few minutes a new site can meet an old server.

A new version of the server waits up to five minutes for imports that are running and refuses new ones meanwhile. Learners who chose **Use for one hour** then enter their OpenRouter key again. So don't push during a demo.

The workflow is skipped until you give the repository the role that `setup` printed:

```bash
gh variable set AWS_DEPLOY_ROLE_ARN --body arn:aws:iam::111122223333:role/pianomapper-DeployRole-EXAMPLE
```

After the first run, make the package `pianomapper-server` public once, in its settings on GitHub. The VM then fetches it without a password. A public package can't be made private again.

GitHub stores no AWS key. AWS accepts only runs from the `master` branch of this repository, and only to replace the files of the site. Changes to `deploy/aws/site.yaml` need `setup` on your machine. The workflow is free for a public repository.

If you rename or transfer the repository, change `GitHubRepository` in the template and run `setup` again. GitHub then also adds numeric IDs to the name it reports to AWS, so check the `sub` claim in the role's trust policy.

People who have the app open get the new version after they close all its tabs, as with every update.

## Who can reach what

The server has no login. Anyone who finds the site can import images and PDFs. They can't run up a bill, and AI review runs only on a key the learner brings.

A stranger with one internet address can make others wait for a turn, but not shut them out: [the line](#limits-on-imports) alternates between addresses, and the firewall stops floods. Somebody with many addresses can still fill the line. A single import keeps its turn for five minutes at most.

- The home network has no open port, and visitors don't see its address. The VM can't open connections to the home network, the Proxmox host or your other Tailscale devices.
- The server's Tailscale address is public and has no firewall of its own. The server answers only requests with a secret that CloudFront adds. The VM makes it up. Whoever may administer the AWS account can read it.
- The learner's OpenRouter key travels over HTTPS from the browser to CloudFront and from there to the VM. Tailscale passes it on without being able to read it. From the VM it goes to OpenRouter over HTTPS.
- Remembered keys are encrypted in the database, but the server has to be able to read them. Whoever breaks into the server can too, so learners should give their key [a low limit](ai-image-review.md#using-it).
- Whoever can publish the server's image, which is whoever can push to `master`, decides what runs in the VM.

[The server security guidance](http-api.md#operating-the-score-routes) recommends restricting access. If that matters more than an open demo, the smallest step is one shared password for `/api/*` that the server checks. The CloudFront function in front of these requests is the wrong place for it on its own: the server's own address skips that function.

## Your own domain

Buy the domain in the Route 53 console or anywhere else. In [Route 53](https://aws.amazon.com/route53/pricing/), a year costs $3 for `.click`, $5 for `.link`, $16 for `.com` and $20 for `.app`. The certificate is free.

**Route 53** creates a hosted zone with the domain. Its $0.50 a month is included in the Free plan. `setup` requests the certificate and adds the DNS records:

```bash
DOMAIN_NAME=piano.example.com HOSTED_ZONE_ID=Z0123456789EXAMPLE scripts/deploy-aws.sh setup
```

**Another DNS provider** has no monthly AWS cost, but you add two CNAME records yourself:

1. Run `setup` with only `DOMAIN_NAME`. It waits while you add the validation record, which AWS Certificate Manager shows in the us-east-1 console.
2. Point the domain at the `cloudfront.net` address. For a domain without a prefix, such as `example.com`, the provider must support ALIAS records or CNAME flattening.

Browsers keep scores and progress per address, so a new address starts empty. The old one keeps working: export a backup there under **Device storage** and restore it on the new one. If you plan on a domain, set it up before you share the site.

## Removing everything

```bash
scripts/deploy-aws.sh remove
gh variable delete AWS_DEPLOY_ROLE_ARN
```

This deletes everything `setup` created on AWS. A domain and its hosted zone stay, and a hosted zone costs $0.50 a month without the plan. [The VM's guide](../deploy/home/README.md#living-with-it) describes how to remove the server.

## Rehearsing without AWS

```bash
make publish-release
scripts/test-deploy-aws.sh
```

This runs setup, two uploads and removal against [AWS Emulator](https://github.com/aws/aws-emulator) in Docker, checks what a browser would get, and imports an image with the server's image. It uses keys made up for the run, so it cannot reach a real account. The emulator does not check permissions or certificates and does not know the Free plan, so those are first tested by a real deployment. So is the web firewall: the emulator accepts its rules but blocks nobody. Each run leaves about 2 GB in Docker's build cache, which `docker builder prune` frees.
