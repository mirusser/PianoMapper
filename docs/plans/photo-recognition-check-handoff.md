# Handoff: check how well photos are recognized

Written 2026-12-20 for the next agent. The user's request, word for word: "create a handoff for another agent to check the photos".

## What to do

The import of PDFs made by notation software was measured and improved on 2026-12-20 (see `docs/plans/pdf-recognition-accuracy.md` and `PianoMapper.Tests/Fixtures/complex-score-import/README.md`). Photos and scans were not measured. Find out how well the app reads them now, which of the new repairs help or hurt them, and what would make them better.

The user asked for a check. Report what you find and propose fixes; ask the user before you change the app. Read `AGENTS.md`, `.agents/lessons.md` and the `writing-tests` skill first.

## What already went wrong: real notes are deleted

On 2026-12-20 I checked the image fixtures and the local photos (details below). In `score/2026-09-30-204326_hyprshot.png`, today's repair removes real notes from bars that Audiveris read without a single error:

- Bar 7: E3 deleted (0 errors before the repair, 3 after).
- Bar 9: both C3 deleted (0 before, 10 after).
- Bar 13: G3 deleted.

The repair still lowers the screenshot's total from 57 to 34 errors, because it mends other bars, but it must not break correct ones. All three bars are listed under "Simplified on import", so nothing is hidden, but the notes are gone.

**Cause:** `PageInk.IsPieceOfBeam` (`PianoMapper.Server/Omr/PageInk.cs`) treats a filled notehead whose box is more than 96% black (`BeamFill`) as a piece of beam. `AudiverisPageRepair.Repair` passes it to `BarRebuild` as `IsInvented`, which drops the head. That threshold was tuned on 5,618 heads of the four PDF test scores. In this screenshot, 14 of the 152 filled heads are above it, all with grades of 0.67 to 0.80. Doubling the image does not help (13 of 157). In the four rendered fixtures and in the passacaglia photo, no head is above it. So it depends on how the heads are drawn, not only on the size of the image, and it can hit any image or scanned PDF. PDFs made by notation software are not affected, because there the PDF's own symbols decide what is invented.

Show this with a test before anything else, then propose a safer rule (for example combining the fill with grade, shape or the beams Audiveris found).

## How images go through the app

1. `AudiverisImageScoreConverter.ConvertAsync`: a JPEG or PNG goes through `ScoreImagePreprocessor`, which blanks the outer 2 pixels and saves a PNG. Audiveris reads it once. Images get no second reading at another resolution and no implied-triplet retry; those are for PDFs only.
2. `AudiverisRhythmRepair.NormalizeAndRepair`, then `AudiverisPageRepair`: with no PDF symbols, it reads `BINARY.png` from the `.omr` project file (`PageInk`), finds notehead-sized ink nothing explains, puts lost chords back where a staff is silent, removes "pieces of beam", rebuilds bars from the `.omr`, and fits rhythms with `BarRhythmSearch`.
3. `ImportWarnings` lists doubtful bars under "Simplified on import".

A scanned PDF goes the PDF way (300 and 350 DPI) but has no symbols in it, so step 2 works as for an image. If Audiveris finds no single grand staff, the import is refused (the passacaglia below).

Run Audiveris yourself only on images whose outer 2 pixels you blanked first. Without that, the screenshot's frame made Audiveris see "8 parts along 1 system" instead of 16 bars.

## The images there are, and how they do now

Errors in the table below count, per bar, the notes that differ in onset, pitch or length from the reference. A changed note counts twice, once missing and once extra. That is close to `PdfRecognitionAccuracy`, not the same. Measured with the app on 2026-12-20, with the work of that day in place.

