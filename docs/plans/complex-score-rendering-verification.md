# Complex score rendering verification

**Date** — 2026-12-19

**Goal** — Verify that complicated scores loaded through PianoMapper's PDF and MusicXML import flows are rendered accurately and readably on the browser grand staff. Fix reproducible rendering defects and establish regression coverage using the same real scores.

## Context

The preceding import work exercised Audiveris, normalization, OpenRouter review, correction validation, MusicXML parsing, saving and export. All four PDF recognitions could be loaded after the changes. Automated tests exercised meter-change glyphs, imported voice metadata, ornaments and short note values. The actual four scores have yet to receive a visual browser inspection.

The relevant implementation paths are:

- `PianoMapper.Web/Components/ScoreFilePicker.razor`, `Importing/AiScoreImportFlow.cs`, `Importing/ScoreFileImporter.cs` and `Components/SavedScoreLibrary.razor` handle the imported and saved score selection.
- `PianoMapper.Core/Music/MusicXmlScoreReader*.cs` creates the `Score`, including notes, rests, ornaments, voices, written meter changes, partial measures and directions.
- `PianoMapper.Web/Rendering/GrandStaffSceneBuilder.cs`, `ScoreHeadPlacement.cs`, `GrandStaffVerticalFit.cs` and `PianoMapper.Core/Rendering/GrandStaffLayout.cs` calculate notation geometry. `ScoreTimingIndex.cs` and `ScoreNotationMeasureLayout.cs` define the time axis.
- `PianoMapper.Web/Components/PianoCanvas.razor` sends scenes to `PianoMapper.Web/wwwroot/js/canvas.js`, which draws the browser canvas. The current score view supports paired Current and Look ahead rows, 1–12 measures per page, light mode, note names, fingering, beat lines and note lengths.

The scene builder already has ornament glyphs, voice-aware beam groups and in-measure meter glyphs. `ScoreDirection` is preserved by the reader and writer, but the inspected scene code has no consumer for those directions. The clef reader reports clef changes and the practice renderer uses the standard grand staff with pitch-based staff placement. These are concrete areas to investigate alongside collisions, missing glyphs, and incorrect notation geometry.

## Acceptance criteria

- [x] Visually inspect every written measure of each of the four normalized recognitions and both available AI-improved Bach versions through the actual browser Load score flow. Inspect the PDF at matching positions and retain screenshots with score name, version and measure range.
- [x] Verify the rendered notes, rests, accidentals, beams, meter, repeat signs, ties, slurs and retained ornaments against the imported model. Check the original source for recognition or review errors as well.
- [x] Check very short notes, polyphonic voices, tempo/direction markings, partial bars, staff changes and dense notation at multiple canvas sizes and paging settings. Repair in-scope rendering defects with regression tests.
- [x] Verify rendering through saved-score reload, page navigation and playback cursor movement. The time axis must agree with the effective written bar lengths. Keep existing practice behavior explicit in the results, including the opening-tempo metronome limitation.
- [x] Provide a review report with screenshot links, confirmed fixes, source-recognition errors and outstanding notation support gaps. The solution, .NET tests and JavaScript tests must pass.

## Reference corpus

All source and initial recognition fixtures live in `PianoMapper.Tests/Fixtures/complex-score-import/`. Its [README](../../PianoMapper.Tests/Fixtures/complex-score-import/README.md) records licensing, source URLs and prior review outcomes. Local evaluation artifacts are under `test-results/complex-score-import/{before,after,final}/`.

