# AI image review (optional, experimental)

The hosted app can send an image or PDF import, along with the MusicXML Audiveris recognized from it, to an OpenRouter vision model. The model proposes corrections, and the server applies the ones it can check. AI review is off by default.

Direct MusicXML imports, the standalone PWA, and the [alternate recognizer](user-guide.md#alternate-recognizer) never use it.

## Using it

Select **Check online AI review availability**. If the server offers review, select **Improve image and PDF imports with AI (experimental)** before choosing a file. The choice resets after that file. The check runs only on learner action. MusicXML remains available without the server.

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
- `AiScoreReview__ApiKey`: an OpenRouter API key. Pass it through environment variables or your deployment's secret store, never the client or source control.
- `AiScoreReview__Model`: a model you pick that accepts images and supports strict JSON-schema responses. There is no default.

Enabled without a key or model, the server still starts, reports AI review as unavailable, and the picker hides the option. `GET api/score-images/capabilities` answers `{"isAiReviewAvailable": true|false}` and never includes the key or model.

PDF review also needs Java and PDFBox (`Omr__JavaExecutable`, `Omr__PdfRendererClassPath`). `make` sets both up when AI review is on; see [docs/make.md](make.md#what-make-does).

### Local key file

Create an [OpenRouter API key](https://learn.openrouter.ai/courses/first-request/create-an-api-key) with a credit limit and keep the settings in `~/.config/pianomapper-ai.env` (or `$XDG_CONFIG_HOME/pianomapper-ai.env`), outside the repository and readable only by you (`chmod 600`):

```bash
# ~/.config/pianomapper-ai.env
export AiScoreReview__ApiKey='sk-or-...'
export AiScoreReview__Model='openai/gpt-6.1-sol'
export AiScoreReview__Enabled=true
```

`make`, `make run-release`, and `scripts/run-web.sh` source that file with Bash on every start when it exists, print only its path, and start as before when it doesn't. A variable already set in your environment wins over the file, so `AiScoreReview__Enabled=false make` turns review off for one run. The model above is the first candidate from the [model research](ai-score-import-models.md).

### Without a file

Enter the key without echoing it or leaving it in shell history:

```bash
read -r -s -p 'OpenRouter API key: ' AiScoreReview__ApiKey
printf '\n'
export AiScoreReview__ApiKey AiScoreReview__Model='openai/gpt-6.1-sol' AiScoreReview__Enabled=true
make
```

After you stop the app, `unset AiScoreReview__ApiKey` removes the key from that shell.

### Limits and validation

Defaults for every `AiScoreReview__*` setting are in the [environment variable table](make.md#environment-variables). Beyond that table:

- `AiScoreReview__Endpoint` must be HTTPS with no credentials, query, or fragment.
- `AiScoreReview__TimeoutSeconds` covers the whole model request, retry wait included. Audiveris runs first under its own timeout.
- The size limits can only go down. The server rejects inputs over a limit instead of truncating them.
- The server checks these settings only when AI review is enabled. An invalid value then stops startup with a message that names it, for example `AiScoreReview:TimeoutSeconds must be between 1 and 3600.`

## Retries, logging, and cost

The server retries a review at most once, and only after HTTP 429, 502, or 503: the provider refused or failed the request before the model answered. It waits for the provider's `Retry-After` (seconds or a date), or one second without one, and skips the retry when that wait exceeds 30 seconds or won't fit in the remaining timeout. It never retries HTTP 504, because the model may already have run and billed you.

Each review writes one log line: outcome, attempts, latency, model, provider, input and output tokens, and reported cost. Failures add the failure kind and the provider's HTTP status, rejected corrections add the reason, and storage failures add the database error. The key, image, MusicXML, and model output never reach the log.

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

- The image and score go to OpenRouter and the model provider it selects. Read their data-handling policies.
- The library doesn't store the image. Conversion uses temporary files, and the browser may hold the image in memory for a retry.
- The normalized original and improved `.mxl` files stay with their own library records. Deleting one score removes its file and leaves the other intact.
- Import ids and request hashes stay behind so a retry can't recreate deleted versions.
- Later library edits change the saved score, not its kept source `.mxl`.

## Route

`POST api/score-images/convert-with-ai` is documented in [docs/http-api.md](http-api.md#score-routes).

## Live evaluation

The [complex PDF corpus](../PianoMapper.Tests/Fixtures/complex-score-import/README.md) contains freely licensed real scores, captured Audiveris output and a separate opt-in live evaluation that actually runs PDF recognition, rendering and model review. It records the original and improved archives and per-case outcomes for manual comparison.

The live fixture evaluation runs apart from ordinary tests and can cost money. Set a credit limit on the OpenRouter key, export `AiScoreReview__ApiKey` and `AiScoreReview__Model` (for example with `set -a; . ~/.config/pianomapper-ai.env; set +a`), then run:

```bash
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