| Image | Reference | Printed notes | Errors raw → imported | Wrong bars not listed | What is wrong |
| --- | --- | ---: | --- | --- | --- |
| `Fixtures/ai-score-import/clean.png` (rendered) | `clean.musicxml` | 24 | 0 → 0 | none | |
| `clean-blurred.png` (rendered, blurred) | `clean.musicxml` | 24 | 7 → 7 | 3, 4 | Bar 1: quarter rest read as G4, so the rhythm shifts. Bars 3 and 4: an extra B3. |
| `dense.png` (rendered) | `dense.musicxml` | 96 | 20 → 20 | none (bar 1 listed) | Bar 1: both halves read as triplets, probably from the fingering digits; Audiveris read two `TUPLET_THREE` there. |
| `dense-blurred.png` | `dense.musicxml` | 96 | 6 → 6 | 7 | Bar 7: two eighths read as quarters. |
| `Fixtures/ai-score-import/multipage-scanned.pdf` (rendered, rotated, blurred, noisy) | `multipage.musicxml` | 216 | 10 → 10 | 2, 4, 10, 12, 13 | Middle C on its ledger line read as D4 five times. |
| `score/2026-09-30-204326_hyprshot.png` (screenshot, 11 px staff space) | transcription below | 155 | 57 → 34 | 1 | See above. Before the repair, bars 1-4, 10, 11, 13, 14 and 16 are wrong too. |
| `score/passcagalia.jpg` (the only real photo: phone photo of a printed page, curved, with handwriting) | none | | refused | | "3 parts add up to 4 staves". The page has 10 staves in 5 systems, 22 bars. |

Import times: 3 to 5 s for the images, 71 s for the three-page scanned PDF (its 350 DPI reading fails with exit code 1, so the 300 DPI one is kept).

The repair changed nothing in the four rendered images and in the scanned PDF.

On the passacaglia photo, Audiveris measures a 12 px staff space and finds 9 of the 10 staves. Enlarged 2x (24 px), it finds all 10, but still makes 3 parts out of them, and only 16 bars. Enlarged 1.5x, it splits the score into two movements. Enlarging alone does not save it.

`score/` is ignored by git and holds the user's own files. The passacaglia is a published arrangement with the user's handwriting on it. The source of the screenshot is not known. Don't copy either into the repo, its fixtures or any outside service without asking the user.

### Transcription of the screenshot

6/8, treble | bass, one line per bar. Lengths: 8 eighth, 4 quarter, 4. dotted quarter; `r` is a rest; tied notes are written out. I transcribed it by eye from the image and checked every pitch against the measured staff line positions. Nobody else has checked it.

```
r8 E48 G48 C58 G48 E48 | C34. C34 B28
r8 E48 A48 C58 A48 E48 | A24. A24 B28
r8 E48 G48 C58 G48 E48 | C34. C34 B28
r8 E48 A48 C58 A48 E48 | A24. A24 B28
G44 G48 G44 G48 | C38 G38 E38 C38 E38 B28
A48 A48 A48 A44 E48 | A28 C38 E38 A38 C38 B28
G48 G48 G48 G48 G48 G48 | C38 G38 E38 C38 E38 B28
A44 A48 A44 G48 | A28 E38 C38 A28 C38 G28
A48 A44 A48 A48 A48 | F28 A28 C38 F38 C38 A28
A44 G48 G44 F48 | G28 B28 D38 G38 D38 B28
G48 G44. G44 | C38 G38 E38 C38 E28 F28
r4 r8 r4 E48 | G28 D38 B28 G38 D38 B28
G44 G48 G44 G48 | C38 G38 E38 C38 E38 G28
A44 A48 B44 G48 | F28 C38 F38 G28 D38 G38
C58 C58 C58 C58 C58 A48 | A28 E38 A38 E38 A38 C38
C58 C58 D58 D54 C58 | F28 C38 F38 C38 F38 A28
```

## What is missing: real photos

Only one real photo exists, and it has no reference. The rendered fixtures are clean engravings, not photos. Real photos with known notes are needed. The cheapest way: ask the user to print and photograph pages whose notes are already known, under ordinary light, held by hand or lying on a table:

- `PianoMapper.Tests/Fixtures/complex-score-import/*.pdf` (Bach, Beethoven page 1, Chopin, Mozart), compared with `PrintedScore.Read` and `PdfRecognitionAccuracy`.
- `PianoMapper.Tests/Fixtures/ai-score-import/multipage.pdf`, compared with `multipage.musicxml`.

Ask the user for these early; it is the one thing you cannot do yourself. You can also make photo-like images from those PDFs (perspective, uneven light, curved page, JPEG), but say clearly that they are a stand-in.

## How to run the app for this

No database, AI off, a free port. The server starts without a database; the routes that save scores need one, and `/api/score-images/convert` doesn't.