| Score | Source-guided visual checkpoints |
| --- | --- |
| Bach, Minuet in A minor | Opening 3/4 and quarter-note pickup, first repeated section's two-beat ending and second pickup, five trills on F♯5, B2, G♯5, C♯3 and B4, final partial bar and repeats. The earlier AI version placed all five trill symbols on the correct notes. The later version corrected meter and partial bars but placed the final trill on the preceding D5 instead of B4. Use the exact source addresses from `ComplexPdfScoreImportTests.Apply_BachSourceVerifiedMeterPickupAndFiveTrills_RepairsRecognizedScore` to establish a fully verified ornament-and-meter rendering control. |
| Chopin, Prelude Op. 28 No. 9 | Overlapping voices with opposite stems, opening and subsequent true tuplets, double-dotted rhythms, trills and their small-note figures, two bass clefs, dense accidentals, long slurs, pedal marks and hairpins. Check especially the beam groups that previously failed reader validation. The PDF has no applied AI improvement, so use normalized recognition plus a small source-verified MusicXML fragment for symbols missed by OMR. |
| Beethoven, Pathétique, first page | Opening Grave, the meter and tempo-word transition at printed bar 11, 6-, 7- and 9-note groups, 128th values and beam levels, repeated dense chords, clef changes, accidentals and fermata. Verify the 2/2 sign and the first visible measure of a page beginning after the transition. |
| Mozart, K.331 theme and first variation | 6/8, repeat boundaries, overlapping voices, grace-note clusters, ornaments, short rests and slurs. The recognition contains 31 measures and the reference MusicXML contains 36; align the rendered bars to the printed systems where possible and record any missing measures or marks. The reference currently rejects grace notes on direct import, so use it as visual ground truth and retain the actual recognized archive for renderer checks. |

## Scope and assumptions

The required verification is of the existing PianoMapper practice renderer, through its normal loading and saved-score interfaces. Rendering corrections should preserve current note-name and fingering lanes, keyboard mappings, practice feedback and displayed pitch. In particular, keep the time axis independent of adjusted notehead spacing. The currently supported MusicXML fields should produce visible notation where appropriate, including retained tempo, dynamics and pedal directions. Exact engraving of changing or nonstandard clefs, grace-note sequences, unsupported ornament spans and variable-speed playback requires additional model and practice decisions; document the precise gaps found by the audit and bound any subsequent feature work accordingly.

Use the captured recognition and review artifacts for repeatable rendering checks. If local artifacts are unavailable, regenerate the normalized recognition from the tracked `*-audiveris.mxl` fixtures, and reproduce the Bach correction with the deterministic source-verified review. Run live AI again only if later fixes to recognition or patching require it. Keep generated screenshots, temporary reference fragments and test-run artifacts under the ignored `test-results/complex-score-rendering/` directory.

## Phase 1 — Establish the visual baseline

### Task 1 — Prepare the four-score browser verification run

- [x] Use the current working tree, build the app and start the normal hosted Development app (see `docs/make.md`). Use an isolated test database or browser test session so imported variants can be distinguished from the user's saved library. Load the normalized MXL archives for all four scores through `Load score`; load the two captured AI-improved Bach archives and the source-verified corrected Bach fixture. Record the artifact provenance, recognition and imported measure counts and import warnings for each.
- [x] Prepare repeatable browser capture using Firefox (available locally) with a fresh browser profile and a browser automation driver if needed, or reproduce the same actions manually in the installed Firefox. Capture console errors, actual canvas width/height, current measure range, theme and aid settings. Wait until Blazor and the music font have finished loading before taking screenshots. Include ordinary score navigation and both Current and Look ahead rows. Use `AiScoreReview__Enabled=false` for deterministic MusicXML rendering runs; if the launcher sources an overriding local AI setting, still keep the AI checkbox unchecked for these inputs.
- [x] Run one standard PDF import through the UI and compare its normalized result to the captured recognition, with a recorded source file and import status. The previous real-service evaluations provide AI archives to replay in the UI. Verify the saved-version selection and original/improved switching using a deterministic AI endpoint response if feasible; keep a single live request as an optional final confirmation when import behavior itself changes.

**Verification** — Each variant appears on the staff via the standard user flow, and the reported measures match the loaded artifact. A reproducible set of browser screenshots exists for every page at the default five measures per page. Any import problem is recorded at its first failing stage.

**Dependencies** — None. **Likely files** — test-only capture code if needed, `test-results/complex-score-rendering/`. **Scope** — Small.

