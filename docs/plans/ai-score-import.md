# Implementation plan: AI-improved image score import

Date: 2026-11-28

## Goal and request

After an image import produces an Audiveris MusicXML file, use a vision-capable model through OpenRouter to compare it with the original image and automatically apply corrections. Persist the original and AI-improved `.mxl` files and make both versions available in the hosted score library, with ` - AI-improved` appended to the improved score's title. Keep the original intact and usable if improvement fails.

## Current context

- `ScoreFilePicker` and `ScoreFileImporter` send JPEG/PNG images to `/api/score-images/convert`; the converter preprocesses the image, runs Audiveris and returns an `.mxl`. `AudiverisMusicXmlNormalizer` repairs and validates the result with `MusicXmlScoreReader`.
- The client reads one returned `.mxl` into a `Score`. `SavedScoreRepository` saves a serialized score as PostgreSQL JSON, and saving is currently a separate user action. The library does not retain source files. Therefore two library records alone would not preserve two MusicXML files.
- `k8s-toolkit` and `rfc-rag` configure the OpenAI .NET client against OpenRouter and adapt it to `IChatClient`; the former also has retry and request-header patterns. These are integration examples, not a proven music-recognition solution.
- The normalizer may modify raw Audiveris output. In this plan **original** means the normalized `.mxl` the app would otherwise import; it is the baseline actually compared with the AI version.

## Scope and decisions

- Hosted JPEG/PNG Audiveris import only for the first slice. Existing direct MusicXML import, standalone PWA and the opt-in oemer retry retain their behavior.
- The user explicitly enables AI improvement before an import. Tell them the image and score are sent to an external provider and that requests may incur cost. No key or disabled feature leaves existing import behavior available.
- A successful AI-enabled import automatically saves two independent score records and their corresponding actual `.mxl` bytes. The original retains its title; the other uses ` - AI-improved` in both its library title and MusicXML work/movement title. Load the improved score by default and offer access to the original. Distinguish them by IDs, never by title alone; duplicate imports must not overwrite older records.
- Preserve the exact baseline bytes before AI modification. Persist valid `.mxl` bytes, not just regenerated `Score` JSON. Provide a download for each saved source file. Do not persist the uploaded image by default.
- Failure to improve or validate must not create a misleading improved version. Save and load the original when possible and show the failure; report database failures honestly and retain a usable in-memory original. Two-record success must be atomic; a retry must not silently create duplicate pairs.
- AI changes are automatic after validation, not suggestions requiring per-edit approval. Validation checks structural integrity, not musical truth; the UI must not call the result verified or guarantee accuracy.

## Proposed data flow

1. Buffer the upload with the existing 10 MiB bound; retain original bytes and content type for the vision request while passing a fresh stream to Audiveris.
2. Normalize the `.mxl`; extract its declared score XML safely. Send the image and readable XML to a configurable vision model via a server-side OpenRouter client. Use bounded requests and structured output. Do not send a ZIP as if it were readable text.
3. Ask the model for targeted, structured corrections with stable part/measure/event identifiers, expected old values and replacement values, plus a brief explanation. Apply valid operations in deterministic code to a copy of the XML; never execute model-generated code. Clearly define supported operations and fail closed on unknown, ambiguous, conflicting, out-of-range or stale targets. Include additions/deletions where supported, rather than claiming arbitrary score repairs work.
4. Repackage as `.mxl`, parse with the existing reader, and check supported music/timing invariants. Reject an invalid or incomplete response, truncation, unsupported operations, or a result that cannot be read. Preserve untouched XML and notation; validate that the baseline has not changed. Treat no proposed changes as a successful review with zero edits only if the model completed the entire request.
5. Store both `.mxl` artifacts and their parsed score records as a single transaction; return their IDs, status and change summary. Surface partial/failure states without inventing an improved result.

## Phased tasks

### 1. Establish representative evaluation and contracts