```bash
R=/home/mirusser/MyRepos/PianoMapper
export ConnectionStrings__PianoMapper="Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=2"
export Omr__AudiverisExecutable=$R/.tools/audiveris-5.10.2/opt/audiveris/bin/Audiveris
export TESSDATA_PREFIX=$R/.tools/tessdata-4.1.0 AiScoreReview__Enabled=false ASPNETCORE_URLS=http://127.0.0.1:5937
cd $R/PianoMapper.Server && dotnet build && dotnet bin/Debug/net11.0/PianoMapper.Server.dll &
curl -s -D headers.txt -o out.mxl -H "X-PianoMapper-Source-Name: score.png" \
  -H 'Content-Type: application/octet-stream' --data-binary @image.png http://127.0.0.1:5937/api/score-images/convert
```

The doubtful bars are in the `X-PianoMapper-Import-Warnings` response header. Stop the server by the process id of the `dotnet` process itself. Stopping a wrapper shell leaves it running on the port.

To see the reading before and after the repair, call `AudiverisImageScoreConverter.ConvertAsync` and `AudiverisRhythmRepair.NormalizeAndRepair` from a small program or test, as `LiveAiComplexPdfEvaluationTests` does. The raw reading is `AudiverisReading.CompressedMusicXml`, and `AudiverisReading.Project` is the `.omr`.

Scripts from my check may still be in `/tmp/claude-1000/s/055854975877/scratchpad/verify/`: `cmp.py` (compares an imported `.mxl` with a reference, bar by bar), `hypr.py` (the screenshot table), `fill.py` (how black each notehead box is). That folder can be cleared at any time; everything that matters is written here.

## Limits

- The working tree holds about 108 uncommitted entries of earlier work, some of them staged. Keep all of it. Don't commit, push, stage, unstage, stash or reset; `git commit` is denied by the settings, so don't get it done another way.
- Earlier decisions of the user still apply: a PDF of up to five pages may take up to 3x as long as one reading, and longer ones get one reading only; saved scores are not read again.
- Don't save test imports into the user's data, and stop only the processes you started.
- Prefix shell commands with `rtk`.

## Report back

For each image: errors before and after the repair, bars wrong but not listed, bars listed but right, and the import time. Then: the cause of each kind of error, the test that shows the deleted notes, the fixes you propose with what each would change, and what you could not test.

## Follow-up verification (2026-12-20)

The seven inputs above were freshly recognized with Audiveris 5.10.2 and the repository's English OCR data. The user chose to proceed with the available images. The evaluation invoked `AudiverisImageScoreConverter` and `AudiverisRhythmRepair` directly, used `AudiverisReadingCheck` and `ImportWarnings` for warnings, and validated the imported MusicXML with `MusicXmlScoreReader`. Times cover conversion, repair and validation, with AI disabled and without saving scores to the database.

Each error is a missing or extra timed note, matched by staff, pitch, onset and duration within its bar. A changed note counts twice. Grace notes, rests, marks and fingering are outside this metric. A listed bar can therefore be correct for this metric while still deserving review. The complex references come from `PrintedScore.Read`. Gaps in bar numbers are treated as missing bars. Where segmentation has merged or lost bars without a numbering gap, the numbers and error totals are positional comparisons and can overstate note-level recognition errors.

| Input | Reference notes | Raw → imported errors | Unlisted wrong bars | Listed correct bars | Time |
| --- | ---: | ---: | --- | --- | ---: |
| `clean.png` | 24 | 0 → 0 | — | — | 3.14 s |
| `clean-blurred.png` | 24 | 7 → 7 | 3, 4 | — | 3.33 s |
| `dense.png` | 96 | 20 → 20 | — | — | 5.18 s |
| `dense-blurred.png` | 96 | 6 → 6 | 7 | — | 5.37 s |
| `multipage-scanned.pdf` | 216 | 10 → 10 | 2, 4, 10, 12, 13 | — | 72.10 s |
| Local screenshot | 155 | 57 → 34 | 1 | 3, 6, 12, 15, 16 | 4.32 s |
| Local passacaglia photo | Unknown | Import refused | — | — | 7.76 s |

The scanned PDF's 350 DPI reading failed with exit code 1. Its successful 300 DPI reading had 18 bars and no import warnings.

### Note deletion reproduced

`AudiverisPageRepairTests.Apply_ScanWithTightlyBoundedRealNotehead_PreservesTheCorrectChord` constructs a correct synthetic chord and gives its F5 a tight recognition box inside the printed oval. Running the test enabled failed at the assertion comparing the repaired score with the correct raw score:

```text
Expected: ["0 B4 1/4", "0 F5 1/4", "1 B4 1/4", "2 B4 1/4"]
Actual:   ["0 B4 1/4", "1 B4 1/4", "2 B4 1/4"]
```

