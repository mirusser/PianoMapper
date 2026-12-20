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