- [x] Assemble a small, redistributable fixture set of source images, known-good MusicXML and known Audiveris errors covering pitches, rhythm, rests, chords, both staves and fingering; include a clean score and dense/multi-system score. Document how each comparison is judged.
- [x] Define stable correction addressing and a versioned bounded response contract, including no-change, uncertainty, incomplete coverage and unsupported edits. Define an initial explicit set of edit operations after inspecting representative XML; do not assume every error can be fixed.
- **Acceptance:** Fixtures distinguish true corrections from introduced regressions; contract addresses repeated notes and chords unambiguously and specifies refusal/failure outcomes.
- **Verification:** Review fixtures against source image manually; contract examples cover duplicates, ambiguous targets and malformed output. Dependencies: none. Likely areas: test fixtures, `PianoMapper.Server/Omr`.

### 2. Retain and retrieve paired MusicXML artifacts

- [x] Extend the repository's existing database initialization/versioning conventions to store bounded `.mxl` bytes and a relation between the two score versions; preserve compatibility with existing score records and their CRUD flows. Avoid a global title uniqueness requirement.
- [x] Add a transactional pair creation operation and authorized-by-existing-app access to retrieve/download each artifact. Make repeat requests idempotent with an import identifier; define deletion behavior so deleting one version does not unexpectedly delete the other.
- **Acceptance:** Original and improved files round-trip byte for byte, remain separately loadable, and are independently named; old records still load without an artifact. A failed second insert leaves no partial pair.
- **Verification:** PostgreSQL integration tests cover transaction rollback, duplicate/retry behavior, retrieval, missing artifacts, migration/upgrade and independent delete. Dependencies: task 1. Likely areas: `PianoMapper.Server/Persistence`, saved-score endpoints/contracts, integration tests.

### Checkpoint A

- [x] Confirm the library actually stores and retrieves `.mxl` files, not only score JSON, and that existing saved scores work unchanged.

### 3. Implement bounded OpenRouter vision client

- [x] Add server-side options for enablement, API key, image-capable model, endpoint, timeout and request/response limits; validate configuration without exposing secrets. Follow the existing repos' OpenAI-compatible `IChatClient` approach where compatible with image and structured response requirements.
- [x] Send the original image as an image content part and extracted XML as text, with a versioned instruction and response schema. Configure a specific model rather than assuming the other repos' text or embedding models support vision; bound context and report excessive input as unsupported instead of silently truncating it. Use cancellation and limited retries for transient errors.
- **Acceptance:** Key stays server-side, payload has the correct original image and XML, and malformed, refused, truncated, timed-out or oversized results are distinguishable failures. No score/image/key is logged.
- **Verification:** Mock HTTP/client tests assert request shape, limits, model selection, cancellation, retry limits and failure handling; no paid network call in ordinary tests. Dependencies: task 1. Likely areas: new server AI service/options and DI in `Program.cs`.

### 4. Apply and validate automatic corrections

- [x] Implement a deterministic XML patcher for the agreed operation set with stable lookup, precondition checks and all-or-nothing application. Preserve unrelated XML and use safe XML/ZIP processing with size and entry limits. Record a human-readable change summary.
- [x] Package a separate improved `.mxl`, suffix its title, and validate with `MusicXmlScoreReader` and relevant structural/musical consistency checks. Reject unsupported changes, invalid timing, missing or ambiguous targets, conflicting operations, response truncation and unreadable output; do not mutate the original.
- **Acceptance:** A valid pitch/rhythm correction changes the intended event only; unsupported or invalid corrections yield no improved artifact. Both baseline and improved archives remain readable; structural validation is not described as proof of correctness.
- **Verification:** Focused tests use real MusicXML fixtures for chord addressing, both staves, notes/rests, additions/deletions in the supported contract, title, unchanged XML, validation failure and hostile/malformed responses. Dependencies: tasks 1 and 3. Likely areas: server OMR services and unit tests.

### Checkpoint B

- [x] With a fake model, perform image → baseline → corrected `.mxl` → parser end to end and verify exact intended changes and original preservation.

### 5. Integrate import and persistence