### Task 2 — Inspect all pages and identify concrete defects

- [x] Compare the PDF, normalized MusicXML / captured review, imported `Score`, generated `GrandStaffScene` and browser pixels. For each mismatch note the written measure and event, source mark, imported field, intended display, observed display and screenshot. Trace the first stage where a pitch, mark, onset, staff position or layout diverges. Use the paired MusicXML and LilyPond references where available.
- [x] At the four scores' high-risk windows, capture light/dark mode at approximately 240 px and 304 px canvas heights (around 1000 px and 1900 px browser viewport widths, verify actual canvas size). Inspect 1, 5 and 12 measures per page, aids both on and off, dense pages, page-leading and page-ending notes, and the final partial row. Check note names under their staff, fingering above its staff, no clipping, readable glyphs and adequate head/ledger/stem clearance. Include source-verified controls for a 128th rest and a partial meter-change window if OMR omitted them.
- [x] Produce the initial issue list with a specific reproduction, expected behavior and proposed fix order. Prioritize lost or wrong notation, cross-voice beams, incorrect time-axis geometry and clipped/overlapping marks before aesthetic spacing adjustments.

**Verification** — Every corpus page is inspected and each defect has reproducible evidence. A reviewer can open the captured canvas image and matching source section. Any mark missing from the imported score is traced to the upstream recognition or model support gap.

**Dependencies** — Task 1. **Likely files** — `test-results/complex-score-rendering/` and focused regression test inputs. **Scope** — Medium.

### Checkpoint 1

- [x] Corpus baseline and high-risk browser screenshots exist.
- [x] Existing score-view tests pass, or any baseline failures have a concrete reproduction in the issue list.
- [x] Defects are tied to the source events and rendered elements before fixes start.

## Phase 2 — Repair notation and geometry exposed by the audit

Use the smallest failing test for each confirmed defect, implement the corresponding fix and repeat the same screenshot. A task may be completed by evidence that its behavior is already correct. Use scene tests for event-to-geometry invariants and JavaScript tests for canvas glyph placement and pixel-space collision behavior.

### Task 3 — Independent voices, short values and dense notation

- [x] Verify beam groups attach to the intended voice, chord members share a stem, and stems/flags/beam hooks agree with the note type through 128ths. Check simultaneous voices with opposite stems, cross-staff or pitch-routed passages, and tuplets with different ratios. Ensure a chord's beams or flags do not attach to another voice's event at the same onset. Identify any missing numeral or bracket for supported tuplets.
- [x] Check 128th note/rest glyph availability, head and rest positions, dot placement and the last note in each dense measure. Ensure scene bounds fit the canvas and marks stay readable at the dense 12-measure setting. Verify the actual rendered noteheads, beams and rests match the imported notes, including on the two different notes of the same pitch in different voices.
- [x] Add targeted regression coverage for failures and fix the relevant beam, chord/rest or placement routine. Sweep every recognized measure for non-finite/out-of-bounds geometry and flags left on fully beamed stems at all 12 supported measures-per-page settings.

**Verification** — Focused `GrandStaffSceneBuilderNotationTests`, `GrandStaffSceneBuilderTests`, `GrandStaffVerticalFitTests`, `GrandStaffLayoutTests` and relevant `canvas.test.mjs` tests pass. Browser screenshots of Chopin's overlapping voices, Beethoven's fastest runs and the Mozart variation show the repaired groups at both canvas heights.

**Dependencies** — Task 2. **Likely files** — `GrandStaffSceneBuilder.cs`, `GrandStaffLayout.cs`, canvas drawing routines and their focused tests. **Scope** — Medium; split further by confirmed defects if needed.

### Task 4 — Meter, pickups and the time axis

