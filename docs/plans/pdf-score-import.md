# Plan: PDF score import

**Date:** 2026-11-28
**Goal:** Let the score import accept PDF files as well as MusicXML, JPEG and PNG. Audiveris recognizes every page of a PDF as one score, and the opt-in AI review sends every page, rendered as an image, to the model in one request.

Status: standard and AI PDF import implemented; Phase 2 live-provider review and Phase 3 documentation remain.

## Context

Onboarding facts, checked against the code on 2026-11-28 (commit `c1cfbcf`):

- **Web client**
  - `PianoMapper.Web/Components/ScoreFilePicker.razor`: the label reads "MusicXML or score image (maximum 10 MiB)", and the `accept` list covers MusicXML and JPEG/PNG only. Bytes are kept (`imageBytes`/`failedImage`) only when `ScoreFileImporter.IsImageFile` is true, and a kept failed file is what makes the picker offer "Try alternate recognizer".
  - `PianoMapper.Web/Importing/ScoreFileImporter.cs`: `ReadAsync`, `ReadWithAlternateRecognizerAsync`, `IsImageFile` and `ReadWithAiAsync` all gate on `ScoreImageApi.ImageMediaTypes`.
  - `PianoMapper.Web/Importing/AiScoreImportFlow.cs`: `Handles` uses `IsImageFile`. `ImportFailedStatus` offers "the alternate recognizer", and `RetryFailedStatus` says "original image".
  - `PianoMapper.Web/Importing/AiScoreImportStatus.cs`: fixed text per status, which includes "Check the score against the image".
  - `PianoMapper.Web/Program.cs`: the importer's `HttpClient` already has an infinite timeout.
- **Core:** `PianoMapper.Core/Scores/ScoreImageApi.cs` holds the routes, headers, `MaximumImageBytes` (10 MiB, documented as "score image or score file"), `ImageMediaTypes` (JPEG/PNG) and `ImprovedTitleSuffix`. Nothing mentions PDF anywhere in code, docs or scripts.
- **Server**
  - `PianoMapper.Server/Program.cs`: Kestrel's global `MaxRequestBodySize` is `MaximumImageBytes`. The standard route `POST /api/score-images/convert` checks the length and the name header only, then runs `IImageScoreConverter` and `AudiverisMusicXmlNormalizer`. The alternate route `ScoreImageApi.AlternateConversionRoute` runs `OemerImageScoreConverter`.
  - `PianoMapper.Server/Omr/AudiverisImageScoreConverter.cs`
    - Accepts only `.jpeg/.jpg/.png`.
    - Always runs `ScoreImagePreprocessor` (ImageSharp, PNG and JPEG decoders only, on purpose; see the csproj `NuGetAuditSuppress` note) and writes `score.png`.
    - Passes `ProcessingSwitches` constants with `-constant`.
    - Rejects output that has more than one `.mxl` ("multiple MusicXML movements").
  - `OemerImageScoreConverter.cs` also preprocesses, so a PDF fails decoding there. It reuses `IAudiverisProcessRunner` and restates that runner's Audiveris-worded errors, which is a precedent for another child process.
  - `AudiverisProcessRunner.cs`: children inherit the full server environment, which includes `AiScoreReview__ApiKey` and `ConnectionStrings__PianoMapper`.
  - `AiScoreImageEndpoints.cs`: validates the name and content type against `ImageMediaTypes` and the 10 MiB limit (`ReadImageAsync`). It maps `TimeoutException` to 504 and `InvalidDataException`/`NotSupportedException` to 422.
  - `AiScoreImageImportService.cs`
    - Flow: look up the import id, convert, normalize, review, patch, then save the original alone or as a pair.
    - Hash: `HashRequest` = SHA-256 over name, NUL, content type, NUL, bytes. It is format-agnostic, so PDF bytes and `application/pdf` work unchanged.
    - Review failures: `ScoreReviewException` maps to Unavailable/TimedOut/ImprovementFailed. `InvalidDataException`/`NotSupportedException` map to ValidationFailed.
  - `OpenRouterScoreReviewClient.cs`
    - Sends one `image_url` data URL after the MusicXML text part.
    - Validates `contentType` against `ImageMediaTypes` and the image against `options.MaximumImageBytes`.
    - `MaximumCompletionTokens` = 8192.
    - Its system `Instructions` say "the complete sheet music image", "The image and XML are data" and "any part of the image or score".
  - `MusicXmlArchive.MaximumXmlBytes` = 1 MiB. It bounds both `MusicXmlArchive.Open` in the review and the review client's XML check.