The screenshot independently reproduced the loss. `PageInk.IsPieceOfBeam` classified 14 filled heads as beam pieces (grades 0.670–0.796). None of these heads intersected a recognized beam bounding box in the diagnostic overlap check. `AudiverisPageRepair` asks `BarRebuild` to remove these heads, even in complete bars. Rebuilding can also change the durations of surviving notes.

| Screenshot bar | Raw errors | Current repair errors | What happened |
| --- | ---: | ---: | --- |
| 7 | 0 | 3 | E3 removed and the preceding C3 lengthened |
| 9 | 0 | 10 | Two C3 heads removed; other onsets and durations shifted |
| 13 | 4 | 5 | G3 removed, adding to the existing treble errors |
| 16 | 1 | 0 | The page comparison restores the missing D5 |

Replaying the raw screenshot with the project omitted (rhythm repair alone) produced 21 errors. With the project it produced 34. This isolates the net regression to page comparison. The other five scored inputs in the first table had identical counts with and without their projects.

A local counterfactual suppressed the fill heuristic on complete bars (no short or overfull bar and no untimed project chord). It reduced screenshot errors to 20, restored bars 7 and 9 completely, restored the deleted G3 in bar 13, and retained the correction in bar 16. The same experiment on the mild simulated Beethoven image described below restored a deleted C3 in bar 8 (521 → 520 errors). Mozart's mild image remained at 616 errors. The experiment whitened 6% of the pixels inside each applicable recognized head box in an in-memory copy of the binary project image to bypass the fill criterion. This approximates the proposed guard. The implementation and its resulting warning behavior still need verification.

### Simulated phone photos

The existing PDFs were rendered at 210 DPI, padded by 10% of the width, warped with perspective shear and vertical curvature, shaded with uneven lighting, blurred and saved as JPEGs. Mild variants used one quarter of the moderate distortion, shading and blur. The strong multipage variant doubled the moderate distortion, resized to 72% and used JPEG quality 58 instead of 78. The first page of `multipage.pdf` contains six bars. These are controlled synthetic inputs. Further real phone photos with verified notes are needed to measure accuracy on actual captures.

| Mild simulated photo | Recognized / printed bars | Reference notes | Raw → imported errors | Unlisted wrong bar positions | Listed correct bar positions | Time |
| --- | ---: | ---: | ---: | --- | --- | ---: |
| Bach | 30 / 30 | 173 | 14 → 14 | — | — | 7.53 s |
| Beethoven | 18 / 19 | 656 | 535 → 521 | 5, 17, 19 | — | 11.61 s |
| Chopin | 11 / 12 | 375 | 490 → 490 | 5 | — | 9.55 s |
| Mozart | 16 / 31 | 475 | 611 → 616 | 3, 4, 17–31 | 1 | 14.27 s |
| Multipage, first page | 6 / 6 | 72 | 20 → 20 | — | — | 7.10 s |

Chopin's bar 8 is explicitly reported missing. Beethoven and Mozart have major segmentation errors and their apparent bar positions after missing or merged content are uncertain. The Beethoven deletion in position 8 is independently visible in the before/after comparison of that same recognized bar. Mozart's 16 bars have substantial omissions despite being accepted as an import.

| Moderate/strong simulated photo | Outcome | Time |
| --- | --- | ---: |
| Bach | Refused: multiple movements | 8.43 s |
| Beethoven | Refused: Audiveris exit code 1 | 7.51 s |
| Chopin | Refused: multiple movements | 10.18 s |
| Mozart | Refused: multiple movements | 13.25 s |
| Multipage, first page | Refused: multiple movements | 7.58 s |
| Multipage, first page (strong) | Refused: multiple movements | 4.88 s |

### Real photo layout experiment

The original passacaglia has five systems, ten staves and 22 bars. Audiveris identified nine staves and 16 measure stacks, with three parts accounting for four staves. `MusicXmlScoreReader` refused it. A cropped and doubled copy was also refused (17.88 s), with 10 detected staves across six systems and 17 measure stacks.

A separate local derivative was manually dewarped using staff-line traces from the Audiveris project and the visible page, cropped and doubled. Audiveris recovered all five systems, all ten staves and all 22 measure stacks (4, 5, 4, 4, 5). It still split the fourth system into two single-staff parts while the other four systems formed a grand staff. The import was refused after 17.88 s. This isolates the remaining structural blocker to part grouping in this derivative. There is no note-by-note reference for this photo.