- [x] Verify Bach's corrected 3/4 and partial bars and Beethoven's common-to-cut time transition. Draw changed signatures at the correct barline, with space for key changes, repeats or arriving ties. A page starting after a change must show its current written meter. Check a short measure containing a signature change, and a return to the opening meter.
- [x] Compare each measure's length, note durations, beat guides and length bars against its time axis, accounting for the internal opening-beat unit. Confirm guides follow the written beat value where the renderer represents it. Check head positions remain independent of cursor/length-bar positions. Inspect the first and last barline, jumps to repeated measures, and a partial final page.
- [x] Fix confirmed spacing or timing-axis defects without changing the measure's musical duration. Add tests for changed beat unit (4/4 → 3/8 → 4/4), same-duration signature change (4/4 → 2/2) and a short pickup. The existing constant-tempo practice clock can remain the stated playback limitation; test that the cursor advances consistently across a meter boundary using that clock.

**Verification** — `GrandStaffSceneBuilderMeasureTests`, `GrandStaffSceneBuilderBeatLineTests`, `GrandStaffSceneBuilderTimeAxisTests`, `GrandStaffSceneBuilderBarlineTests`, `GrandStaffLengthBarsTests` and cursor tests pass. Visually confirm the meter in the current window and in the look-ahead window and the cursor crossing the correct barline.

**Dependencies** — Task 2. **Likely files** — `GrandStaffSceneBuilder.cs`, `GrandStaffLayout.cs`, `ScoreNotationMeasureLayout.cs`, `ScoreTimingIndex.cs` and their focused tests. **Scope** — Medium.

### Task 5 — Ornaments and expressive marks

- [x] Verify every supported ornament in the real recognitions and the source-verified Bach control. Confirm its glyph, associated notehead, orientation, placement and visibility over beams, slurs, fingerings and ledger lines. Include multiple marks on one note and an isolated control for inverted turn/mordent and shake if they are absent from the source corpus. Visually demonstrate the known mistaken AI note association separately using the actual captured final Bach result.
- [x] Exercise the imported `ScoreDirection` records. Start with visible tempo words and metronome marks at their recorded measure/onset, then dynamics/hairpins and pedal marks. The audit should establish which are missing from the scene. Implement small rendering slices for those retained direction kinds, using existing staff/time-axis and glyph contract conventions, reserving vertical/horizontal space appropriately. Keep hairpin and pedal spans paired across page boundaries. Use a source-verified fragment when a printed mark was omitted by Audiveris, so renderer capability can still be tested with actual data.
- [x] Inspect clef-related passages and non-rendered ornament continuations/grace-note groups. Confirm the current import warnings and pitch/hand behavior against the source. Record precise model/notation gaps and their required follow-up work when a complete solution needs new score semantics (such as grace-note timing or written-clef state). Repair supported-note layout errors found independently of those gaps.

**Verification** — Scene tests check the correct owning note/staff, direction onset and paired mark endpoints. JavaScript tests check correct glyph rendering and ink clearance. Browser screenshots show the five verified Bach trills, expressive marks in Chopin, the Grave/Allegro text or equivalent verified input in Beethoven, and readable annotation lanes in both themes. Record any upstream missing mark separately with its source location.

**Dependencies** — Tasks 2–4 where their geometry is needed. **Likely files** — `GrandStaffSceneBuilder.cs`, `GrandStaffGlyphKind.cs`, scene contract and `canvas.js`, focused tests. **Scope** — Split by ornament, point direction and span direction as independent small-to-medium slices.

### Checkpoint 2

- [x] Every confirmed, in-scope rendering defect has a focused regression test, passing implementation and before/after screenshot at its original reproduction.
- [x] The focused .NET rendering and JavaScript suites pass. Existing ordinary scores still render correctly.
- [x] Source/recognition errors and explicitly unsupported musical constructs have concrete examples and accurate limitations in the report.

## Phase 3 — Verify the complete score-view flow

### Task 6 — Browser playback, navigation and storage regression

