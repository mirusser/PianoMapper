# Plan: fix the recognition errors in imported PDF scores

**Goal:** import the four test PDFs with correct clefs, keys, meter, triplets and tempo words, without AI, and say which measures are still doubtful.

## What I found (trial runs of the app's own Audiveris command, nothing changed in the app)
- **Scan resolution causes many of the errors.** Audiveris reads PDFs at 300 DPI. At 350, Beethoven's left hand is right (C2/C3, not A3/A4) and its false key changes are gone. Bach gets its 3/4, correct key and partial bars.
- **Printed words are never read**, because no language data is installed. With it, "Grave" and "Allegro di molto e con brio" come out right. "Largo" and "Andante grazioso" still don't.
- **Chopin's triplets:** the "3" is printed only once. Audiveris's `implicitTuplets` switch cuts overfull bars from 10 to 2, but breaks good bars in Beethoven and Mozart.
- **No single setting wins.** Mozart is best at today's 300 (6 overfull bars, 10 at 350). At 400 it fails: over Audiveris's 20-megapixel limit.
- **Audiveris logs its own failures** (missing clef, bad rhythm, lost bar) and the app discards them.
- **Correction:** Mozart is not missing 5 bars. The page has 31 and all were read. Chopin is missing one, bar 8, lost in Audiveris's export.

## Decisions
- Try a few settings per PDF and keep the best result, instead of changing one global setting.
- Judge a result by its own consistency: bars that add up, every staff has a clef, no bar lost.
- AI review stays optional and runs after this, on the better result.

## Phase 1: measure, then the simple win
- [x] **Task 1: Accuracy baseline** (S, no dependencies)
  - Accept: a test reports pitch, rhythm and bar errors per score. Mozart uses its MusicXML (first 31 bars, grace notes removed), Bach its LilyPond source; Beethoven and Chopin use facts checked by hand against the PDF.
  - Accept: today's numbers are recorded, and "31 of 36" is corrected in the fixture README.
  - Verify: the test passes on the stored archives, without Audiveris.
  - Files: a new test class reusing `AiScoreErrorComparison`, fixture README.
  - Done differently: the Mozart MusicXML is not the first 31 bars. It is the 18-bar theme with both repeats written out (36 measures). Bars 19-31 are transcribed from the PDF instead.
- [x] **Task 2: Read printed words** (S, no dependencies)
  - Accept: `make` installs the English data once, pinned by checksum (23 MB), and Audiveris finds it. Import still works without it.
  - Accept: Beethoven shows "Grave" at bar 1 and "Allegro di molto e con brio" at bar 11; stray text such as "_" is dropped.
  - Verify: launcher tests, plus a real Beethoven import in the browser.
  - Files: `scripts/run-web.sh`, its test, `AudiverisProcessRunner.cs`, `AudiverisMusicXmlNormalizer.cs`, `docs/make.md`.
  - Done differently: the data alone did not bring "Allegro di molto e con brio" at 300 DPI, and it changed Chopin bar 11. Telling Tesseract the PDF's real resolution (`typicalImageResolution=300` in `AudiverisImageScoreConverter.cs`) fixed both and also reads "Largo". It stays 300 for both readings of Task 4, see there. `AudiverisProcessRunner.cs` needed no change.

**Checkpoint 1:** no pitch or rhythm changes in any score; you review the baseline numbers.

## Phase 2: pick the best reading
- [x] **Task 3: Score one reading** (S, after 1)
  - Accept: a small class counts overfull and short bars (pickups allowed), staves without a clef, and lost bars, from the MusicXML and the Audiveris log.
  - Accept: its count picks the best of the readings Phase 2 makes, on all four scores. (Changed by you on December 20, 2026. It was: "its ranking agrees with Task 1's accuracy on all trial readings".)
  - Verify: unit tests on small captured archives and logs.
  - Known limit: the count sees whether a bar adds up, not how wrong it is. Among the trial readings it orders some pairs wrongly: Chopin at 350 DPI has 10 problems against 11 at 300, but 424 note errors against 399, and two Mozart readings the app never makes or keeps (300 DPI with `implicitTuplets`, 200 DPI) look better than 350 DPI but are worse. The margins are thin, so another PDF could get a slightly worse reading than a single 300 DPI one.