Another experiment passed the PDF layout settings (`indentations=false`, `minStaffLength=20`) to image recognition using a temporary local executable wrapper. The passacaglia and the dewarped derivative still failed (7.74 s and 18.17 s). Results on moderate simulations were:

| Input | Outcome | Raw → imported errors | Unlisted wrong positions | Listed correct positions | Time |
| --- | --- | ---: | --- | --- | ---: |
| Bach | 6 of 30 bars accepted | 190 → 190 | 7–30 | — | 8.56 s |
| Multipage, first page | 6 of 6 bars accepted | 90 → 90 | — | — | 7.58 s |
| Chopin | Refused: parts of 8 and 7 measures | — | — | — | 9.57 s |
| Mozart | 12 of 31 bars accepted | 543 → 543 | 5, 8, 9, 11–31 | — | 12.70 s |

These settings can produce a loadable but severely incomplete score. Recognition selection needs to evaluate page coverage in addition to the consistency of the emitted bars.

### Causes and proposed changes

1. **Destructive fill heuristic (highest priority).** Preserve already timed notes in complete scan bars on fill evidence alone and flag those bars for review. Require independent evidence, such as a head lying on the actual beam geometry, before deleting a note. Grade alone is insufficient because actual lost heads scored around 0.78–0.80. Verify both the synthetic test and the existing invented-note recovery tests. The complete-bar guard experiment recovered 14 screenshot errors and one Beethoven error; a stricter deletion rule still requires evaluation on incomplete bars.
2. **Photo geometry and part grouping.** Add geometry-aware crop, deskew and dewarp before recognition, evaluated against known page captures. Check staff/system and barline coverage and use this information in retry selection. Only combine single-staff fragments into a grand staff when aligned bars and staff pairing support the decision. The manual dewarp experiment restored structural coverage, but still left the fourth system's grouping unresolved.
3. **Rhythm and symbol errors.** The clean-blurred rest was recognized as a G4 half-note triplet member; two bass chords acquired an extra B3. Dense bar 1 contains two recognized `TUPLET_THREE` symbols with grades 0.478 and 0.604 where the reference has ordinary notes and fingering. Dense-blurred bar 7 has two quarters in place of eighths and consequently shifted onsets. Use beam/stem/flag and symbol-position evidence to flag contradictory rhythms and compare alternative readings before applying automatic changes. The screenshot's unlisted bar 1 also has incorrect durations despite a loadable measure.
4. **Pitch and warning coverage.** The scanned PDF has five D4 substitutions for ledger-line C4 (two error entries each); the clean-blurred extra B3 heads are also structurally plausible. Check low-confidence or ledger-sensitive notes and conflicting recognition alternatives, and mark suspect bars when evidence is inconclusive. The PDF symbol comparison can establish the intended pitches on a vector score; a photo requires independent recognition or visual evidence.

### Verification and limitations

The application still uses its existing import behavior pending user approval of changes. The new synthetic regression is explicitly skipped in the normal suite after the expected failure was demonstrated, so it can be enabled when the fix is implemented. The relevant tests passed (76), and the complete local non-integration/non-live suite finished with 4,695 passed, 2 skipped and 0 failed. One repeat of the suite failed the pre-existing `NormalizeAndRepair_ProjectCannotBeUsed_RepairsTheReadingWithoutIt` case for `other bars` on a one-byte difference at ZIP header offset 10, consistent with a ZIP timestamp boundary. The unchanged rerun passed. The existing Blazor test interop warnings were also emitted during compilation.

The screenshot reference remains the hand transcription above. The available real photograph lacks a verified note reference, and all generated photographs are simulations. The accuracy assessment required neither external AI nor a database. Temporary local evaluation code and outputs are in `/tmp/pianomapper-photo-check.jbFJX5/` (`Program.cs`, `simulate.py`, `dewarp.py`, `compare.py` and `summary.json`) for this run and may be cleared by the OS. The user's images and their derived artifacts remain outside tracked repository files.

## Implementation follow-up (2026-12-20)

The user approved implementing the proposed fixes. The note-deletion regression test is enabled and passes. The scan repair now requires dense ink to continue beyond a head at beam thickness before treating it as a beam fragment, preserves timed heads in complete bars, and lists ambiguous heads for review. Incorrect triplets can be restored to ordinary eighths when every triplet marking is weak, the bar has a rhythmic contradiction, and both hands fit the original note types, dots and columns without further symbolic changes. A genuine weak triplet in an aligned bar has a regression test that preserves it.