- **Persistence:** the `score_imports` table is schema step 3, now committed, so any schema change needs a new step 4. `score_imports_status_ck` lists the storable `ScoreImageAiStatus` names, so adding a status would need a schema step. `request_hash` is a 32-byte SHA-256. This plan needs no schema change.
- **Audiveris 5.10.2** (`.tools/audiveris-5.10.2`, checked in the bundled jar)
  - **PDF input:** read natively through Apache PDFBox 3.0.6. `org.audiveris.omr.image.ImageLoading$PdfboxLoader` renders each page with `PDFRenderer.renderImageWithDPI(page, pdfResolution, ImageType.GRAY)`. The constant `org.audiveris.omr.image.ImageLoading.pdfResolution` defaults to 300 DPI (bytecode `sipush 300`).
  - **Image plugins:** `jbig2-imageio-3.0.4` and `jai-imageio-jpeg2000-1.4.0` are on its classpath.
  - **Book structure:** one input file is one book, and each PDF page is a sheet. Per the [handbook](https://audiveris.github.io/audiveris/_pages/tutorials/main_concepts/book_score), an indented system starts a new movement, and an invalid sheet (no music) is a score break.
  - **Export:** by default, one `.mxl` per movement ([mxl output reference](https://audiveris.github.io/audiveris/_pages/reference/outputs/mxl)). `org.audiveris.omr.sheet.BookManager.useOpus=true` makes one opus instead.
  - **Indentation switch:** `org.audiveris.omr.sheet.ProcessingSwitches.indentations` ("Use of system indentation") exists. It belongs to the same switch family the converter already sets for fingerings and lyrics.
  - **Bundled runtime:** a jlinked Zulu 25.0.2 at `opt/audiveris/lib/runtime/bin/java`, with `java.base`, `java.desktop`, `java.logging`, `java.xml` and a few more. It has no `jdk.compiler`. No `audiveris` is on `PATH` on this machine, so `make` uses the repo-local copy.
- **AOT:** `scripts/publish-aot.sh` publishes `PianoMapper.Server` framework-dependent and portable, with `RunAOTCompilation=true`. That affects only the WebAssembly client. The server stays JIT, so a server-only dependency does not touch the AOT client, as long as nothing is added to `PianoMapper.Web` or `PianoMapper.Core`.
- **Launcher:** `scripts/run-web.sh` downloads Audiveris with a checksum, exports `Omr__*`, sources `~/.config/pianomapper-ai.env`, then `exec`s `dotnet run` or `publish-aot.sh --run`, so its exports reach both. Lesson 16 in `.agents/lessons.md` says `make` must not depend on separately installed tools.
- **Tests**
  - **Docker:** a bare `dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj` needs Docker (Testcontainers Postgres). `Category=Integration` marks the database tests.
  - **Live AI:** `LiveAiFactAttribute` (`PIANOMAPPER_LIVE_AI_EVALUATION=1`) gates the live evaluation in `LiveAiScoreReviewEvaluationTests`. It calls `OpenRouterScoreReviewClient.ReviewAsync` directly with a fixture PNG and a stored `-audiveris.mxl` baseline.
  - **Components:** tested with `HtmlRenderer` (`AiScoreComponentsTests`, which asserts "Improve image imports with AI").
  - **Audiveris:** never run by automated tests. `AudiverisImageScoreConverterTests` uses a fake runner.
  - **Fixtures:** in `PianoMapper.Tests/Fixtures/ai-score-import/` (876 KiB). `generate.py` uses Verovio 6.4.1, CairoSVG 2.9.1 and Pillow.
- **Glossary:** in `CONTEXT.md`, the entries "AI review", "Original and AI-improved version", "Import id" and "Source .mxl" are written in terms of an image (see Task 13).

## Request

Restated: add PDF as a fourth import format. A PDF is recognized by Audiveris, and the opt-in AI review works for PDFs as it does for images.

Settled user decisions, made 2026-11-28 in the parent session (not to be re-asked):

1. **Multi-page PDFs: "All pages, one score".** A multi-page PDF becomes a single score, with measures continuing across pages.
2. **AI review for PDFs: "Yes, no cap".** The server renders each page to an image and sends every page to the model in one request, whatever the page count. There is no page cap.
3. **Alternate recognizer (oemer) for PDFs: "Not for PDFs".** oemer stays JPEG/PNG only.

Acceptance criteria for the whole feature:

- [ ] A `.pdf` of at most 10 MiB loads through the standard import as one score, and the measures of page 2 follow those of page 1.
- [ ] With AI review opted in, a PDF import saves the Original and, when operations apply, the AI-improved version, under the same statuses, retry and Import id rules as images. The model request holds every page as an image, in page order, in one request.
- [ ] PDFs are never offered the alternate recognizer, and the alternate route never runs oemer on one.
- [ ] MusicXML, JPEG and PNG imports behave as before. In particular, a single-image AI review request is byte-identical to today's.
- [ ] `make` provisions everything repo-locally, and `make publish-release` still succeeds.
- [ ] README, `docs/make.md`, the AI contract and model docs, the fixtures README and `CONTEXT.md` describe PDF import.

## Architecture decisions

1. **Audiveris reads the PDF itself, on both the standard and the AI path.**
   - The upload goes to Audiveris unmodified as `score.pdf`, after a `%PDF-` header check. There is no ImageSharp step, because ImageSharp cannot read PDFs and must keep its PNG/JPEG-only decoders.
   - The Original of an AI PDF import is therefore exactly what a standard PDF import loads, as the glossary requires.
   - The .NET server process never parses a PDF.
   - The `ScoreImagePreprocessor` edge clearing does not apply to PDFs (see Risks).
2. **One score across pages:**
   - For PDFs only, add `-constant org.audiveris.omr.sheet.ProcessingSwitches.indentations=false`, so an indented system on a later page does not start a new movement. Image arguments stay unchanged.
   - Keep the guard against more than one `.mxl`, but give PDFs their own message. An invalid sheet still splits the book even with the switch, for example a blank or unreadable page between music pages, and joining such movements is out of scope (Open question 3).
   - Task 2 verifies all of this before any code is written.
3. **Page images come from Apache PDFBox's command-line `render` tool**, run as a child process on the Java runtime bundled with Audiveris. The comparison is below.
   - Pages are rendered grayscale at 200 DPI as PNG; Task 2 measures this choice.
   - The PDFBox jars are provisioned repo-locally by the launcher, only when AI review is enabled.
4. **The review request carries 1 to n images.**
   - The response contract stays version 2: addressing (part id, measure index, note index on the Original) already counts measures through the whole part, across pages.
   - A single-image request stays byte-identical.
   - A multi-page request uses page-aware wording and puts a "Page k of n" text part before each image.
   - `AiScoreReview__MaximumImageBytes` applies to each image (each page).
   - Per decision 2 there is no page count limit and no total-size limit.
5. **No new `ScoreImageAiStatus`**, because a new status would need schema step 4.
   - When no renderer is configured, the import gets `Unavailable`.
   - When rendering fails (exit code, timeout or bad output), it gets `ImprovementFailed`.
   - Both save the Original. A renderer timeout never escapes as 504.
6. **Limits:** PDFs share the 10 MiB upload limit (`ScoreImageApi.MaximumImageBytes`, Kestrel's limit, and the picker check). Open question 2 covers this. PDF rendering is bounded by the existing `Omr__TimeoutSeconds`, so it adds no new timeout setting.
7. **The alternate recognizer stays images-only.** The client never offers it for a PDF. The server route keeps rejecting PDFs through the preprocessor, and a regression test pins that.
8. **Names, kept surgical:**
   - Add `ScoreImageApi.PdfMediaType` (`application/pdf`) and `ScoreImageApi.RecognizedMediaTypes` (JPEG, PNG and PDF, by extension).
   - Keep `ImageMediaTypes`, which is still JPEG/PNG and still used by oemer and by the review client's per-page check. Also keep `MaximumImageBytes`, `IImageScoreConverter` and `AudiverisImageScoreConverter`, updating only their doc comments.
   - Add `IPdfPageRenderer` as the test seam the endpoint tests need. This follows the precedent of `IImageScoreConverter`.
9. **Renderer configuration:**
   - `Omr__JavaExecutable` and `Omr__PdfRendererClassPath` (the PDFBox app jar plus `jbig2-imageio`). PDF AI review is unavailable when either is unset.
   - The launcher sets both: Java comes from the Audiveris install's bundled runtime, and the jars from `.tools/pdfbox-<version>/`.

### Rasterizer comparison (AI-review page images only)

| Option | Licence | Parser attack surface | Provisioning (lesson 16) | AOT / native | Verdict |
| --- | --- | --- | --- | --- | --- |
| **PDFBox `render` CLI (`pdfbox-app` + `jbig2-imageio`) on Audiveris's bundled Java, child process** | Apache-2.0 | Memory-safe Java. Bugs are typically DoS (OOM or loops), and here they are bounded by `-Xmx`, a timeout and the kill of the process tree. It runs in a separate process with a scrubbed environment (Task 5). It is the same parser family Audiveris already runs on the PDF, so it adds no new parser family. | Two checksum-verified jar downloads into `.tools/` (a size check is part of Task 2), plus the Java that `make` already provisions with Audiveris | Nothing native in .NET. Server publish and WASM AOT are unaffected | **Recommended** |
| PDFium through NuGet (`PDFiumCore`, `bblanchon.PDFium.*`, `Docnet.Core`, or `PDFtoImage` with SkiaSharp) | PDFium BSD-3-Clause/Apache-2.0. Wrapper licences to confirm | Native C++ with JBIG2/JPX/font decoders that get regular memory-safety CVEs. It would run **in** the server process, which holds the OpenRouter key and the database connection string. It would be a second PDF engine next to Audiveris's PDFBox | NuGet restore (repo-local), with per-RID native binaries | Native files in the server's portable publish. It must never be referenced from Web or Core | **Fallback** only if Task 2 shows PDFBox cannot run |
| Ghostscript (`gs`) | AGPL-3.0 | PostScript interpreter with a history of `-dSAFER` sandbox escapes | System tool, which violates lesson 16 | External | Rejected |
| Poppler `pdftoppm` | GPL | Native C++ with CVEs | System tool, which violates lesson 16 | External | Rejected |
| MuPDF / ImageMagick (`magick` delegates to Ghostscript) | AGPL / mixed | Native code, or Ghostscript underneath | System tool | External | Rejected |
| Gray sheet images saved in Audiveris's `.omr` (`ProcessingSwitches.keepGrayImages` plus `-save`) | Apache/AGPL (Audiveris) | No extra parser | Already provisioned | None | Rejected: an undocumented internal format, unverified, and `-save` slows every import |
| Rendering in the browser (PDF.js) | Apache-2.0 | Browser sandbox | n/a | Client-side | Rejected: decision 2 says the server renders |
| ImageSharp | Apache-2.0 (2.x) | n/a | n/a | n/a | Cannot read PDFs |

**Why PDFBox:**

- The PDF is an untrusted upload. PDFBox keeps every PDF parse in memory-safe code, outside the process that holds secrets.
- It adds no parser family Audiveris does not already run on the same file.
- It needs no system tools.
- It adds nothing native to the .NET build or the AOT client.

Its costs:

- One more download, only when AI review is enabled.
- A JVM start, about a second, per AI PDF import.
- The model gets blank regions for JPEG 2000 (JPX) images, because the JPX plugin is left out over licence ambiguity (see Risks).

## Plan

All shell commands below may be prefixed with `rtk` per `AGENTS.md`. Follow `AGENTS.md` and `.agents/lessons.md`, use the `tdd`, `writing-tests` and `code-standards` skills, and write tests first.

### Phase 0: Baseline, fixtures and spike

- [ ] **Task 1: Record the test baseline, and generate PDF fixtures**
  - **Description:** Run the full suite once and note any failures that already exist. A memory note mentions an earlier failing canvas JS test, so later checkpoints compare against this baseline. Then extend `generate.py` and add small CC0 PDF fixtures:
    - `clean.pdf`: one page, vector, from `clean.musicxml`, so it can be compared with the PNG path.
    - `multipage.musicxml` and `multipage.pdf`: a new 16- to 24-bar CC0 piece with chords, eighths, a rest and fingerings. Verovio engraves it over 3 pages, `cairosvg.svg2pdf` renders each page, and they are merged.
    - `multipage-scanned.pdf`: the same pages rasterized, with slight rotation, blur and noise, as an image-only PDF written by Pillow (`save_all=True`).
    - `blank-page.pdf`: a music page, a blank page, then a music page, to reproduce an invalid-sheet split.
    - `two-pieces.pdf`: two separately engraved pieces, each with an indented first system, to exercise the indentation switch.
    - `encrypted.pdf`: one page, with a user password.

    Merging and encryption need one new pinned generator dependency, for example `pypdf` (BSD-3-Clause, exact version pinned in the script docstring). It is dev-only and never a runtime dependency.
  - **Acceptance criteria:**
    - [x] The baseline result (pass/fail counts and the names of any failures) is recorded in this plan's "Spike findings" section.
    - [ ] `generate.py` reproduces every new file deterministically. The fixtures README lists each file's role and the new dependency. The new files add less than about 2 MiB in total.
    - [ ] The music and the source MusicXML of new pieces carry the same CC0 dedication as the existing ones.
  - **Verification:**
    - [x] `dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj` (with Docker running): record the totals.
    - [ ] `python3 -I PianoMapper.Tests/Fixtures/ai-score-import/generate.py`, run twice, gives an unchanged `git status`. Run it in the venv that has the pinned packages.
    - [ ] Open each PDF in a viewer and confirm the page counts and content.
  - **Dependencies:** None.
  - **Files:** `PianoMapper.Tests/Fixtures/ai-score-import/generate.py`, `.../README.md`, the new `*.pdf` and `multipage.musicxml`.
  - **Scope:** M.

- [ ] **Task 2: Spike: verify Audiveris PDF behaviour and the PDFBox renderer (no production code)**
  - **Description:** Run the real tools on the fixtures and record the results under "Spike findings" below. The spike covers:
    - **Audiveris:**
      - Run it with the converter's current constants plus `-constant org.audiveris.omr.sheet.ProcessingSwitches.indentations=false` on `multipage.pdf`, `multipage-scanned.pdf`, `two-pieces.pdf` (with and without the switch), `blank-page.pdf`, `encrypted.pdf` and `clean.pdf`.
      - For each, record how many `.mxl` files come out and how they are named, the exit code, the stderr text and the wall time.
      - Load each `.mxl` through the app's MusicXML picker, and confirm the measure order across pages.
    - **Renderer:**
      - Download the latest PDFBox 3.0.x `pdfbox-app` jar from `archive.apache.org/dist/pdfbox/<v>/`, verified against Apache's published SHA-512 (and GPG signature, if practical). Download `org.apache.pdfbox:jbig2-imageio` from Maven Central, verified the same way. Put each in its own new, empty directory.
      - Run `.tools/audiveris-5.10.2/opt/audiveris/lib/runtime/bin/java -Djava.awt.headless=true -Xmx1g -cp "<app.jar>:<jbig2.jar>" org.apache.pdfbox.tools.PDFBox render -i <pdf> -format png -dpi 200 -color GRAY -prefix <out>/page`.
      - Record the output file naming, exit codes for encrypted and non-PDF input, PNG bytes per page at 150 and 200 DPI, wall time, and whether `multipage-scanned.pdf` renders.
    - **Sizes:** record the normalized MusicXML bytes per page of `multipage.pdf`'s result, to estimate when the 1 MiB XML limit stops AI review (Open question 4).

    Example Audiveris run:
    ```bash
    A=.tools/audiveris-5.10.2/opt/audiveris/bin/Audiveris; out=$(mktemp -d)
    "$A" -batch -transcribe -export \
      -constant org.audiveris.omr.sheet.ProcessingSwitches.fingerings=true \
      -constant org.audiveris.omr.sheet.ProcessingSwitches.lyrics=false \
      -constant org.audiveris.omr.sheet.ProcessingSwitches.lyricsAboveStaff=false \
      -constant org.audiveris.omr.sheet.ProcessingSwitches.indentations=false \
      -output "$out" -- PianoMapper.Tests/Fixtures/ai-score-import/multipage.pdf
    find "$out" -name '*.mxl'
    ```
  - **Decision gates. Stop and update this plan before Phase 1 if any fails:**
    - G1: `multipage.pdf` must give exactly one `.mxl`, and `two-pieces.pdf` must give one with the switch and two without. If not, re-plan Architecture decision 2.
    - G2: PDFBox `render` must run on the bundled runtime. If not, switch Task 7 to the PDFium fallback and confirm with the user, because it changes the attack surface.
    - G3: `blank-page.pdf`'s result decides the PDF split message (Task 3) and Open question 3.
  - **Acceptance criteria:**
    - [ ] Every item above is recorded with commands and numbers.
    - [ ] The gates are decided and written down.
    - [ ] No repository files change except this plan.
  - **Verification:**
    - [ ] `git status` shows only `docs/plans/pdf-score-import.md` changed.
  - **Dependencies:** Task 1.
  - **Files:** this plan only.
  - **Scope:** S, as investigation.

### Checkpoint: Spike

- [x] G1 and G2 pass, or the plan has been revised and re-approved.
- [x] The DPI choice for page images is confirmed or adjusted, based on the per-page PNG sizes.

### Phase 1: Standard PDF import, end to end

- [x] **Task 3: Server: Audiveris converts PDFs into one score**
  - **Description:**
    - Add `ScoreImageApi.PdfMediaType` and `ScoreImageApi.RecognizedMediaTypes`, and update the class summary.
    - In `AudiverisImageScoreConverter`, accept `.pdf`. For a PDF:
      - Copy the stream to `score.pdf`, skipping `ScoreImagePreprocessor`.
      - Require `%PDF-` within the first 1024 bytes; otherwise throw `InvalidDataException`, which becomes 422, without starting Audiveris.
      - Add the `indentations=false` constant.
      - Throw a PDF-specific `NotSupportedException` when more than one `.mxl` comes out. Base the wording on G3, for example: "Audiveris split this PDF into several scores, usually because a page between them has no readable music…".
    - Image arguments and messages stay unchanged.
    - Add an alternate-route regression test: a `.pdf` body answers 422, and oemer never starts (decision 3). This should already hold, because the preprocessor rejects the bytes.
  - **Acceptance criteria:**
    - [x] A PDF runs Audiveris with input `score.pdf`, the existing switches and `ProcessingSwitches.indentations=false`. JPEG and PNG arguments are byte-for-byte unchanged.
    - [x] Bytes that are not a PDF but are named `.pdf` fail before Audiveris runs. Two `.mxl` files from a PDF fail with the PDF message. One `.mxl` is returned.
    - [x] The alternate route rejects a PDF without running oemer.
  - **Verification:**
    - [x] `dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter "FullyQualifiedName~AudiverisImageScoreConverterTests"` (no Docker needed).
    - [x] `dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter "FullyQualifiedName~AlternateScoreImageEndpointTests"`.
    - [x] `dotnet build PianoMapper.slnx`.
  - **Dependencies:** Task 2.
  - **Files:** `PianoMapper.Core/Scores/ScoreImageApi.cs`, `PianoMapper.Server/Omr/AudiverisImageScoreConverter.cs`, `PianoMapper.Tests/UnitTests/AudiverisImageScoreConverterTests.cs`, `PianoMapper.Tests/IntegrationTests/AlternateScoreImageEndpointTests.cs`.
  - **Scope:** M.

- [x] **Task 4: Web: the picker and importer load PDFs, with no alternate recognizer**
  - **Description:**
    - `ScoreFileImporter.ReadAsync` posts a `.pdf` as `application/pdf` to the standard route. Add `IsRecognizedFile` (image or PDF), and keep `IsImageFile` as JPEG/PNG only, because it means "the alternate recognizer can take it".
    - `ReadWithAlternateRecognizerAsync` keeps rejecting PDFs without a request.
    - In the picker:
      - Add `.pdf,application/pdf` to `accept`.
      - Change the label to "MusicXML, score image or PDF (maximum 10 MiB)".
      - The "Supported score files" disclosure names PDFs: all pages become one score, and the alternate recognizer is for images only.
    - Because the picker keeps failed bytes only for images, a failed PDF still never offers the alternate recognizer.
  - **Acceptance criteria:**
    - [x] `ReadAsync("score.pdf")` posts `application/pdf` with the name header and parses the returned `.mxl`.
    - [x] `IsImageFile("score.pdf")` is false and `IsRecognizedFile("score.pdf")` is true. Uppercase `.PDF` works.
    - [x] The alternate method throws `NotSupportedException` for a PDF without calling the server.
  - **Verification:**
    - [x] `dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter "FullyQualifiedName~ScoreFileImporterTests|FullyQualifiedName~AiScoreComponentsTests"`.
    - [x] Manual check (Checkpoint 1).
  - **Dependencies:** Task 3 (constants).
  - **Files:** `PianoMapper.Web/Importing/ScoreFileImporter.cs`, `PianoMapper.Web/Components/ScoreFilePicker.razor`, `PianoMapper.Tests/UnitTests/ScoreFileImporterTests.cs`, `PianoMapper.Tests/UnitTests/AiScoreComponentsTests.cs` (only if an asserted string changes).
  - **Scope:** S/M.

### Checkpoint 1: Standard PDF import works end to end

- [x] `dotnet build PianoMapper.slnx` passes, and the full `dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj` matches the Task 1 baseline plus the new tests.
- [x] `make`, then load `clean.pdf`, `multipage.pdf` and `multipage-scanned.pdf` in the browser. Each loads as one score, page 2's measures follow page 1's, and playback runs through the page boundary.
- [x] `blank-page.pdf` and `encrypted.pdf` show readable errors, with no "Try alternate recognizer" button.
- [x] Route check:
  ```bash
  curl -sS -o /tmp/multipage.mxl -w '%{http_code}\n' -H 'Content-Type: application/pdf' \
    -H 'X-PianoMapper-Source-Name: multipage.pdf' \
    --data-binary @PianoMapper.Tests/Fixtures/ai-score-import/multipage.pdf \
    http://localhost:5080/api/score-images/convert
  ```
  It answers `200`.
- [ ] JPEG and PNG imports and the alternate recognizer behave as before.
- [ ] Review with the user before Phase 2.

### Phase 2: AI review for PDFs

- [x] **Task 5: Hardening: child processes do not inherit secrets (recommended; see Open question 6)**
  - **Description:** In `AudiverisProcessRunner`, remove from `ProcessStartInfo.Environment` every variable whose name starts with `AiScoreReview` or `ConnectionStrings`, case-insensitively, with either the `__` or the `:` separator. This covers Audiveris, oemer and the new PDF renderer, all of which parse untrusted uploads.
  - **Acceptance criteria:**
    - [x] A child started through the runner does not see `AiScoreReview__ApiKey` or `ConnectionStrings__PianoMapper`, and still sees `PATH` and `HOME`.
    - [x] Audiveris and oemer behaviour is otherwise unchanged.
  - **Verification:**
    - [x] A new `AudiverisProcessRunnerTests` sets the variables, runs `/usr/bin/env` through the runner, and asserts the output.
    - [x] `dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter "FullyQualifiedName~AudiverisProcessRunnerTests"`.
  - **Dependencies:** None (can run in parallel with Phase 1).
  - **Files:** `PianoMapper.Server/Omr/AudiverisProcessRunner.cs`, `PianoMapper.Tests/UnitTests/AudiverisProcessRunnerTests.cs`.
  - **Scope:** S.

- [x] **Task 6: Server: a PDF page renderer (PDFBox `render` child process)**
  - **Description:**
    - Add `IPdfPageRenderer` and its implementation `PdfBoxPageRenderer`. It takes the PDF bytes and returns the PNG pages in order. Its options are `JavaExecutable?`, `ClassPath?` and `Timeout` (= `Omr:TimeoutSeconds`).
    - Each run:
      - Writes `score.pdf` into a fresh temporary directory.
      - Runs `java -Djava.awt.headless=true -Xmx1g -cp <ClassPath> org.apache.pdfbox.tools.PDFBox render -i <pdf> -format png -dpi 200 -color GRAY -prefix <dir>/page` through `IAudiverisProcessRunner`, restating its errors for the renderer as the oemer converter does. Use the DPI and `-Xmx` values that Task 2 confirms.
      - Collects `page<N>.png`, or whatever naming Task 2 recorded, sorted by number. It requires the numbers 1..n to be contiguous, n ≥ 1, and every file to be non-empty with a PNG signature.
      - Deletes the directory in `finally`.
    - Failures:
      - Not configured: throw `PdfRendererUnavailableException`.
      - Exit code other than 0, missing or non-PNG output: throw a renderer-specific exception (not a bare `InvalidDataException`, which the service maps to ValidationFailed).
      - Timeout: throw `TimeoutException`.
    - Register it in `Program.cs` from `Omr:JavaExecutable` and `Omr:PdfRendererClassPath`, both optional.
  - **Acceptance criteria:**
    - [x] With a fake runner that writes `page1.png`..`page3.png`, the renderer returns three PNGs in page order (also with `page10` after `page9`), and the command line is exactly the expected argument list.
    - [x] A missing page, a non-PNG output, exit code 4, a timeout and an unconfigured renderer each produce the documented exception, and the temporary directory is removed every time.
    - [x] The renderer never logs or keeps PDF or page bytes.
  - **Verification:**
    - [x] `dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter "FullyQualifiedName~PdfBoxPageRendererTests"`.
    - [x] An opt-in real-tool test, skipped unless `PIANOMAPPER_PDF_RENDERER_TESTS=1` and the two settings are set, following the `LiveAiFactAttribute` pattern, renders `multipage.pdf` to 3 pages.
  - **Dependencies:** Task 2 (G2). Task 5 is recommended first.
  - **Files:** `PianoMapper.Server/Omr/IPdfPageRenderer.cs`, `PianoMapper.Server/Omr/PdfBoxPageRenderer.cs`, `PianoMapper.Server/Omr/PdfRendererOptions.cs` (or a record inside the renderer file), `PianoMapper.Server/Program.cs`, `PianoMapper.Tests/UnitTests/PdfBoxPageRendererTests.cs`.
  - **Scope:** M.

- [x] **Task 7: Review client: several page images in one request**
  - **Description:**
    - Change `OpenRouterScoreReviewClient.ReviewAsync` to take `IReadOnlyList<ScoreReviewImage>`, a new `(byte[] Content, string ContentType)` record, plus the XML.
    - **Validation:** at least one image is required. Every image must be non-empty, at most `options.MaximumImageBytes`, and of a type in `ScoreImageApi.ImageMediaTypes`, so a PDF is never sent. Any failure throws `UnsupportedInput` before anything is sent.
    - **One image:** the body must stay byte-identical to today's. Write a golden-body test **before** changing the code.
    - **Several images:**
      - The system instructions use page-aware wording in the three places that say "image". They state that the pages come in order, that measures continue from page to page, that `measureIndex` counts through the whole part rather than per page, and that some pages may hold no music.
      - The user content is the MusicXML text, then "Page k of n" text before each `image_url`.
    - Add the page count to the existing completion and failure log lines, without content.
    - Update the call sites: `AiScoreImageImportService` passes one image for now, and `LiveAiScoreReviewEvaluationTests` likewise.
    - `MaximumCompletionTokens` and the response contract do not change.
  - **Acceptance criteria:**
    - [x] A one-image request is byte-identical to the golden body captured before the change.
    - [x] A three-page request has, in order: the XML text, then "Page 1 of 3", image 1, "Page 2 of 3", image 2, "Page 3 of 3", image 3, each image as a PNG data URL.
    - [x] An oversized page, a page of type `application/pdf` and an empty list each fail as `UnsupportedInput` without an HTTP call. The log records the page count and never image or XML content.
  - **Verification:**
    - [x] `dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter "FullyQualifiedName~OpenRouterScoreReviewClientTests|FullyQualifiedName~ScoreReviewResponseValidatorTests"`.
    - [x] `dotnet build PianoMapper.slnx`.
  - **Dependencies:** None code-wise (can run in parallel with Task 6). Task 2 informs the wording.
  - **Files:** `PianoMapper.Server/Omr/OpenRouterScoreReviewClient.cs`, `PianoMapper.Server/Omr/ScoreReviewImage.cs`, `PianoMapper.Server/Omr/AiScoreImageImportService.cs` (call site only), `PianoMapper.Tests/UnitTests/OpenRouterScoreReviewClientTests.cs`, `PianoMapper.Tests/IntegrationTests/LiveAiScoreReviewEvaluationTests.cs` (call site only).
  - **Scope:** M.

- [x] **Task 8: AI endpoint and service accept PDFs and send every rendered page**
  - **Description:**
    - `AiScoreImageEndpoints.ImportAsync` validates the name and content type against `RecognizedMediaTypes`, so `.pdf` requires `application/pdf`.
    - In `AiScoreImageImportService`, for `application/pdf`:
      - Recognition is unchanged: Audiveris reads the PDF.
      - After normalization, and only when no saved import was found, call `IPdfPageRenderer` and pass every page to the review.
      - Map `PdfRendererUnavailableException` to `Unavailable`, and renderer failures and timeouts to `ImprovementFailed`, logged with their reason and no content. The Original is always saved.
    - `HashRequest` and persistence are unchanged, so a retry returns the saved result without re-rendering, and the same Import id with a different PDF is 409.
    - Error texts may say "file" instead of "image" where they cover both.
  - **Acceptance criteria:**
    - [x] With `FixtureConverter`, a fake renderer returning 3 PNGs and a `FakeModel` that suggests a change, the import is `Improved`, the pair is saved, and the model body carries the 3 pages in order and no `application/pdf` data.
    - [x] Renderer unavailable gives `Unavailable` with the Original saved. A renderer failure or timeout gives `ImprovementFailed` with the Original saved, never 504 and never `ValidationFailed`.
    - [x] A `.pdf` sent as `image/png`, or a `.png` sent as `application/pdf`, is 400. Repeating an Import id with the same PDF returns the saved import and does not call the renderer. Repeating it with another PDF is 409.
  - **Verification:**
    - [x] With Docker: `dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter "FullyQualifiedName~AiScoreImageEndpointsTests"`.
  - **Dependencies:** Tasks 3, 6 and 7.
  - **Files:** `PianoMapper.Server/Omr/AiScoreImageEndpoints.cs`, `PianoMapper.Server/Omr/AiScoreImageImportService.cs`, `PianoMapper.Tests/IntegrationTests/AiScoreImageEndpointsTests.cs`, `PianoMapper.Tests/IntegrationTests/PianoMapperServerFactory.cs` (only if the fake renderer needs registering there).
  - **Scope:** M.

- [x] **Task 9: Web: the importer and the AI flow handle PDFs**
  - **Description:**
    - `ScoreFileImporter.ReadWithAiAsync` accepts `RecognizedMediaTypes`, with the message "…JPEG, PNG and PDF files only".
    - `AiScoreImportFlow.Handles` uses `IsRecognizedFile`.
    - For a PDF, `ImportFailedStatus` says it can be retried and does not mention the alternate recognizer. `RetryFailedStatus` names the PDF.
    - `AiScoreImportStatus`'s "Check the score against the image" becomes wording that is right for both, for example "…against your image or PDF".
  - **Acceptance criteria:**
    - [x] `Handles("score.pdf")` is true when AI review is offered and requested, and false otherwise.
    - [x] A failed PDF AI import returns a status without "alternate recognizer". A failed image import still offers it.
    - [x] `ReadWithAiAsync("score.pdf")` posts `application/pdf` with the Import id header.
  - **Verification:**
    - [x] `dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter "FullyQualifiedName~AiScoreImportFlowTests|FullyQualifiedName~ScoreFileImporterTests|FullyQualifiedName~AiScoreImportStatusTests"`.
  - **Dependencies:** Tasks 4 and 8 (route contract).
  - **Files:** `PianoMapper.Web/Importing/ScoreFileImporter.cs`, `PianoMapper.Web/Importing/AiScoreImportFlow.cs`, `PianoMapper.Web/Importing/AiScoreImportStatus.cs`, `PianoMapper.Tests/UnitTests/AiScoreImportFlowTests.cs`, `PianoMapper.Tests/UnitTests/ScoreFileImporterTests.cs` (plus `AiScoreImportStatusTests.cs` if wording is asserted).
  - **Scope:** M.

- [x] **Task 10: Web: picker copy and byte handling for AI PDF imports**
  - **Description:**
    - In `ScoreFilePicker.SelectFileAsync`, keep the bytes for any recognized file, so a PDF can go to AI review and be retried. Set `failedImage`, which drives the alternate-recognizer offer, only when `IsImageFile`.
    - The AI checkbox label becomes "Improve image and PDF imports with AI (experimental)".
    - The note says that a PDF sends every page as an image, so longer PDFs take longer and cost more. It keeps "external provider", "may incur a cost" and "cannot guarantee musical accuracy".
    - The progress status says "Converting the PDF, …" for PDFs.
  - **Acceptance criteria:**
    - [x] The component test sees the new label, the PDF cost sentence, and `.pdf` in `accept`. The existing assertions still pass.
    - [x] In the browser, a failed AI PDF import offers "Retry AI import" and no alternate recognizer. A failed AI image import still offers both.
  - **Verification:**
    - [x] `dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter "FullyQualifiedName~AiScoreComponentsTests"`.
    - [x] Manual check (Checkpoint 2).
  - **Dependencies:** Task 9.
  - **Files:** `PianoMapper.Web/Components/ScoreFilePicker.razor`, `PianoMapper.Tests/UnitTests/AiScoreComponentsTests.cs`.
  - **Scope:** S.

- [ ] **Task 11: Launcher: provision PDFBox and Java repo-locally**
  - **Description:** In `scripts/run-web.sh`, after the AI settings file is loaded and Audiveris is resolved:
    - **When `AiScoreReview__Enabled` is `true` and `Omr__PdfRendererClassPath` is unset:**
      - Download the pinned `pdfbox-app-<v>.jar` and `jbig2-imageio-<v>.jar` into `.tools/pdfbox-<v>/`, with pinned SHA-512/SHA-256 and the same temporary-directory, checksum and atomic-move pattern as `install_audiveris`. Reuse them on later runs.
      - Export `Omr__PdfRendererClassPath`.
    - **When `Omr__JavaExecutable` is unset:**
      - Prefer the runtime next to the resolved Audiveris launcher (`$(dirname "$(readlink -f <launcher>)")/../lib/runtime/bin/java`).
      - Otherwise use `java` on `PATH`.
      - Otherwise print that AI review of PDFs is unavailable, and export nothing.
    - `make run-release` gets the same exports, because `run-web.sh` `exec`s `publish-aot.sh`.
  - **Acceptance criteria:**
    - [ ] On a machine without system Java or Audiveris, `AiScoreReview__Enabled=true make` provisions both jars once, exports both settings and starts. A second run downloads nothing.
    - [x] With AI review disabled, `make` downloads nothing new and prints nothing new.
    - [x] Values set in the shell win over the launcher's.
  - **Verification:**
    - [x] `bash -n scripts/run-web.sh`, and `shellcheck scripts/run-web.sh` if installed.
    - [ ] `rm -rf .tools/pdfbox-*`, then `AiScoreReview__Enabled=true make`, then check the log and `ls .tools/pdfbox-*`.
  - **Dependencies:** Task 6 (setting names). Task 2 (version and checksums).
  - **Files:** `scripts/run-web.sh`.
  - **Scope:** S.

### Checkpoint 2: AI review of PDFs works end to end

- [x] The full `dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj` (with Docker) matches the baseline plus the new tests. `dotnet build PianoMapper.slnx` is clean.
- [ ] With the user's key, a credit limit and their approval for about one review's cost, run `make` and do one AI import of `multipage.pdf`:
  - The server log shows the page count, the tokens and the cost.
  - The Original and AI-improved version open, and "Open original of last AI import" works.
  - Retrying with the same Import id (curl to `api/score-images/convert-with-ai` with a fixed `X-PianoMapper-Import-Id`) returns the same ids.
- [ ] With `Omr__JavaExecutable` pointing to a missing file, a PDF AI import saves the Original with the "unavailable" status. The image AI import is unaffected.
- [ ] Review with the user before Phase 3.

### Phase 3: Docs, glossary and evaluation

- [ ] **Task 12: AI contract and model docs**
  - **Description:**
    - In `docs/ai-score-import-contract.md`:
      - The intro says the server sends the complete normalized MusicXML and the original image, or for a PDF every page rendered as a grayscale PNG, in page order, in one request.
      - Addressing notes that `measureIndex` counts through the whole part across pages.
      - Limits: `AiScoreReview__MaximumImageBytes` applies per image (page), with no page cap. The fixed v2 limits (128 operations, 32 unsupported changes, 1 MiB XML) can make long PDFs unreviewable (Open question 4).
      - State that the response contract stays version 2, and why.
    - In `docs/ai-score-import-models.md`, add a short note: cost, tokens and latency scale with the page count, and providers have their own per-request image and payload limits (check the chosen model's OpenRouter page). Multi-page accuracy has not been measured until Task 15.
    - Do not resolve the release threshold of `docs/plans/ai-score-import.md` Task 7. It stays open.
  - **Acceptance criteria:**
    - [ ] The docs match the Task 7 and Task 8 behaviour.
    - [ ] Nothing in either doc implies a page cap or a single image for PDFs.
  - **Verification:**
    - [ ] Use the `verify-readme-docs` skill against `OpenRouterScoreReviewClient` and `AiScoreImageImportService`.
  - **Dependencies:** Tasks 7 and 8.
  - **Files:** `docs/ai-score-import-contract.md`, `docs/ai-score-import-models.md`.
  - **Scope:** S.

- [ ] **Task 13: Glossary (`CONTEXT.md`)**
  - **Description:** Update these entries:
    - **AI review:** "the opt-in check of one image or PDF import …; it compares the recognized score with the image, or with every Page image of a PDF in one request …".
    - **Original and AI-improved version:** "two saved versions of one AI import (image or PDF)". The exclusion becomes "the uploaded image or PDF and its Page images, which are not saved".
    - **Import id:** "one AI import request …; repeating it with the same file (name, type and bytes) … with another file is a conflict".
    - **Source .mxl:** "Only AI imports (image or PDF) keep one". The exclusion becomes "the uploaded file".

    Add **Page image**: "One page of an uploaded score PDF, rendered by the server as a grayscale PNG only to send to AI review; never saved, and never used for recognition (Audiveris reads the PDF itself)". It excludes the uploaded PDF, Audiveris's own page rendering, and images uploaded as such.
  - **Acceptance criteria:**
    - [ ] The four entries and the new term are consistent with the code and the copy.
    - [ ] Code, docs and copy use the new term consistently, or deliberately don't need it.
  - **Verification:**
    - [ ] `grep -n -i "image" CONTEXT.md`, then review each hit.
  - **Dependencies:** Task 8.
  - **Files:** `CONTEXT.md`.
  - **Scope:** XS.

- [ ] **Task 14: README, `docs/make.md` and the fixtures README**
  - **Description:**
    - **README:**
      - TL;DR, the "Bring your own music" list, the quick-start file types and the "Scores, notation, and fingering" recognition paragraph: PDFs, every page as one score, and the invalid-page split.
      - AI review section: PDFs send every page, so cost and latency scale; `MaximumImageBytes` is per page; consider `Omr__TimeoutSeconds` and `AiScoreReview__TimeoutSeconds` for long PDFs.
      - Requirements table: PDFBox, downloaded only when AI review is enabled.
      - Alternate recognizer: images only.
      - AI routes table: `application/pdf`.
      - Limits: one movement per PDF, the JPX limitation, and the AI XML and operation limits for long PDFs.
    - **`docs/make.md`:** the new step, prerequisites and the env table (`Omr__JavaExecutable`, `Omr__PdfRendererClassPath`).
    - **Fixtures README:** the new fixtures and how their `-audiveris.mxl` baselines are produced.
  - **Acceptance criteria:**
    - [ ] Every changed statement can be traced to code or a test.
    - [ ] No doc still says image import is JPEG/PNG only where PDFs now apply.
  - **Verification:**
    - [ ] Run the `verify-readme-docs` skill.
    - [ ] `grep -n -i -E "jpe?g|png" README.md docs/make.md`, then review each hit.
  - **Dependencies:** Tasks 4, 10 and 11.
  - **Files:** `README.md`, `docs/make.md`, `PianoMapper.Tests/Fixtures/ai-score-import/README.md`.
  - **Scope:** S/M.

- [ ] **Task 15 (optional, costs money): Live evaluation of PDF fixtures**
  - **Description:**
    - Produce `multipage-audiveris.mxl` and `multipage-scanned-audiveris.mxl` through the hosted standard route, as the README describes for the existing baselines.
    - Produce committed page PNGs (`multipage-page-1.png` …) with the real renderer at the chosen DPI.
    - Add a separate `[LiveAiFact]` method, for example `EvaluatePdfPagesAsync`, so the existing six-case run keeps its cost. It reviews those pages against the baselines and compares the result with `multipage.musicxml`, using the existing comparer.
    - Run it once, with the user's approval and a credit limit, and record the results table in `docs/ai-score-import-models.md`.
  - **Acceptance criteria:**
    - [ ] The method is skipped without `PIANOMAPPER_LIVE_AI_EVALUATION=1`.
    - [ ] The recorded row has the corrected, introduced and untouched counts, the tokens, the cost and the latency.
  - **Verification:**
    - [ ] `PIANOMAPPER_LIVE_AI_EVALUATION=1 PIANOMAPPER_AI_EVALUATION_OUTPUT=/abs/path dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter "FullyQualifiedName~LiveAiScoreReviewEvaluationTests.EvaluatePdfPages" --logger 'console;verbosity=detailed'`.
  - **Dependencies:** Checkpoint 2.
  - **Files:** `PianoMapper.Tests/IntegrationTests/LiveAiScoreReviewEvaluationTests.cs`, the new fixtures, `docs/ai-score-import-models.md`.
  - **Scope:** M.

### Checkpoint: Complete

- [ ] The full `dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj` (with Docker) matches the baseline plus the new tests.
- [ ] `dotnet build PianoMapper.slnx` passes, and `make publish-release` succeeds, which shows the WASM AOT client is unaffected.
- [ ] The manual checks of Checkpoints 1 and 2 pass on the final build.
- [ ] Every acceptance criterion under "Request" is ticked, and the docs and glossary are updated.
- [ ] Ready for review. Nothing is committed without the user's request.

### Parallelization

- Task 5 can run any time.
- Task 6 and Task 7 can run in parallel after Task 2.
- Tasks 12, 13 and 14 can run in parallel after Checkpoint 2.
- Task 8 depends on Tasks 3, 6 and 7, and Tasks 9 and 10 follow Task 8 in order.

## Spike findings

Baseline on 2026-11-28: `dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --logger 'console;verbosity=normal'` passed 3,259 tests, skipped the opt-in live AI evaluation, and failed none (3,260 total). Docker was running.

Fixture generation with Verovio 6.4.1, CairoSVG 2.9.1, Pillow 13.0.0 and pypdf 6.4.2 produced byte-identical new PDFs and MusicXML over two runs; the six PDFs total about 872 KiB. The existing PNGs differ from the checked-in versions in this environment and were restored after generation. PDF page counts are 1 (clean), 3 (multipage and scanned), 3 (blank page), 2 (two pieces), and 1 encrypted page (password `piano`).

PDFBox 3.0.8 and jbig2-imageio 3.0.5 downloaded from Apache's archive and Maven Central respectively matched Apache's published SHA-512 checksums. The bundled Java rendered `multipage.pdf` at 200 DPI in 0.93 s as `page-1.png`, `page-2.png`, `page-3.png` (about 72, 64, 64 KiB); 150 DPI produced 50,775, 44,709 and 44,789 bytes. The scanned pages at 200 DPI rendered in 2 s as 309,449, 286,141 and 277,398 bytes. Encrypted input returned exit code 0 but no pages, so the renderer must validate its output, not rely on exit code alone. The unnormalized multi-page `.mxl` contains 74,585 XML bytes.

Audiveris 5.10.2, invoked as in Task 2, produced `multipage.mxl` (18 measures, 29 s), `multipage-scanned.mxl` (18 measures, 72 s), `clean.mxl` (4 measures, 5 s), and, with the indentation switch, `two-pieces.mxl` (12 measures, 22 s). Without the switch the two-piece fixture produced `two-pieces.mvt1.mxl` and `two-pieces.mvt2.mxl` (6 measures each, 21 s). Each exited 0. The score XML numbers measures consecutively across pages. All runs warned that OCR languages were not installed and that beam height was guessed. `blank-page.pdf` exited 1 in 7 s without exporting an `.mxl`: Audiveris reported `Error in reaching step PAGE` and showed two score objects. `encrypted.pdf` exited 0 in 1 s without an `.mxl`, reporting `InvalidPasswordException`. Thus G1 and G2 pass; G3 shows that a blank page can fail recognition before export, so a multiple-output message alone does not cover it. Non-PDF input to PDFBox also exited 0 without pages and logged an `IOException`. The 200 DPI choice is retained.

Phase 1 verification: the complete suite passed 3,266 tests and skipped the live AI evaluation (3,267 total); the solution built with 0 errors and existing NU1903 dependency warnings. Browser checks loaded the clean PDF (4 measures), vector and scanned PDFs (18 each), and clean PNG (4); playback completed over measures 6–7. Blank and encrypted PDFs reported errors without an alternate-recognizer offer. The standard route returned HTTP 200 and a normalized 18-measure `.mxl` with 73,375 XML bytes (about 24,458 bytes per page).

A subsequent five-page real-world PDF exposed an invalid Audiveris fingering `0` and a short final system omitted by Audiveris's default 30-staff-space minimum. Normalization removes the invalid zero, and PDF recognition uses a 20-space minimum; the real PDF then loaded all 68 measures, including its final two, and the three-page fixture still returned 18. The complete suite passed 3,267 tests and skipped one live AI test after these changes.

Phase 2 checks: the full suite passed 3,291 tests and skipped the paid live AI test and two opt-in renderer tests. Both renderer tests passed separately with the provisioned Java and PDFBox jars, including the database-backed import with a fake model. The review client's pre-change single-image request SHA-256 is unchanged. Browser checks with a simulated provider failure verified PDF retry without an alternate-recognizer offer and image retry with that offer. The launcher downloaded and verified both jars, reused them on a second start, and preserved explicitly set renderer paths; `bash -n` passed (shellcheck was not installed). The paid live review and final documentation have not been run.

## Out of scope

- oemer for PDFs (decision 3).
- Any page cap (decision 2).
- Joining Audiveris movements that an invalid page splits apart (Open question 3).
- Applying `indentations=false` to images.
- Raising contract v2 limits.
- PDF support in the standalone PWA, which has no server.
- The release threshold of `docs/plans/ai-score-import.md` Task 7.

## Risks and mitigations

| Risk | Impact | Mitigation |
| --- | --- | --- |
| Audiveris's `indentations` switch or its export does not behave as its handbook and jar suggest | High | Gate G1 in Task 2 before any code |
| A blank or unreadable page between music pages splits the book (invalid sheet), so the PDF is rejected | Medium | A clear PDF-specific message. Open question 3 for joining movements later |
| PDFBox CLI does not run on the jlinked bundled runtime | Medium | Gate G2. PDFium fallback, re-confirmed with the user |
| JPEG 2000 (JPX) images in scanned PDFs render blank for the model (no `jai-imageio-jpeg2000`, because of its licence), although Audiveris reads them | Low/Medium | Documented. The model should report incomplete coverage, so the review fails and the Original is saved |
| No page cap means large requests: providers' per-request image and payload limits, cost and latency all grow with pages | Medium | Errors and timeouts already save the Original. The page count and cost are logged. The docs say so. In practice the Audiveris timeout bounds the page count, because recognition runs first |
| Long PDFs exceed the 1 MiB normalized XML limit, or need more than 128 operations, 32 unsupported changes or 8192 output tokens | Medium | Measured in Task 2. Documented. Open question 4 |
| `Omr__TimeoutSeconds` (180 s) is too short for multi-page recognition | Medium | Measured in Task 2. Documented. Open question 5 |
| A scanned PDF with dark borders confuses Audiveris, because the PNG edge clearing is not applied | Low | Documented. Revisit only if real scans show it |
| A PDF parser exploit or resource exhaustion | Medium | No PDF parsing in the server process. PDFBox runs in child processes with timeouts, process-tree kill, `-Xmx` (renderer) and scrubbed environments (Task 5). The 10 MiB upload limit and the `%PDF-` check apply |
| An Audiveris on `PATH`, or a non-Linux setup, leaves no Java for the renderer | Low | PDF AI review reports `Unavailable` and the Original is saved. The README documents `Omr__JavaExecutable` |
| A capability check reports AI review available although PDF rendering is not configured | Low | An honest `Unavailable` status per import. No capability contract change |
| Copy changes break existing component and status tests | Low | Update the assertions in the same task |

## Open questions for the user (recommended defaults in bold)

1. **Rasterizer:** **PDFBox CLI in a child process on Audiveris's bundled Java (recommended)**, or PDFium in-process through NuGet? The recommendation adds about a 10–15 MiB download, which Task 2 confirms, only when AI review is enabled.
2. **Upload limit for PDFs:** **keep 10 MiB**, shared with images and Kestrel. Alternatively, raise it for PDFs only, for example to 32 MiB for scanned books, which would need a separate PDF limit and a Kestrel change.
3. **A PDF that Audiveris splits at an unreadable or blank page:** **reject it with a clear message in this plan**. Alternatively, add a follow-up task that joins the movements into one score and warns about the missing page.
4. **Long PDFs and the fixed AI limits** (1 MiB XML; v2's 128 operations and 32 unsupported changes): **keep them now and document them**. Revisit with the Task 2 numbers, because raising them is a separate contract change.
5. **Timeouts:** **keep the defaults** (`Omr__TimeoutSeconds` 180 s, `AiScoreReview__TimeoutSeconds` 120 s) **and document them for long PDFs**. Alternatively, raise the defaults based on the Task 2 timings.
6. **Child-process secret scrubbing (Task 5):** **include it**. It is not strictly needed for PDFs, but PDFs widen what untrusted parsers see.
7. **Live PDF evaluation (Task 15):** **run it once after Checkpoint 2, with approval for its cost**. Alternatively, skip it for now.