- [x] **Task 4: Second reading at 350 DPI** (M, after 3)
  - Accept: PDFs are read at 300 and 350 and the better one is kept; a failed reading never fails the import if the other worked.
  - Accept: Bach and Beethoven improve as above; Mozart is unchanged.
  - Verify: converter tests with a fake runner, then the four real PDFs.
  - Files: `AudiverisImageScoreConverter.cs`, options, tests.
  - Done differently: Tesseract is told 300 at both resolutions. Told 350 at 350 DPI, Beethoven loses "Allegro di molto e con brio" and gets three fingerings and an "mp" that are not printed; the notes are the same either way. No new option: the limit of five pages is fixed in the converter. A small page counter (`PdfPageCount.cs`) replaces a PDF library; when it can't count the pages (an encrypted PDF, for example), the PDF is read once.
- [x] **Task 5: Triplet retry** (S, after 4)
  - Accept: runs only when the best reading still has overfull bars, and is kept only if it scores better.
  - Accept: Chopin has at most 2 overfull bars; no other score gets worse.
  - Verify: same as Task 4.

**Checkpoint 2:** accuracy is better or equal on every score, and import time is acceptable to you.

Measured in the running app on December 20, 2026, with Task 6 included. Errors are wrong pitches, wrong rhythms, and missing or extra notes together.

| Score | Errors before | Errors now | Reading kept | Time before | Time now |
| --- | ---: | ---: | --- | ---: | ---: |
| Bach | 8 | 0 | 350 DPI | 8.4 s | 10.9 s |
| Beethoven | 571 | 227 | 350 DPI | 12.2 s | 32.3 s |
| Chopin | 399 | 44 | 350 DPI, implied triplets | 10.8 s | 26.8 s |
| Mozart | 152 | 143 | 300 DPI | 19.7 s | 46.8 s |

## Phase 3: repair and report the rest
- [x] **Task 6: False key changes** (S, after 5)
  - Accept: a key change at the start of a line, on one staff only, against an established key, is removed and the pitches it altered are restored (Mozart bars 7 and 23).
  - Accept: real key changes stay.
  - Verify: normalizer unit tests, Mozart accuracy.
- [x] **Task 7: Say what is doubtful** (M, after 3)
  - Accept: **Simplified on import** lists "measures 4, 7 may be misread", and names a lost bar or missing clef. The alternate recognizer already has this message; reuse it. AI imports show it too.
  - Verify: endpoint tests, plus a Chopin import in the browser.
  - Known limit: only measures that don't add up are named. Measures with the right number of beats and wrong notes are not (Beethoven 6, 7 and 15, Mozart 20, for example). Repeating an AI import can't name lost bars or missing clefs, because its log is gone.
- [x] **Task 8: Final check** (S, after all)
  - Accept: new captures of all four scores beside the PDF; stored archives, user guide and report updated; all tests pass.

## Risks
- **Bars that add up can still hold wrong notes.** Task 3 tests this before anything depends on it.
- **Slower import:** each extra reading took 11-28 s per page. Long PDFs need a limit (question 1).
- **Four scores are a small sample.** Add one or two of your own PDFs if you can.

## Not in this plan
- Grace notes and clef changes (score model work), the AI review's misplaced Bach trill, photo imports beyond Task 2, and missing trills, dynamics and fingering.

## Questions for you
1. May a PDF import take two to three times as long for a better result? I'd say yes up to 5 pages, then one reading only.
2. Is a 23 MB download on the first `make` fine? I'd say yes.
3. Should saved scores be re-read? I'd say no, only new imports.