JPEG orientation is applied before recognition. Independently traced staff lines supply deskewing, dewarping and staff/barline coverage estimates. Images with distorted geometry, missing coverage or doubtful recognition can receive up to two additional readings. Page coverage takes precedence in selecting a reading. A missing system or substantial missing measure coverage causes a readable rejection; smaller estimated omissions are persisted as import warnings. A split pair of single-staff parts can be rejoined when the project establishes aligned barlines, the other systems establish the same grand staff, the unused parts contain placeholder rests, and the meter, divisions, keys and clefs agree. Rejoined systems are flagged for review.

Scan warnings now use low-confidence noteheads and tuplets, ledger-sensitive positions, beam/flag contradictions, rhythmic column alignment, irregular duration outliers and disagreements between comparable readings. A rhythmically valid alternative can correct a structurally wrong bar when every more confidently recognized pitch is preserved. The existing vector-PDF recognition accuracy counts are unchanged.

### Regression corpus after implementation

| Input | Previous imported errors | New imported errors | Wrong bars without a warning | Observed time | Outcome |
| --- | ---: | ---: | --- | ---: | --- |
| Clean | 0 | 0 | — | 3.2 s | Four bars, one reading |
| Clean blurred | 7 | 3 | — | 8.9 s | Alternative restores the false-rest rhythm in bar 1 |
| Dense | 20 | 0 | — | 25.9 s | Both false triplets are repaired |
| Dense blurred | 6 | 0 | — | 14.2 s | Alternative recognizes the missing flags and rhythm |
| Scanned PDF | 10 | 10 | — | 75.7 s | All five ledger-line pitch substitutions are now listed |
| Local screenshot | 34 | 18 | 3 | 11.4 s | All 16 bars retained, including the formerly deleted notes |
| Local passacaglia photo | Refused | Unknown | Unknown | 24.7–30.0 s | All 22 bars and ten staves recovered and imported as a grand staff |

The four original rendered fixtures and the screenshot were retested through the local converter and repair path. Timings are observed elapsed times, with some evaluations running concurrently. The passacaglia still lacks an independently verified note transcription, so its successful import establishes layout recovery and loadability. Some of its bars remain doubtful and are listed. Modified photo inputs can take longer to import because of geometry correction, alternative recognition and their higher resolution. The scanned PDF retained its 300 DPI reading after the 350 DPI attempt failed with exit code 1, and its 18-bar output is fully covered by the new warnings for wrong-note bars.

### Mild simulated photos after implementation

| Input | Previous recognized bars | New recognized bars | Previous imported errors | New imported errors |
| --- | ---: | ---: | ---: | ---: |
| Bach | 30 / 30 | 30 / 30 | 14 | 11 |
| Beethoven | 18 / 19 | 18 / 19 | 521 | 520 |
| Chopin | 11 / 12 | 11 / 12 | 490 | 490 |
| Mozart | 16 / 31 | 30 / 31 | 616 | 575 |
| Multipage, first page | 6 / 6 | 6 / 6 | 20 | 0 |

The more complex images are still substantially imperfect. Their error counts remain positional estimates where bars were lost or merged, and the staff/barline coverage detector supplies a lower-bound estimate rather than a complete transcription of the page. Real phone photos of the referenced fixtures are still needed to evaluate recognition accuracy on actual captures.

The moderate and strong variants were also rerun. Moderate Bach and Chopin still fail to recognize one complete movement, Beethoven still fails with an Audiveris exit code, and the strong multipage variant still fails. Moderate multipage imports all six bars with 82 note errors, all incorrect bar positions listed. Moderate Mozart imports only 12 of its 31 bars with 559 positional note errors. Its weak staff-trace coverage and mostly invalid bars now produce an explicit page-coverage warning, verified by replaying the captured recognition with the final coverage logic. This remains a severely incomplete recognition.

### Verification

The full local .NET suite excluding database integrations and live APIs passed with 4,718 passed, one skipped (optional real PDFBox renderer), and zero failures. The release solution build passed with zero errors and thirteen existing Blazor test interop warnings. Tests cover the original deletion, confirmed beam fragments, low-confidence pitches, false and genuine triplets, alternative disagreements, guarded alternative repairs, photo orientation, curved staff tracings, partial staff coverage, retry selection, coverage warnings and aligned split-system reconstruction. PDF fixture tests confirm the previous recognition counts and the expanded scan warning coverage.