- [x] Introduce an explicit AI-enabled import path or versioned response contract; keep the existing conversion endpoint compatible. Buffer the source safely, run the existing conversion first, invoke improvement and persist the pair transactionally.
- [x] Define statuses for success with changes, success with no changes, improvement unavailable/failed, validation failure, persistence failure and cancellation. Return only artifacts/IDs that actually exist. On AI failure save the original alone when the database is available; if storage fails, return the original for in-memory use and explain it was not saved.
- **Acceptance:** A successful AI-enabled import saves both versions and loads the improved score; failure never overwrites or loses the original or claims that the improved version exists. Disabling AI leaves the original endpoint and import unchanged.
- **Verification:** Endpoint/integration tests with fake converter, model and database cover every status, cancellation, bounded input, retries and duplicate request IDs. Dependencies: tasks 2–4. Likely areas: `Program.cs`, import contracts, server orchestration and tests.

### 6. Expose the workflow in the client

- [x] Add an explicit AI-improvement choice to the image picker, explain external transfer/cost and indicate progress through conversion and improvement. Handle disabled/unconfigured service, timeouts and storage failures clearly; avoid leaking internal error details.
- [x] Display the improved result, correction summary and a direct way to open the saved original. Show both named versions in the library and allow each stored `.mxl` to be downloaded. Handle no changes honestly; ensure accessibility and avoid affecting direct MusicXML and oemer imports.
- **Acceptance:** A user can find, open and download both versions after success; original-only and unsaved fallback states are clear. A no-change review is not represented as a guaranteed accurate score.
- **Verification:** Component/client tests for opt-in, all result states, labels, downloading and original selection; manual hosted browser check including database unavailable. Dependencies: task 5. Likely areas: `ScoreFilePicker.razor`, `ScoreFileImporter`, `SavedScoreLibrary.razor`, `Piano.razor` and client contracts.

### 7. Evaluate quality and document operations

- [ ] Run an explicitly configured live evaluation on the fixture set with one or more vision models. Measure errors corrected, errors introduced, untouched errors, invalid outputs, cost and latency per score; manually compare results against images and reference MusicXML. Record model/version and repeatability. Tune only against the evaluation, not an assumption that structural validity equals accuracy.
- [x] Document setup, supported operations, file retention/deletion, provider data transfer, model selection, expected cost/latency, limitations, failures, and local/PWA behavior. Follow repository test and README verification skills during implementation.
- **Acceptance:** The evaluation reports both improvements and regressions, including dense scores and no-change cases; release guidance does not promise accurate recognition. A failure to reach acceptable quality is explicitly reported before treating the feature as ready.
- **Verification:** Focused unit/integration tests plus the repository's applicable test tiers and hosted manual import/download/reopen; live tests remain separately gated and billed. Dependencies: tasks 5–6.

### Final checkpoint

- [ ] Review changes, test evidence and docs against the acceptance criteria; confirm original preservation on every failure path and demonstrate reopening both saved `.mxl` files.

## Risks and mitigations

| Risk | Mitigation |
| --- | --- |
| Vision model makes convincing but wrong changes | Keep both files; show change summary and caution; benchmark regressions on ground truth. |
| Long or dense score exceeds image/context limits | Explicit bounded input and incomplete-coverage failure; consider aligned per-system crops only after a measured need, with no silent partial success. |
| Patches break XML or musical timing | Typed operations, old-value preconditions, atomic application, parser and consistency checks; reject invalid output. |
| Duplicate records or loss on failure | Transaction, import idempotency, explicit original-only fallback, no title-based identity. |
| Request latency, cost, rate limits or data disclosure | Explicit opt-in, server-side key, bounded timeout/retries and usage reporting where available; document provider handling and image transfer. |
| Raw XML unsupported by existing reader or normalization discards content | Keep the normalized baseline exactly, compare preservation in fixtures, report unsupported constructs rather than silently rewriting them. |

## Open questions and assumptions for review

1. The plan interprets “save” as automatically adding both versions to the hosted library **and** retaining downloadable `.mxl` artifacts; current library storage does neither automatically. Confirm if local downloads were intended instead.
2. The plan makes external AI processing opt-in per import, consistent with the prior proposal; choose whether it should instead default on when configured.
3. What quality threshold and acceptable cost/latency should gate release? Select the vision model after the fixture evaluation rather than inheriting a text-only default.
4. The first version covers Audiveris image imports only; decide later whether to include oemer and directly uploaded MusicXML with an accompanying image.
