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
- [ ] **Task 1: Accuracy baseline** (S, no dependencies)
  - Accept: a test reports pitch, rhythm and bar errors per score. Mozart uses its MusicXML (first 31 bars, grace notes removed), Bach its LilyPond source; Beethoven and Chopin use facts checked by hand against the PDF.
  - Accept: today's numbers are recorded, and "31 of 36" is corrected in the fixture README.
  - Verify: the test passes on the stored archives, without Audiveris.
  - Files: a new test class reusing `AiScoreErrorComparison`, fixture README.
- [ ] **Task 2: Read printed words** (S, no dependencies)
  - Accept: `make` installs the English data once, pinned by checksum (23 MB), and Audiveris finds it. Import still works without it.
  - Accept: Beethoven shows "Grave" at bar 1 and "Allegro di molto e con brio" at bar 11; stray text such as "_" is dropped.
  - Verify: launcher tests, plus a real Beethoven import in the browser.
  - Files: `scripts/run-web.sh`, its test, `AudiverisProcessRunner.cs`, `AudiverisMusicXmlNormalizer.cs`, `docs/make.md`.

**Checkpoint 1:** no pitch or rhythm changes in any score; you review the baseline numbers.

## Phase 2: pick the best reading
- [ ] **Task 3: Score one reading** (S, after 1)
  - Accept: a small class counts overfull and short bars (pickups allowed), staves without a clef, and lost bars, from the MusicXML and the Audiveris log.
  - Accept: its ranking agrees with Task 1's accuracy on all trial readings. **If it doesn't, stop and rethink Phase 2.**
  - Verify: unit tests on small captured archives and logs.
- [ ] **Task 4: Second reading at 350 DPI** (M, after 3)
  - Accept: PDFs are read at 300 and 350 and the better one is kept; a failed reading never fails the import if the other worked.
  - Accept: Bach and Beethoven improve as above; Mozart is unchanged.
  - Verify: converter tests with a fake runner, then the four real PDFs.
  - Files: `AudiverisImageScoreConverter.cs`, options, tests.
- [ ] **Task 5: Triplet retry** (S, after 4)
  - Accept: runs only when the best reading still has overfull bars, and is kept only if it scores better.
  - Accept: Chopin has at most 2 overfull bars; no other score gets worse.
  - Verify: same as Task 4.

**Checkpoint 2:** accuracy is better or equal on every score, and import time is acceptable to you.

## Phase 3: repair and report the rest
- [ ] **Task 6: False key changes** (S, after 5)
  - Accept: a key change at the start of a line, on one staff only, against an established key, is removed and the pitches it altered are restored (Mozart bars 7 and 23).
  - Accept: real key changes stay.
  - Verify: normalizer unit tests, Mozart accuracy.
- [ ] **Task 7: Say what is doubtful** (M, after 3)
  - Accept: **Simplified on import** lists "measures 4, 7 may be misread", and names a lost bar or missing clef. The alternate recognizer already has this message; reuse it. AI imports show it too.
  - Verify: endpoint tests, plus a Chopin import in the browser.
- [ ] **Task 8: Final check** (S, after all)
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