- [x] Reload the normalized and corrected scores through the saved-score library. Compare the selected version's notes, ornaments, voice fields, meter, partial lengths and directions before saving and after reopening/exporting. Confirm original and AI-improved versions display their respective notation and identifying titles, including the AI manual-fix list if present.
- [x] Play targeted windows with a click at the opening practice tempo. Inspect cursor motion, beat lines, page handoffs, the inactive look-ahead row, repeat jumps, short and final pages, selection range and note lengths. Check that editing or toggling aids causes the appropriate canvas redraw, with no console exceptions or stale scenes. Confirm the opening metronome meter/tempo limitation is surfaced where it applies, and the recorded directions and meter changes remain intact.
- [x] Rerun the whole browser page matrix from Task 2 for the corrected areas. Use a known simple imported score as an additional smoke test. Record browser version, precise canvas dimensions, test-case outcomes and screenshot paths. Verify that notation is readable at default paging, and that dense paging stays within the canvas.

**Verification** — The written score, saved score and loaded version agree on the relevant fields. Cursor/barline and page transition behavior pass the documented `docs/browser-test-matrix.md` checks. Final screenshots of all four scores and the improved Bach variants demonstrate the result.

**Dependencies** — Tasks 3–5. **Likely files** — browser verification harness, `ScoreDocumentSerializerTests.cs`, saved-score integration tests, `docs/browser-test-matrix.md` if updating verified coverage. **Scope** — Medium.

### Task 7 — Final automated verification and report

- [x] Run the following in the current repository (prefix shell commands with `rtk`):

```bash
rtk dotnet build PianoMapper.slnx
rtk dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter 'Category!=Integration&Category!=LiveApi'
rtk node --test PianoMapper.Tests/JavaScript/*.test.mjs
rtk dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj --filter 'Category=Integration'
rtk git diff --check
```

- [x] Configure the repo-local PDF renderer and set `PIANOMAPPER_PDF_RENDERER_TESTS=1` for the gated real-renderer tests if PDF or endpoint code was touched. Record exact pass/fail/skip counts. Use the live AI evaluation separately if a change requires a fresh provider response.
- [x] Save the final report with a per-score table of import status, rendered feature checks, corrected defects, unresolved source/recognition issues and the screenshot/artifact index. Update the browser test matrix only with observed passes, failures and explicit pending items.

**Dependencies** — Tasks 1–6. **Likely files** — focused tests and `test-results/complex-score-rendering/report.md`. **Scope** — Small.

### Checkpoint 3 — Complete

- [x] All four source scores and available AI versions were actually loaded and visually checked.
- [x] All fixes are verified against the real browser reproduction and relevant automated coverage.
- [x] Build and relevant test suites pass, and the final report states remaining model and renderer limitations with evidence.

## Risks and mitigations

| Risk | Mitigation |
| --- | --- |
| Audiveris and AI misrecognition can masquerade as rendering errors. | Verify the source event, imported MusicXML, model and scene before changing drawing behavior. Use the verified Bach correction as a control. |
| Dense engraving may overlap when the viewport changes. | Check all paging settings in scene geometry and the two CSS-clamped canvas heights, with annotation aids both visible and hidden. |
| Font fallback can hide a correct scene glyph. | Wait for font readiness and inspect actual rendered ink in Firefox. Record the glyph and font if it is missing. |
| Unmodeled clefs, grace notes and expressive notation may need a larger change. | Document the exact missing data or semantic support and scope a focused follow-up where the current model cannot represent it. Implement rendering for fields already retained. |
| Repeated live reviews produce variable corrections and cost money. | Play back captured MXL archives and a deterministic correct reference review in the browser. Report live calls and charges if fresh reviews are necessary. |
| The browser may show an old WASM bundle or service-worker scene. | Use a fresh profile and confirm the served build before capturing evidence. |

## Open questions

- Should exact reproduction of original changing clefs or playable grace notes become a dedicated feature after the audit? These extend score-model and practice semantics beyond the current rendering fixes.
- If a very dense page is inherently difficult to read at 12 measures per page, the audit should quantify the constraint and propose a layout behavior for review after checking the 1–5 measure views.

