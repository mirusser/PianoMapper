# Running Pianoer with `make`

`make` is the recommended way to run the complete browser app: it starts PostgreSQL, makes sure Audiveris (image recognition) is available, and starts the hosted app. Run every command from the repository root.

Pianoer retains the earlier PianoMapper storage and deployment identifiers so existing browser data, database connections and hosted installations continue to work after the rename.

## Targets

| Command | What it does | Needs Docker |
| --- | --- | --- |
| `make` (same as `make run`) | Starts PostgreSQL and Audiveris, then runs the app with `dotnet run` in Development. The browser client runs on the .NET WebAssembly interpreter. | Yes, unless `ConnectionStrings__PianoMapper` is set |
| `make run-release` | The same prerequisites, then publishes the browser client in Release with WebAssembly AOT and serves it from the published output. | Yes, unless `ConnectionStrings__PianoMapper` is set |
| `make publish-release` | Only publishes the AOT build to `Pianoer.Server/bin/Release/net11.0/publish-aot/`. Does not start anything. | No |

`make` is the default goal, so a bare `make` runs `make run`.

## Prerequisites

- **Docker** with the Compose plugin, running (`sudo systemctl start docker`). If Docker is not running, `make` and `make run-release` print that command and exit with code 2 before doing anything else. Setting `ConnectionStrings__PianoMapper` skips the Docker check and the PostgreSQL start entirely.
- **.NET SDK 11** on your `PATH` for `make`.
- **Audiveris**: an `audiveris` command on `PATH` is used if present. Otherwise, on Linux x86_64, the first run downloads Audiveris 5.10.2 (about 68 MiB, checksum-verified) into `.tools/` and reuses it afterwards; that needs `curl`, `ar`, `sha256sum`, `tar` and `unzstd`. On other platforms install Audiveris yourself and set `Omr__AudiverisExecutable`.
- **Text recognition data** (optional): the first run downloads the English data that Audiveris needs to read printed words such as "Grave" (about 23 MB, checksum-verified) into `.tools/`, using `curl` and `sha256sum`. If that fails, `make` says so and starts anyway; scores are then imported without their words, and the next start tries again.
- **For `make run-release` and `make publish-release` only**: Linux x86_64 plus `curl`, `gzip`, `sha512sum` and `tar`.
- **PDF screening** uses `curl` and `sha512sum` for the one-time PDFBox download, plus Audiveris's bundled Java or `java` on `PATH` to render pages.

## What `make` does

