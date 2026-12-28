# AI image review (optional, experimental)

The hosted app can send an image or PDF import, along with the MusicXML Audiveris recognized from it, to an OpenRouter vision model. The model proposes corrections, and the server applies the ones it can check. AI review is off by default. Each learner brings their own OpenRouter key, which pays for their reviews; the server has no key of its own.

Direct MusicXML imports, the standalone PWA, and the [alternate recognizer](user-guide.md#alternate-recognizer) never use it.

## Using it

1. Create an [OpenRouter API key](https://learn.openrouter.ai/courses/first-request/create-an-api-key) just for PianoMapper and give it a low credit limit.
2. Open the HTTPS app on a server you trust. In the **Scores** panel, open **Options** and paste the key into **OpenRouter key**. **Use for one hour** keeps it active until you reload or close the page, the server restarts, or the hour ends. On a private device, you can instead select **Remember on this device** and **Save key**. The app clears the field when you submit it.
3. Select **AI review for imports** before choosing a file. The choice resets after that file. MusicXML remains available without the server.

Use a dedicated [OpenRouter key with a low spending limit](https://openrouter.ai/docs/api/reference/authentication). A compromised server or script running on this site could use your credit. If you suspect exposure, delete the key at OpenRouter and create another.

A remembered key shows **Saved** and works after browser and server restarts. Anyone using this browser profile can spend its credit. It expires after 90 days without a validated AI import or 365 days from saving, whichever comes first. Opening the picker checks the balance without extending access. For temporary keys, the displayed balance excludes the latest review's cost.

**Replace** checks a new key before retiring the previous one. Leaving the checkbox clear when replacing a remembered key switches to a temporary session and deletes the remembered entry. **Forget** asks for confirmation. Use it before clearing cookies or losing access to a device. If removal fails, retry it. To stop use on every device, revoke the key at OpenRouter.

### Before recognition starts

Every AI import first checks that the server has AI review set up, that it can access your key, and that OpenRouter accepts the key. This check runs no model and costs nothing. If any part fails, nothing is converted or saved, and the picker says why:

| Message | Cause | Next step |
| --- | --- | --- |
| AI review is not set up on this server. | AI review is off, or no model is set. | **Import without AI**, or ask whoever runs the server. |
| AI review needs a secure (HTTPS) connection to the server. | The page was opened over plain HTTP, for example `http://192.168.1.20:5080` on a phone. | Open the HTTPS address. Over plain HTTP, AI import isn't available. |
| Enter your OpenRouter key to import with AI. | The session ended, the cookie is missing or another tab started a new session. | Reload to restore a remembered key, or select **Enter key**, then **Retry AI import**. |
| Remembered key storage is unavailable. Try again later. | PostgreSQL or the key directory is unavailable. | Check the database, directory permissions and original key ring. |
| OpenRouter did not accept your key. Enter it again. | The key was revoked or mistyped. | Select **Enter key** and enter it again, then **Retry AI import**. |
| Your OpenRouter key has no credit left. | Nothing is left of the key's limit or the account's credit. | Add credit or raise the limit at openrouter.ai, then **Retry AI import**. |
| OpenRouter could not be reached to check your key. | OpenRouter didn't answer within 15 seconds. | **Retry AI import**. |
| Image and PDF import is switched off right now. Import the score as MusicXML instead, or try again later. | The site is online, but [its server is off](deployment.md#the-server-at-home). | Ask whoever runs the site to start it, then **Retry AI import**. |
| This browser is already importing a score. Wait until that import is done, or cancel it. | An import runs in another tab, or in one that crashed less than two minutes ago. | **Retry AI import** when it is done. |
| Too many imports from your internet address are running or waiting. Try again when one is done. | People on the same network share [a limit](deployment.md#limits-on-imports). | **Retry AI import** in a few minutes. |
| Too many people are waiting for an import. Try again in a few minutes. | The line is full. | **Retry AI import** in a few minutes. |
| The upload took too long. Check your connection and try again. | The file needed more than two minutes. | **Retry AI import** on a faster connection. |
| Too many requests came from your internet address. Wait a few minutes, then try again. | The site's web firewall blocks your network for a while. | Wait, then **Retry AI import**. |
| Could not reach the server, so images and PDFs can't be imported right now. | No connection to the server. | Check your connection, then **Retry AI import**. |

The file stays ready either way: **Retry AI import** sends it again under the same import ID, and **Import without AI** reads it with Audiveris alone. A key the server couldn't open or OpenRouter refused is forgotten. **Enter key** opens the panel's options at the key field.

If reading the score takes too much time or memory, the hosted server [stops the import](deployment.md#limits-on-imports) before the review. Nothing goes to the model then, and the file isn't kept, because it would fail again. The message says to import a smaller part of the score.

If the credit runs out during the review itself, the import still saves the original, with "Your OpenRouter credit ran out during the AI review. The original was saved."

Very long scores, from about six dense pages on, are too large for the review. The import then saves the original without sending anything to the model, with "The score is too large for AI review. The original was saved."

Before recognition, the server screens every page locally, including PDF pages rendered with PDFBox. An unreadable or rejected page stops the import. Only screened grayscale pages and the normalized score go to the vision model. A model refusal, content filter or [HTTP 403 on a review](https://openrouter.ai/docs/api/reference/errors-and-debugging) also stops the import without saving a score. A 403 can mean a moderation block or missing permissions.

What lands in the library:

| Outcome | Result |
| --- | --- |
| The review changes the score | The original and a separate ` - AI-improved` score, each with its own `.mxl`. The improved one opens first; the picker can reopen the original. |
| Some changes it can make, some it can't | The improved score keeps what it could change. The picker says the score is still incomplete and lists the rest for you to fix by hand. These are the model's own descriptions, not checked edits. |
| No changes, or only changes it can't make | The original alone, with a note saying so (and the list, if any). |
| The review times out or returns invalid corrections | The original alone, when storage works. |
| The server can't confirm the save | The original stays usable in this session. Use **Save score** to keep it locally. **Retry AI import** repeats the server request with the same import ID. |
| The browser can't save the returned versions | Practise with the result in this tab. **Retry local save** stores the returned versions together without sending the file again or paying for another review. |

The browser keeps each returned score and its MusicXML source in the local library. Server import records protect retries. Retrying preserves local edits and leaves deleted versions deleted.

Structural checks don't prove musical accuracy. Compare the result with the image before you practice.

## Setup

Set these on the hosted server:

- `AiScoreReview__Enabled=true`
- `AiScoreReview__Model`: a model you pick that accepts images and supports strict JSON-schema responses. There is no default.

There is no key setting. An `AiScoreReview__ApiKey` left over from earlier versions is ignored; delete it.

Enabled without a model, the server still starts and refuses AI imports with "AI review is not set up on this server." `GET api/score-images/capabilities` still answers `{"isAiReviewAvailable": true|false}` for copies of the app cached before learners brought their own keys. It never includes the model. Those copies can't send a key, so their AI imports are refused until the browser loads the new app.

The key route and AI import require HTTPS. Use `https://localhost:5443`, or `https://<this machine's address>:5443` from another device while `make` runs.

The server uses [time-limited ASP.NET Core Data Protection](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/consumer-apis/limited-lifetime-payloads). Temporary keys use an ephemeral provider. Remembered keys use a separate persistent key ring. Earlier non-expiring tokens are refused. On startup the app attempts to delete the old `pianomapper-openrouter-key-v1` local storage entry for the current origin. If you suspect exposure, rotate the key at OpenRouter.

The server creates the ring on first use in `PianoMapper/openrouter-keys` under the server user's local application data directory. To change it, set `AiScoreReview__KeyDirectory` to an absolute path on persistent storage. Keep it outside the repository and web root, separate from database backups. On Windows the ring uses DPAPI for the server user. On Unix use a private directory (mode `0700`) and encrypted storage. The files rely on OS access controls on Unix. Keep the same server identity and ring across restarts. Losing the ring makes saved keys unreadable. The picker still offers **Forget** and **Replace**. See [Microsoft's guidance on key storage](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview).

Every PDF import needs Java and PDFBox (`Omr__JavaExecutable`, `Omr__PdfRendererClassPath`). [The launcher](make.md#what-make-does) sets up both even with AI disabled.

### Local settings file

Keep the settings in `~/.config/pianomapper-ai.env` (or `$XDG_CONFIG_HOME/pianomapper-ai.env`), outside the repository. The file no longer holds a key:

```bash
# ~/.config/pianomapper-ai.env
export AiScoreReview__Model='openai/gpt-6.1-sol'
export AiScoreReview__Enabled=true
```

`make`, `make run-release`, and `scripts/run-web.sh` source that file with Bash on every start when it exists, print only its path, and start as before when it doesn't. A variable already set in your environment wins over the file, so `AiScoreReview__Enabled=false make` turns review off for one run. Without the file, `AiScoreReview__Enabled=true AiScoreReview__Model='openai/gpt-6.1-sol' make` does the same for one run. The model above is the first candidate from the [model research](ai-score-import-models.md).

### Limits and validation

Defaults for every `AiScoreReview__*` setting are in the [environment variable table](make.md#environment-variables). Beyond that table:

- Leave `AiScoreReview__Endpoint` unset. The only accepted value is `https://openrouter.ai/api/v1/chat/completions`. The client refuses redirects and does not share cookies between provider calls.
- `AiScoreReview__TimeoutSeconds` covers the whole model request, retry wait included. Audiveris runs first under its own timeout.
- The size limits can only go down. The server rejects inputs over a limit instead of truncating them.
- The server checks these settings only when AI review is enabled. An invalid value then stops startup with a message that names it, for example `AiScoreReview:TimeoutSeconds must be between 1 and 3600.`

## Retries, logging, and cost

The server retries a review at most once, and only after HTTP 429, 502, or 503: the provider refused or failed the request before the model answered. It waits for the provider's `Retry-After` (seconds or a date), or one second without one, and skips the retry when that wait exceeds 30 seconds or won't fit in the remaining timeout. It never retries HTTP 504, because the model may already have run and billed you.

Each review writes one log line: outcome, attempts, latency, model, provider, input and output tokens, and reported cost. Failures add the failure kind and the provider's HTTP status, rejected corrections add the reason, and storage failures add the database error. Each key check writes one line with its outcome and OpenRouter's HTTP status. The key, the sealed key, image, MusicXML, and model output never reach the log.

The key check asks `https://openrouter.ai/api/v1/key`, whatever `AiScoreReview__Endpoint` says. It runs no model and gives up after 15 seconds. HTTP 402 from the review itself isn't retried.

Cost and latency depend on the model, score, provider, and retry. Check provider pricing before you turn it on. The [model research](ai-score-import-models.md) proposes a first candidate and summarizes two live fixture runs; it doesn't establish accuracy on this workflow.

## What the review can change

The [correction contract](ai-score-import-contract.md) (version 2) lets the model:

- change existing pitches (keeping their alteration) and selected rhythm values
- add, remove, or change single fingerings
- remove a false tuplet
- insert or delete a note or rest, or turn a rest into a note and back
- remove a spurious slur, staccato, staccatissimo, tenuto, accent, or strong accent
- add, remove, or replace standalone trill, turn, mordent and shake symbols
- correct a missing or misread measure-start time signature and genuine pickup or partial-measure flags
- add a missing opening numeric tempo or pedal mark and correct a numbered ending label
- regroup notes that recognition split over several voices (for example a bass line spread over four voices at wrong onsets) back into one voice in order, keeping notes and fingerings

The model returns other needed changes in a separate list. The server applies supported operations and shows the remaining changes to make by hand. Adding or removing measures, grace-note repair, later tempo corrections, and ornaments with connecting wavy lines or ornament accidentals require manual changes.

The server fails closed:

- One stale, conflicting, out-of-range, or otherwise invalid operation rejects the whole review. So do malformed, incomplete, or uncertain responses and corrections that fail timing or MusicXML validation.
- Ties, slurs, beams, chords, and grace notes are protected. The server refuses any operation that would break them.
- The server checks altered note timelines for rhythm, tuplet, regroup, insertion and deletion edits. Meter corrections additionally check that all affected measures fit the new meter and genuine partial measures are shorter than a full bar.

The release quality threshold isn't decided yet.

## Data handling

- The server receives the raw key over HTTPS on submission and authenticates to OpenRouter using the Bearer header. Keep request bodies, cookies and key headers out of any proxy or diagnostic logs.
- The page keeps the temporary sealed token or remembered device reference in memory. PianoMapper leaves both out of browser storage and app backups. **Forget** clears the temporary page token. A copied temporary token and its matching cookie can still work until expiry.
- To stop every copy, delete or rotate the key at [openrouter.ai](https://openrouter.ai/settings/keys). The server checks the key with OpenRouter before each import, so a sealed copy of a deleted key stops working.
- Each import needs a header and the matching random `Secure`, `HttpOnly`, `SameSite=Strict` cookie. Remembering makes the cookie persistent. Protect it like a password because it can restore the reference. Saving in another tab replaces the cookie.
- With explicit consent, PostgreSQL stores the encrypted key bound to a hash of the device cookie and two expiration times. Expired entries cannot authorize imports. The server removes expired rows when it next looks up or saves a remembered key. **Forget** deletes the matching row and clears the cookie. Clearing site data alone can leave a row until expiry. Database backups can retain older ciphertext. See [OWASP secrets management](https://cheatsheetseries.owasp.org/cheatsheets/Secrets_Management_Cheat_Sheet.html).
- [OpenRouter provider routing](https://openrouter.ai/docs/guides/routing/provider-selection) requests zero data retention (`zdr: true`) and denies data collection (`data_collection: "deny"`). OpenRouter may still allow safety retention for abuse prevention. For strict zero retention, choose ZDR only in the account privacy settings or guardrails and disable prompt logging. A model with no eligible provider may be unavailable.
- The library doesn't store the image. Conversion uses temporary files, and the browser may hold the image in memory for a retry.
- The normalized original and improved `.mxl` files stay with their own library records. Deleting one score removes its file and leaves the other intact.
- Import ids and request hashes stay behind so a retry can't recreate deleted versions.
- Later library edits change the saved score, not its kept source `.mxl`.

## Route

See the [key submission, restoration, removal and import routes](http-api.md#score-routes).

## Live evaluation

The [complex PDF corpus](../PianoMapper.Tests/Fixtures/complex-score-import/README.md) contains freely licensed real scores, captured Audiveris output and a separate opt-in live evaluation that actually runs PDF recognition, rendering and model review. It records the original and improved archives and per-case outcomes for manual comparison.

The live fixture evaluation runs apart from ordinary tests, calls OpenRouter directly with a key you pass in, and can cost money. Set a credit limit on the key, export `AiScoreReview__Model` (for example with `set -a; . ~/.config/pianomapper-ai.env; set +a`) and the key as `OPENROUTER_API_KEY`, then run:

```bash
read -r -s -p 'OpenRouter API key: ' OPENROUTER_API_KEY && printf '\n' && export OPENROUTER_API_KEY
PIANOMAPPER_LIVE_AI_EVALUATION=1 \
PIANOMAPPER_AI_EVALUATION_OUTPUT=/tmp/pianomapper-ai-evaluation \
dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter 'FullyQualifiedName~LiveAiScoreReviewEvaluationTests' --logger 'console;verbosity=detailed'
```

- `PIANOMAPPER_AI_EVALUATION_OUTPUT` must be an absolute path. The per-case summary lines appear only with `verbosity=detailed`.
- Each run submits six fixture cases. `PIANOMAPPER_AI_EVALUATION_RUNS` sets repetitions from 1 to 5 (default 1).
- The test uses a 120-second timeout per case and the default image, XML and response limits. The client accepts only the official OpenRouter endpoint. Each case may retry once as described above.

The output directory gets a unique run folder holding:

- each validated response and each corrected `.mxl`
- the provider's raw answer for a failed or rejected case (`*.raw-response.json`)
- `results.json`: status (`no_changes`, `improved`, `partially_improved`, `unsupported_only`, or the failure), operation count, changes left to the learner, latency, provider-reported model, tokens and cost, and error counts
- `manual-review.md`: those counts, the changes left to the learner, and every differing field per case

The test counts errors against the reference MusicXML, per event and field (existence, rest or note, pitch, rhythm, fingering), matching events at one onset by pitch first: corrected, introduced, untouched, and changed but still wrong. A missing or extra event counts once. A field it hid that an insertion or swap then gets wrong counts as changed but still wrong, never introduced.

`manual-review.md` leaves the coverage and justification check to you: compare the files with the images before drawing a quality conclusion. Refused or failed calls may still cost money that the report doesn't show; check OpenRouter activity.
