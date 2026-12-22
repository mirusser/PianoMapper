# AI image review (optional, experimental)

The hosted app can send an image or PDF import, along with the MusicXML Audiveris recognized from it, to an OpenRouter vision model. The model proposes corrections, and the server applies the ones it can check. AI review is off by default. Each learner brings their own OpenRouter key, which pays for their reviews; the server has no key of its own.

Direct MusicXML imports, the standalone PWA, and the [alternate recognizer](user-guide.md#alternate-recognizer) never use it.

## Using it

1. Create an [OpenRouter API key](https://learn.openrouter.ai/courses/first-request/create-an-api-key) just for PianoMapper and give it a low credit limit.
2. In **Saved scores**, paste it into **OpenRouter key** and select **Save key**. Tick **Don't remember** first to keep it for this visit only. The card then shows **Key saved** and the credit left on the key; **Forget** asks first, then removes it from this browser.
3. Select **Improve image and PDF imports with AI (experimental)** before choosing a file. The choice resets after that file. MusicXML remains available without the server.

The key's credit limit is the real cap on what a lost or misused key can cost. The browser keeps only a sealed copy (see [Data handling](#data-handling)), but anyone who has that copy and can reach the same server can spend the key's credit through it until the key is deleted at OpenRouter.

The credit shown is what OpenRouter reported before the last import started, so it doesn't include that import's review.

### Before recognition starts

Every AI import first checks that the server has AI review set up, that it can open your sealed key, and that OpenRouter accepts the key. This check runs no model and costs nothing. If any part fails, nothing is converted or saved, and the picker says why:

| Message | Cause | Next step |
| --- | --- | --- |
| AI review is not set up on this server. | AI review is off, or no model is set. | **Import without AI**, or ask whoever runs the server. |
| AI review needs a secure (HTTPS) connection to the server. | The page was opened over plain HTTP, for example `http://192.168.1.20:5080` on a phone. | Open the HTTPS address. Over plain HTTP, AI import isn't available. |
| Enter your OpenRouter key to import with AI. | No key was saved, or the server can no longer open the sealed copy (its key ring was replaced). | Enter the key, then **Retry AI import**. |
| OpenRouter did not accept your key. Enter it again. | The key was revoked or mistyped. | Enter it again, then **Retry AI import**. |
| Your OpenRouter key has no credit left. | Nothing is left of the key's limit or the account's credit. | Add credit or raise the limit at openrouter.ai, then **Retry AI import**. |
| OpenRouter could not be reached to check your key. | OpenRouter didn't answer within 15 seconds. | **Retry AI import**. |
| Could not reach the server for AI review. | No connection to the server. | **Retry AI import** or **Import without AI**. |

The file stays ready either way: **Retry AI import** sends it again under the same import ID, and **Import without AI** reads it with Audiveris alone. A key the server couldn't open or OpenRouter refused is forgotten, so the key field comes back.

If the credit runs out during the review itself, the import still saves the original, with "Your OpenRouter credit ran out during the AI review. The original was saved."

For a PDF, the server renders every page as a PNG with PDFBox and sends all of them in one request.

What lands in the library:

| Outcome | Result |
| --- | --- |
| The review changes the score | The original and a separate ` - AI-improved` score, each with its own `.mxl`. The improved one opens first; the picker can reopen the original. |
| Some changes it can make, some it can't | The improved score keeps what it could change. The picker says the score is still incomplete and lists the rest for you to fix by hand. These are the model's own descriptions, not checked edits. |
| No changes, or only changes it can't make | The original alone, with a note saying so (and the list, if any). |
| The review fails | The original alone, when storage works. |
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

The key route and AI import answer only over HTTPS. `make` serves `https://localhost:5443`; a phone that reaches the server at `http://<address>:5080` on the local network can't use AI import.

The server seals keys with ASP.NET Core Data Protection (application name `PianoMapper`, purpose `PianoMapper.AiScoreReview.OpenRouterKey.v1`) and keeps its key ring in the default place, `~/.aspnet/DataProtection-Keys` when it runs on a machine. `make` and `make run-release` share that ring. The ring isn't encrypted at rest, so keep the folder readable only by the account that runs the server. If the ring is deleted, or the server moves to a machine or container without it, every sealed key stops opening and learners are asked to enter their key again.

PDF review also needs Java and PDFBox (`Omr__JavaExecutable`, `Omr__PdfRendererClassPath`). `make` sets both up when AI review is on; see [docs/make.md](make.md#what-make-does).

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

- `AiScoreReview__Endpoint` must be HTTPS with no credentials, query, or fragment.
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

- Your OpenRouter key goes to the server once, over HTTPS, when you select **Save key**. The server checks it with OpenRouter and answers with a sealed copy that only this server can open; the answer isn't cached.
- The browser keeps the sealed copy in local storage, not in the IndexedDB library, so backups never include it. With **Don't remember** it stays in memory until the tab closes. **Forget** removes it from this browser only.
- To stop every copy, delete or rotate the key at [openrouter.ai](https://openrouter.ai/settings/keys). The server checks the key with OpenRouter before each import, so a sealed copy of a deleted key stops working.
- Each AI import sends the sealed copy back in a request header. The server opens it for that import and doesn't store the key.
- The image and score go to OpenRouter and the model provider it selects. Read their data-handling policies.
- The library doesn't store the image. Conversion uses temporary files, and the browser may hold the image in memory for a retry.
- The normalized original and improved `.mxl` files stay with their own library records. Deleting one score removes its file and leaves the other intact.
- Import ids and request hashes stay behind so a retry can't recreate deleted versions.
- Later library edits change the saved score, not its kept source `.mxl`.

## Route

`POST api/score-images/ai-key` and `POST api/score-images/convert-with-ai` are documented in [docs/http-api.md](http-api.md#score-routes).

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
- The test uses fixed settings: a 120-second timeout per case and the default image, XML, and response limits, whatever `AiScoreReview__TimeoutSeconds` and the limit variables say. It honors `AiScoreReview__Endpoint`. Each case may retry once as described above.

The output directory gets a unique run folder holding:

- each validated response and each corrected `.mxl`
- the provider's raw answer for a failed or rejected case (`*.raw-response.json`)
- `results.json`: status (`no_changes`, `improved`, `partially_improved`, `unsupported_only`, or the failure), operation count, changes left to the learner, latency, provider-reported model, tokens and cost, and error counts
- `manual-review.md`: those counts, the changes left to the learner, and every differing field per case

The test counts errors against the reference MusicXML, per event and field (existence, rest or note, pitch, rhythm, fingering), matching events at one onset by pitch first: corrected, introduced, untouched, and changed but still wrong. A missing or extra event counts once. A field it hid that an insertion or swap then gets wrong counts as changed but still wrong, never introduced.

`manual-review.md` leaves the coverage and justification check to you: compare the files with the images before drawing a quality conclusion. Refused or failed calls may still cost money that the report doesn't show; check OpenRouter activity.