1. Checks that Docker is running (skipped when `ConnectionStrings__PianoMapper` is set).
2. Loads the optional AI review settings from `~/.config/pianomapper-ai.env` (or `$XDG_CONFIG_HOME/pianomapper-ai.env`) when that file exists, printing only its path. Without the file nothing changes. See [AI review settings](#ai-review-settings).
3. Starts the `postgres` service from `compose.yaml` (`docker compose up --detach --wait postgres`) and waits until it is healthy. For the default development run, the .NET build runs at the same time; both must succeed before the server starts. The database listens on `127.0.0.1:5434`, and its data lives in the `pianomapper-postgres-data` Docker volume, so it survives restarts.
4. Finds Audiveris, or installs the repo-local copy, and exports `Omr__AudiverisExecutable`.
5. Installs the text recognition data into `.tools/tessdata-4.1.0/` on first use and exports `TESSDATA_PREFIX`, unless you set it.
6. Installs the checksum-verified PDFBox 3.0.8 and JBIG2 libraries into `.tools/` on first use and exports `Omr__PdfRendererClassPath` and `Omr__JavaExecutable` unless already set. All PDFs need local screening. Without Java, the app starts with PDF import unavailable.
7. Exports `Omr__OemerExecutable` when `scripts/install-oemer.sh` has created the repo-local copy.
8. Creates the .NET HTTPS development certificate when it is missing or expired (`dotnet dev-certs https`). See [HTTPS](#https).
9. Runs `dotnet run --project Pianoer.Server/Pianoer.Server.csproj`, using the completed build when the default Docker-backed development path was taken. The launch profile serves the app at `https://localhost:5443` in Development, and also at `http://localhost:5080`. It listens on all network interfaces, so a phone on the same network can open it too. See [HTTPS](#https).

Then open the app, click or tap anywhere if a message asks you to, and connect your MIDI keyboard if you have one.

## What `make run-release` adds

`make run-release` does steps 1 to 7 above, then runs `scripts/publish-aot.sh --run`:

1. On first use, downloads a pinned .NET SDK 11.0.101 (about 200 MiB, checksum-verified) and the `wasm-tools` workload (about 360 MiB) into `.tools/`. Together they use about 2 GiB on disk. The script installs the workload into the local SDK so AOT publishing can run with regular user permissions.
2. Publishes with `-p:RunAOTCompilation=true` into `Pianoer.Server/bin/Release/net11.0/publish-aot/`, keeping its intermediates in `obj/aot/`. The first publish takes a few minutes, and an unchanged relaunch takes seconds.
3. Creates the HTTPS development certificate when it is missing or expired, and starts the published server in Production from that directory, on `https://localhost:5443` and `http://localhost:5080`.

Trade-offs: the browser downloads more (about 5.8 MiB compressed instead of 2.8 MiB for a plain Release publish, 26 MiB instead of 8.9 MiB unpacked) and every code change recompiles. After rebuilding, **close every Pianoer tab and reopen it**; the offline service worker keeps serving the previous build to a plain reload.

## HTTPS

The app uses the .NET development certificate, which is valid for one year. Browsers reject it until you trust it, once per certificate:

```bash
dotnet dev-certs https --trust
```

Then restart the browser. On Linux the command needs `certutil` (package `nss` or `libnss3-tools`) to reach Firefox and Chrome. It may end with "trusted by some clients but not by others" and mention `SSL_CERT_DIR`, and the server then logs "only trusted by some clients" at startup. That concerns command-line tools such as `curl`, not the browser.

`make` listens on all network interfaces. To use the app on a phone on the same network, open `https://<this machine's address>:5443`. The certificate covers `localhost`, not that address, so the phone shows a warning first. Behind that warning Chromium browsers refuse the offline service worker, so the phone can keep using an open page without a connection but cannot reload it. **Device storage** says so and offers no retry, because none can work there. Over `http://<this machine's address>:5080` there is no warning, but Web MIDI and image and PDF imports don't work.

`make run-release` binds to localhost unless you set `ASPNETCORE_URLS`.

There is no account login, so anyone on the network can use the app while `make` runs. Use it only on a network you trust. A remote deployment needs access control, HTTPS with a trusted certificate and resource isolation for the recognizers. Avoid recording request bodies, cookies or custom headers in proxy logs.

`https://localhost:5443` and `http://localhost:5080` are separate sites to the browser: MIDI permission, panel choices and the hand profile are kept for each one. Each origin has a separate local score library, practice history and settings. Explicit backup and restore can transfer data between origins.

## Environment variables

Set them on the same line as `make`, for example `Omr__AudiverisExecutable=/opt/audiveris/bin/Audiveris make`.

| Variable | Effect | Default |
| --- | --- | --- |
| `ConnectionStrings__PianoMapper` | Use this PostgreSQL connection instead of the compose one. Skips the Docker check and `docker compose up`. | `make`: from `appsettings.Development.json`. `make run-release`: the compose database on port 5434. |
| `Omr__AudiverisExecutable` | Path to the Audiveris launcher. | `audiveris` on `PATH`, else `.tools/audiveris-5.10.2/opt/audiveris/bin/Audiveris` |
| `TESSDATA_PREFIX` | Folder with the Tesseract language data (`eng.traineddata`) that Audiveris reads words with. Setting it skips the download. | `.tools/tessdata-4.1.0` |
| `Omr__TimeoutSeconds` | Time limit on PDF rendering and on each Audiveris reading. Short PDFs may get up to three readings. | `180` |
| `Omr__MemoryLimitMegabytes` | Java memory for each Audiveris reading, at least `512`. A PDF of up to five pages has two readings at once. | unset: up to 8 GB, as Audiveris is installed |
| `ScoreImports__TimeLimitSeconds` | Time limit on a whole import, without its wait for a turn. | unset: no limit, because on your own computer nobody waits for a long PDF. The [hosted server](deployment.md#limits-on-imports) has one. |
| `ScoreImports__UploadTimeLimitSeconds` | Time limit on sending the file. | `120` |
| `Omr__JavaExecutable`, `Omr__PdfRendererClassPath` | Java and PDFBox for local PDF screening. PDF import requires both. | Set by `make` in step 6 |
| `Omr__OemerExecutable` | Path to the optional alternate recognizer (oemer). Off when unset. See [Alternate image recognizer](#alternate-image-recognizer-oemer). | `.tools/oemer/venv/bin/oemer` when `scripts/install-oemer.sh` has created it, otherwise unset |
| `Omr__OemerTimeoutSeconds` | How long one alternate-recognizer run may take before it is stopped. | `600` |
| `ASPNETCORE_URLS` | Addresses of the published server, separated by `;`. Only `make run-release` reads it. | `https://localhost:5443;http://localhost:5080` |
| `AiScoreReview__Enabled` | Turns the optional AI image review on. | `false` |
| `AiScoreReview__Model` | OpenRouter model id, for example `openai/gpt-6.1-sol`. Without it AI imports are refused as not set up. There is no key variable: each learner enters their own OpenRouter key in the app. | unset |
| `AiScoreReview__KeyDirectory` | Absolute private directory for the remembered key ring. Keep its contents separate from PostgreSQL. | `PianoMapper/openrouter-keys` under the server user's local application data directory |
| `AiScoreReview__Endpoint` | The client accepts only the exact default URL. | `https://openrouter.ai/api/v1/chat/completions` |
| `AiScoreReview__TimeoutSeconds` | Time for one review, retry included, 1–3600. | `120` |
| `AiScoreReview__MaximumImageBytes`, `AiScoreReview__MaximumXmlBytes`, `AiScoreReview__MaximumResponseBytes` | Review input and answer limits; may only be lowered. | 10 MiB, 1 MiB, 128 KiB |
| `XDG_CONFIG_HOME` | Where the AI review settings file is looked up. | `~/.config` |

The server opens the key directory on demand. It checks the other AI settings only when AI review is enabled.

## AI review settings

`make`, `make run-release` and `./scripts/run-web.sh` source `~/.config/pianomapper-ai.env` with Bash on every start when it exists. Keep the file outside the repository. It turns AI review on and names the model; it no longer holds an OpenRouter key, because each learner enters their own key in the app. For example:

```bash
export AiScoreReview__Model='openai/gpt-6.1-sol'
export AiScoreReview__Enabled=true
```

If your file still has an `AiScoreReview__ApiKey` line from an earlier version, delete it: the server ignores it.

A variable that is already set when `make` starts wins over the file, so `AiScoreReview__Enabled=false make` runs one session without AI review. Remove or rename the file to stop loading it. Running `./scripts/publish-aot.sh --run` directly does not load it.

AI import requires HTTPS (`https://localhost:5443`). Temporary keys last up to one hour. **Remember on this device** requires PostgreSQL and a persistent server key directory. See [AI image review](ai-image-review.md) for directory permissions, expiration and data handling.

Arguments are not forwarded by `make`. To pass extra arguments to the app, call the script directly: `./scripts/run-web.sh <args>` forwards them to `dotnet run`, and `./scripts/publish-aot.sh --run <args>` forwards them to the published server.

## Common tasks

- **Stop the app**: `Ctrl+C` in the terminal running `make`.
- **Stop PostgreSQL**: `docker compose down`. The data volume is kept. `docker compose down --volumes` also deletes server-side AI import records, remembered OpenRouter key records and any legacy shared scores and progress. Your current browser library and progress are stored separately in IndexedDB.
- **Free the AOT toolchain**: `rm -rf .tools/dotnet-sdk-11.0.101`. It is downloaded again on the next `make run-release`.
- **Remove the AOT build output**: delete `Pianoer.Server/bin/Release/net11.0/publish-aot/` and the `obj/aot/` folder inside each project (about 330 MiB of intermediates).
- **Run without Docker**: point `ConnectionStrings__PianoMapper` at any PostgreSQL you have, then `make`.
- **Run the standalone browser app** without Docker or image recognition: `dotnet run --project Pianoer.Web/Pianoer.Web.csproj --urls http://127.0.0.1:5080`, then open `http://127.0.0.1:5080`.

## Alternate image recognizer (oemer)

When Audiveris can't read an image, the app can offer [oemer](https://github.com/BreezeWhite/oemer), a Python recognizer that runs as a separate process on the server. None of its Python stack is part of the .NET build or the AOT release build. It stays off until you install it:

```bash
scripts/install-oemer.sh                                   # creates .tools/oemer/venv with pinned dependencies and models
Omr__OemerExecutable=$PWD/.tools/oemer/venv/bin/oemer make # make finds that copy on its own, so the variable is optional there
```

The script needs [`uv`](https://docs.astral.sh/uv/), which fetches Python 3.13 if missing, and about 650 MiB of disk. The pins in `scripts/oemer-requirements.txt` matter: oemer 0.1.8 runs only with `onnxruntime` 1.20.1 on CPU and `opencv-python-headless` 4.11.0.86 on Python 3.13. The script installs them with `--no-deps` so oemer's own `onnxruntime-gpu` requirement stays out. It downloads the two ONNX models (about 105 MiB) once and verifies their checksums. Without the install, the app answers that the alternate recognizer is not set up.

`Omr__OemerTimeoutSeconds` bounds one run (default 600 seconds). What the recognizer does and misses: [user guide](user-guide.md#alternate-recognizer).

## Publishing by hand

To put the app online, follow [deployment](deployment.md). To do it by hand, publish the standalone PWA when MusicXML import is enough:

```bash
dotnet publish Pianoer.Web/Pianoer.Web.csproj --configuration Release
```

Serve `Pianoer.Web/bin/Release/net11.0/publish/wwwroot/` as static HTTPS files. Configure the host to return `index.html` for client-side routes, and keep `<base href="/">` unless you deploy under a subdirectory. The PWA imports MusicXML, keeps scores and history in IndexedDB and offers portable backup and restore without a server. On the first visit, stay online until **Device storage** shows **Ready** under **Offline access** for the app and all piano sounds.

For image recognition, publish the server instead and set `ConnectionStrings__PianoMapper` before starting it:

```bash
dotnet publish Pianoer.Server/Pianoer.Server.csproj --configuration Release
```

## Related

- [Pianoer overview](../README.md).
- [Remote access](remote-access.md) for running the app on another machine.
