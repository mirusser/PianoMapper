# Plan: Repeat signs and first/second endings

**Date:** 2026-11-29
**Goal:** Draw the repeat signs and the 1./2. brackets a score already stores (Phase 1), then make playback, practice and note checking follow them (Phase 2).

Status: Phase 1 is committed. Phase 2 is implemented in the working tree; browser, performance and user listening checks remain open below.

## Request

The user asked to "create a plan for both (drawing and playback) as two phases basically", as the answer to this offer:

1. **Draw them:** repeat signs and the 1./2. brackets above the staff, as in the PDF. This affects only the drawing.
2. **Follow them:** make playback, practice and note checking repeat. The same measure is then played more than once, which affects the cursor, page turning and grading.

Nothing needs re-importing: the data is already saved.

### Success criteria

- **Phase 1:** in "I Hope You Die (Sheet Music) - corrected", every repeat sign and bracket of the PDF is drawn at its measure, in light and dark mode, on the smallest (about 928x240) and the wide (1810x304) score canvas, and no measure without a sign changes its note spacing.
- **Phase 2:** with repeats on, the same piece plays 89 measures in the written order. Cursor, page turns, note highlight, held-note markers, verdict colors, next-key hints, Pause/Resume and the click all match what sounds. With repeats off, or for a score without repeats, every result is what it is today.
- Press-to-sound and tick costs are no worse than today (see "Performance").

### Assumptions

- Browser app only. The OpenTK desktop client (`PianoMapper/`) keeps playing linearly and drawing plain barlines; it must only keep compiling and passing its tests.
- No change to the saved-score format, the database, the MusicXML reader's output, or the AI contract.
- The canvas does not print measure numbers today and this plan does not add them. The PDF's numbers are used only to find the measures.

## Context

Checked on commit `b747498` (2026-11-29). The working tree was clean: the dotted-note and staccato-dot work that was staged when this plan was requested is now in that commit. Plan and implement against it, and do not restyle it.

### The data

- **Reference piece:** `score/I Hope You Die (Sheet Music).pdf` and `score/I Hope You Die (Sheet Music) - corrected.musicxml` (gitignored). 68 measures, 4/4, 80 BPM, 1,409 notes, 1,368 events.

| What | Measures |
|---|---|
| Forward repeat (left barline) | 11, 18, 37, 42, 54, 59 |
| Backward repeat (right barline) | 14, 21, 40, 45, 57, 62 |
| Ending "1" (start left, stop right) | 14, 40, 57 |
| Ending "2" (start left, discontinue right) | 15, 41, 58 |

- **Played order:** 1-14, 11-13, 15-21, 18-40, 37-39, 41-45, 42-57, 54-56, 58-62, 59-68. That is 89 measures in 10 uninterrupted runs.
- **No tie crosses a repeat or ending boundary** in this piece (the only ties over a barline leave m. 48, 49 and 67).
- **Dirty data to expect:**
  - m. 17, 36 and 58 carry `heavy-light` on the right and m. 41 carries `light-heavy` on the left. Each describes the same line as the repeat sign on the other side of that barline. The m. 41 one is stored as `ScoreBarlineStyle.Final`; drawing it would put a final barline in the middle of the piece.
  - The older saved score "I Hope You Die (Sheet Music)" has "1" instead of "2" on m. 15 and m. 58.

### What exists

- `ScoreBarline`, `ScoreEnding`, `ScoreMeasure.LeftBarline/RightBarline` (Core/Music) are parsed by `MusicXmlScoreReader.Barlines.cs`, stored by `ScoreDocumentSerializer`, and kept by `ScoreMeasureRange`, `ScoreTiming` and the part merge. Nothing that draws, plays or grades reads them.
- `ScoreTiming.MapMeasureMarks` moves a barline's marks to the measure that holds their position when the user picks another meter. A repeat can then land in the middle of a new measure, and two marks can overwrite each other (decision D5).
- Jumps (`<sound dalsegno/tocoda/dacapo/fine>`) are only reported as an import warning; they are not stored on the score.

### How the score view works today

- `Piano.razor` keeps `importedScore` -> `loadedScore` (`ScoreTiming.Apply`) -> `selectedScore` (`ScoreMeasureRange.Create`, renumbered from 0). Drawing, playback, practice and note checking all use `selectedScore`. Five places assign it: load, unload, From/To, timing change, fingering edit.
- **Drawing:** `GrandStaffSceneBuilder.BuildStaticScoreParts` (barline loop, `CreateNotationMeasureLayout`, `GetNotationTopYByMeasure`) -> `GrandStaffVerticalFit.Apply` -> `GrandStaffSceneCache` -> `canvas.js`. The canvas cursor uses the same `ScoreNotationMeasureLayout`s, so room reserved there moves the cursor with the notes.
- **Cursor:** `ScoreCursorPlaybackState` is pushed once; `canvas.js` computes the beat from the audio clock in **one function**, `getScorePlaybackBeats`. Cursor position, window check and note highlight all start from that number.
- **Playback:** `BrowserScorePlayback` -> `ScorePlayback.CreateSchedule` -> `ScoreDerivation.Flatten` (memoized per `Score` instance) -> one packed byte array -> `scheduleScoreAhead`, which picks the anchor and creates every note in one task.
- **Grading:** `PracticeSession`/`Grader` work on `ScoreEvent` index and beats; verdict dictionaries are keyed by `ScoreNote`. `ScoreNote` is a record, so its equality includes `MeasureIndex`.
- **Saved progress** (`ProgressStore`, history, levels) is written only for generated exercises, which have no barline marks. Loaded-score practice stores nothing, so Phase 2 cannot affect saved progress.

### Terms used below

| Term | Meaning |
|---|---|
| Written measure / beat | Position in `selectedScore`, the notation on screen. |
| Played measure / beat | Position in the performance, counting every pass. |
| Run | A stretch of played measures that are consecutive in the notation. The reference piece has 10. |
| Pass | One time through a repeated section. |

### Engraving reference

Measured from the PDF at 300-400 dpi, in staff spaces (sp). These are the targets for Tasks 1, 6a and 6b. One sp is 7.5 px on the 240 px canvas and 9.9 px on the 304 px canvas.

| Element | Value |
|---|---|
| Heavy line | 0.6 sp wide, through both staves like the barlines |
| Heavy to thin line, clear gap | 0.45 sp |
| Thin line | 0.13 sp (never below the normal barline's px width) |
| Thin line to dot centre | 0.57 sp |
| Dots | radius 0.2 sp, in the two spaces next to the middle line, on each staff |
| Sign, outer edge to outer edge | about 1.95 sp |
| Dot to first notehead | 2.2 sp (there is room in the PDF; the app needs at least about 0.8 sp) |
| Bracket line above the top staff line | 4.1-4.3 sp, higher only if notation needs it |
| Bracket hooks | 1.8 sp down from the line; "stop" has a right hook, "discontinue" has none |
| Label | serif "1." / "2.", about 1.3 sp tall, under the line, 0.55 sp right of the left hook |
| Bracket ends | the 1. bracket ends at the backward sign's thin line; the 2. bracket starts at that sign's right edge; a discontinued bracket ends at its barline |

### Verification commands

`PianoMapper.Tests.csproj` copies `../mia_sebastians_theme_ivanovskaya_transcription.musicxml`, which moved to gitignored `score/`. Do not fix that here. Use this targets file outside the repo (tried on 2026-11-29):

```bash
S=$(mktemp -d)
cat > "$S/fixture.targets" <<'EOF'
<Project>
  <ItemGroup Condition="'$(MSBuildProjectName)' == 'PianoMapper.Tests'">
    <Content Remove="..\mia_sebastians_theme_ivanovskaya_transcription.musicxml" />
    <Content Include="$(MSBuildProjectDirectory)\..\score\mia_sebastians_theme_ivanovskaya_transcription.musicxml"
             Link="Fixtures\mia_sebastians_theme_ivanovskaya_transcription.musicxml"
             CopyToOutputDirectory="PreserveNewest" />
  </ItemGroup>
</Project>
EOF
# all .NET tests; add --filter 'Category!=Integration' when Docker is not available
rtk dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj -p:CustomAfterMicrosoftCommonTargets="$S/fixture.targets"
rtk node --test PianoMapper.Tests/JavaScript/*.test.mjs
```

Baseline on 2026-11-29: 3,284 .NET tests pass and 2 skip without the integration category; 193 JavaScript tests pass.

**Pixel checks** use headless Firefox over WebDriver BiDi, with the standalone WASM server and the MusicXML file picked through the file input. Four shots per case: 928x240 and 1810x304, light and dark, next to the PDF crop. Use the "From" select to reach a measure: Previous/Next snap back while idle note checking is on (known, not part of this plan).

**Test data:** `score/` is gitignored, so automated tests must not read it. They use small MusicXML snippets or scores built in code with the reference piece's structure. The older saved score's case is checked in the browser with a copy of the corrected MusicXML, outside the repo, whose m. 15 and m. 58 endings say "1". No check writes to the database.

### Constraints from `.agents/lessons.md` that bind this work

- Never derive a scene-X distance from a Y quantity. Sign and bracket shapes are drawn in `canvas.js` in staff spaces; any scene-X room is measured in pixels at 928x240.
- Cap any reserved width at the measure's own share, and check note movement at 1-12 measures per page, not only at 5.
- Internal barlines stay at their true position; only notes near the edge move.
- Fingering stays in its per-measure lane above the staff. Text collisions are resolved in `canvas.js` from `measureText`.
- Nothing may leave the canvas: `GrandStaffVerticalFit` must measure everything that is drawn.

## Architecture

### Phase 1: what is drawn

- **Repeat signs are lines.** New `GrandStaffLineKind`s (`RepeatForward`, `RepeatBackward`, `RepeatBoth`, appended) carry one X and the barline's Y span, and replace the plain barline there. They flow through the scene cache, vertical fit and JSON like any line. `canvas.js` draws heavy line, thin line and dots in staff spaces and finds the dot rows from the staff lines.
- **Brackets are their own scene list** (`EndingBrackets`), like `ArpeggioMarks`, because label and insets need pixel-level drawing.
- **Only repeats and endings are read.** `ScoreBarline.Style` stays undrawn (D9), so the m. 41 "final" style cannot appear.

### Phase 2: the seam

Expand the score into its **played order** once, run every engine on that, and translate back only where something is shown.

```
selectedScore (written) --ScorePlayOrder--> ScorePerformance
                                             |- Played: Score        -> Flatten, ScorePlayback, PracticeSession/Grader,
                                             |                         NoteReadingSession, click, MIDI output, piano roll
                                             |- Segments             -> canvas.js: played beat -> written beat
                                             |- ToWrittenBeats       -> page turns, cursor, held-note markers
                                             '- verdict/expected map -> note colors on the written notes
```

- `Played` is an ordinary `Score`: measures repeated in play order, every note re-created with its played `MeasureIndex` (as `ScoreMeasureRange` already does). Each pass therefore has its own `ScoreNote`s, and no engine needs to know about repeats.
- A segment is `(PlayedStartBeat, WrittenStartBeat)`, one per run. Inside a run, written beat = played beat + a constant. The reference piece needs 10.
- **Identity:** when nothing repeats (or the setting is off), `Played` *is* the written `Score` instance and the maps do nothing. Scores without repeats and generated exercises keep today's code path, results, memo hits and cost.

Rejected alternatives: teaching each engine about passes (touches eight of them plus JS); drawing the expanded score (the notation would no longer match the PDF).

### Blast radius of playing a measure twice

| Keyed by | Where | Effect and handling |
|---|---|---|
| Absolute beat, engine side | `ScorePlayback`, `PracticeSession`, `Grader`, `NoteReadingSession`, rhythm anchor, timing gauge, click, piano roll, MIDI output | Played beats throughout. No code change. |
| Absolute beat, display side | `canvas.js` (`getScorePlaybackBeats`), `UpdateScoreWindowPairFromCursor`, `RefreshCanvasScene` (`cursorBeats`, `CurrentOnsetBeats`, `performedNoteBeats`) | Converted to written beats at these entry points only (Tasks 11-16). |
| `pausedBeats` | `ScoreCursorAnchor`, `getScorePlaybackBeats` | Played beats; converted by the same function. |
| `ScoreNote` | verdicts, expected notes | Mapped to the written note (Task 14). |
| Page | `ScoreGrandStaffWindowPair`, row status label | Pages in play order (Task 12). |
| `ScoreNoteAddress` | fingering edit, selection | Written only. Unchanged. |
| Pitch | next-key hints, active keys | Taken from the played notes. No mapping needed. |
| Saved progress, history, levels | generated exercises only | Unaffected. |

### Following rules (`ScorePlayOrder`)

Worked out with a throwaway prototype against the reference piece, the older saved score and the cases below. The signs decide the structure; ending *numbers* only refine it, because numbers are what recognition gets wrong.

1. **Section start:** the latest forward repeat, else the measure after the previous section's last backward repeat, else the first measure.
2. **Ending group:** the last bracket that starts inside the section, up to its backward repeat, is the first ending, even if its printed bracket is shorter. A bracket that starts in the very next measure, unless that measure opens with a forward repeat, continues the group: it is another repeat ending if a backward repeat ends it, otherwise the final ending.
3. **Numbers:** if the group's numbers, in order, are exactly 1..N without gaps or duplicates ("1", "2" or "1, 2", "3"), they say which pass plays which ending. Otherwise the order on the page does: first bracket pass 1, second bracket pass 2, and so on.
4. **Passes:** no brackets: `RepeatTimes`. One bracket: the larger of `RepeatTimes` and N + 1. Several: N. Capped at 16, so a file with `times="1000000"` cannot build a huge score.
5. **Ignored (played straight through):** a bracket with no backward repeat in its group, a forward repeat with no backward one, a forward repeat stored on a right barline, a backward repeat stored on a left barline, an orphan bracket end.
6. **Ties:** where a run ends by jumping *back*, a tie out of its last measure is dropped in `Played`, so it cannot merge with an unrelated note at the jump target. A jump *forward* over an ending keeps it.

Test vectors (`|:` forward, `:|` backward, `[n` bracket start, `]` bracket end):

| Written | Played |
|---|---|
| `m m:\|` | 1 2 1 2 |
| `\|:m m [1 m:\|] [2 m] m` | 1 2 3 1 2 4 5 |
| `\|:m [1,2 m:\|] [3 m] m` | 1 2 1 2 1 3 4 |
| `\|:m [1 m:\|] [2 m:\|] [3 m] m` | 1 2 1 3 1 4 5 |
| `\|:m [1 m:\|] m m` (no second bracket) | 1 2 1 3 4 |
| `\|:m m:\|x3 m` | 1 2 1 2 1 2 3 |
| `\|:m m:\|x1 m` | 1 2 3 |
| `m m:\| m m:\| m` | 1 2 1 2 3 4 3 4 5 |
| `m:\| \|:m:\|` | 1 1 2 2 |
| `\|:m [1 m:\|] [1 m] m` (the older saved score) | 1 2 1 3 4 |
| `\|:m [2 m:\|] [1 m] m` | 1 2 1 3 4 |
| `\|:m [ m:\|] [ m] m` (no numbers) | 1 2 1 3 4 |
| `\|:m m:\| [2 m] m` (first bracket lost) | 1 2 1 2 3 4 |
| `\|:m [1 m] m:\| [2 m] m` (short printed bracket) | 1 2 3 1 4 5 |
| `\|:m [1 m:\| [2 m m m` (bracket ends lost) | 1 2 1 3 4 5 |
| `m \|:m m m`, `m [1 m] m` | straight through |
| Reference piece | the 89 measures above |
| Older saved score ("1", "1") | the same 89 measures |

## Open decisions

None blocks starting. Each has a recommendation the tasks assume; the last column says what changes if you choose otherwise.

| # | Question | Options | Recommendation | Tasks |
|---|---|---|---|---|
| D1 | Is following repeats a setting, and what is its default? | A: checkbox "Play repeats" next to "Play with click", on by default, not remembered after a reload (like its neighbour). B: the same, off by default. C: always on. | **A**: a written repeat means "play it again", and one click turns it off to drill straight through. | 13 |
| D2 | What does it cover? | A: playback, timed practice and note checking, one setting. B: playback only. C: playback and timed practice; note checking stays linear. | **A**: what you hear is what you are graded on. With B stop after Task 13; with C skip Task 16. | 13-16 |
| D3 | From/To cuts a repeated section | A: a section repeats only when all of it, up to its last backward repeat, is inside the range. B: a backward repeat whose start is cut off jumps to the first selected measure. C: no repeats unless the whole piece is selected. | **A**: 11-14 plays 11-14, 11-13 (the first ending is skipped the second time); 11-15 adds 15; 12-13, 13-15 and 14-16 play once. To drill one measure, select it. | 9 |
| D4 | Colors and counts of a measure played twice | While playing, A: show the current pass; entering it again clears its colors. B: keep the first pass until it is overwritten. When finished, A: a note that was wrong in any pass stays marked. B: the last pass wins. | **A and A**: the second pass starts clean, and no mistake disappears at the end. Counts and accuracy cover every pass either way (89 measures' notes). | 14-16 |
| D5 | The user picks another meter (Timing card), which re-bars the score | A: keep repeats and endings only if every one of them still falls on a barline (4/4 shown as 2/4), otherwise drop them all, from drawing and playing. B: always play straight through, and draw the marks where they land today, possibly in a wrong place. | **A**: what is drawn is what is played, and never half of it. | 4 (with B: skip 4, and Task 13 stays linear while the meter differs from the imported one) |
| D6 | Segno, coda, D.C., D.S., Fine | A: out of scope. B: include. | **A**: the jumps themselves are not stored, so B needs the reader, the serializer and re-imports, and the reference piece has none. | - |
| D7 | Wrong ending numbers (older saved score: "1." twice) | A: draw what is saved, follow by position. B: draw the corrected number. | **A**: the drawing stays honest about the data; playing is right either way. | 5, 9 |
| D8 | What the other row shows near a repeat | A: the page played next, so a jump back is already on screen. B: always the next written page. | **A**: with B the page you need appears only once you need it, and the cursor is missing for a moment at every jump between pages. | 12 |
| D9 | Other barline styles (double bar, final bar inside the piece), barline fermatas, segno and coda signs | A: out of scope. B: draw them too. | **A**: the PDF has none besides the final barline, and the stored styles are unreliable (m. 41). | - |
| D10 | Fingering is on and a measure has a bracket | A: the bracket goes above the fingering row, so that row of measures sits about 10-13 px lower than its neighbour. B: the bracket stays at the PDF's height and the fingering at the bracket's label moves aside or is hidden. | **A**: nothing is hidden, and moving a tall row is what the vertical fit already does. Look at it in pixels at checkpoint 1. | 6a, 6b |

## Phase 1: Draw repeat signs and endings

All tasks are test-first. Sizes: S = 1-2 files, M = 3-5 files, tests included.

### Task 1: The canvas can draw a repeat sign

- **Goal:** extend the scene contract with the three repeat line kinds and draw them as engraved. No scene emits them yet, so the app looks unchanged.
- **Files:** `GrandStaffLineKind.cs`, `canvas.js` (constants, `drawLine`, one `isBarline` helper used by `getFingeringBarlineOffsets` and `getReviewMarkFixedObstacles`), `GrandStaffSceneContractTests.cs`, `scene-contract.test.mjs`, `canvas.test.mjs`.
- **Depends on:** nothing.
- **Acceptance criteria:**
  - Ordinals are appended (9, 10, 11) and pinned on both sides.
  - Each kind draws its heavy line, thin line(s) and dots (four per side: two on each staff) with the proportions of the engraving table, derived from staff lines and staff space, so they follow a fitted (moved or shrunk) window.
  - An interior sign is centred on its boundary; a sign at a row's first or last boundary stays inside the staff's ends.
  - A fingering near a sign clears the sign's full width, not only its centre line.
- **Verification:** JavaScript tests, contract tests, full .NET suite.
- **Size:** M

### Task 2: The scene places repeat signs

- **Goal:** replace the plain barline with the right sign wherever the score has a repeat.
- **Files:** new `PianoMapper.Web/Rendering/GrandStaffBarlineSigns.cs` (pure: which sign a boundary of a window gets), `GrandStaffSceneBuilder.cs` (barline loop only), new `GrandStaffSceneBuilderBarlineTests.cs`.
- **Depends on:** Task 1.
- **Acceptance criteria:**
  - A row's first boundary shows only a forward repeat, its last boundary only a backward repeat; an interior boundary merges both measures, and backward plus forward gives `RepeatBoth`.
  - A backward repeat in the last measure replaces the final double barline; otherwise that barline is unchanged.
  - `Style`, misplaced repeats (right-forward, left-backward), fermatas and marks draw nothing new. For the reference piece the signs are exactly at the twelve barlines of the table, and m. 41 has no final barline.
  - Live staff and exercise scenes are unchanged.
- **Verification:** the new tests, including one over a small MusicXML snippet shaped like m. 36-42 of the reference piece; full suites.
- **Size:** S

### Task 3: Notes make room for a repeat sign

- **Goal:** no head, accidental, dot or fingering touches a sign, and every other measure keeps its spacing.
- **Files:** `GrandStaffSceneBuilder.cs` (`CreateNotationMeasureLayout`, `AddKeyChangeGlyphs`), `GrandStaffSceneBuilderBarlineTests.cs`, `GrandStaffSceneCacheTests.cs` (cursor alignment).
- **Depends on:** Task 2.
- **Notes:** a first head is 8.9 px right of its barline at 928 px. The sign reaches about 12-15 px into the measure and a head is 4.5 px either side of its centre, so a measure opening with a forward sign needs roughly 0.03-0.04 scene-X more. At the end of a measure the last sixteenth of five per row stands about 16 px before the barline, so it needs room too, while a quarter does not.
- **Acceptance criteria:**
  - Start: the measure after a forward sign starts its notes clear of the dots, also when it opens the row (m. 11 at five per row), starts with an accidental, or changes key (the sign first, then the new signature).
  - End: the note area shrinks only by what the last onset actually lacks; a measure whose last onset already clears the sign keeps its layout.
  - Room is capped at a share of the measure (same idea as `KeyChangeMaxMeasureFraction`): no onset order changes, and no gap falls below what Task 3's tests pin, at 1-12 measures per page.
  - Every measure without a sign has identical note X before and after this task, at every page size (asserted on a score built in code with the reference piece's structure).
  - The cursor stands on the notes of the changed measures.
- **Verification:** tests, then pixels: rows starting at m. 11, 16, 36, 41, 56 at 5 per page, plus 12 per page and 1 per page.
- **Size:** M

### Task 4: A changed meter keeps repeats only when they still fit (D5)

- **Goal:** `ScoreTiming.Apply` keeps repeats and endings when all of them fall on new barlines, otherwise drops all of them.
- **Files:** `ScoreTiming.cs`, `ScoreTimingTests.cs`.
- **Depends on:** nothing. Can run in parallel with Tasks 1-3.
- **Acceptance criteria:**
  - The existing 4/4 to 2/4 barline test still passes unchanged.
  - 4/4 to 3/4 with a repeat that lands inside a measure yields no repeat and no ending anywhere; fermatas, marks, key changes and directions still move as today.
  - A tempo-only change keeps everything.
- **Verification:** `ScoreTimingTests`, full suite.
- **Size:** S

### Task 5: Find the ending brackets of a score

- **Goal:** one tested answer to "which brackets does this score have and how do they look".
- **Files:** new `PianoMapper.Core/Music/ScoreEndingBracket.cs` (first and last measure, label, left hook, right hook), new `ScoreEndingBracketTests.cs`.
- **Depends on:** nothing.
- **Acceptance criteria:**
  - A bracket runs from a `Start` to its own `Stop` or `Discontinue`. A missing end closes it at the first of: a backward repeat, the measure before the next `Start` or forward repeat, the last measure. An orphan end draws nothing.
  - `Stop` gives a right hook; `Discontinue` and a missing end do not.
  - Labels: "1" gives "1.", "1, 2" gives "1., 2.", an empty number gives no label. The saved number is shown as it is (D7).
  - The reference piece gives 14 "1.", 15 "2.", 40 "1.", 41 "2.", 57 "1.", 58 "2.".
- **Verification:** the new tests.
- **Size:** S

### Task 6a: The scene places the ending brackets

- **Goal:** the scene carries every visible bracket at its final height, and the window fit accounts for it. The canvas ignores the new list, so the app looks unchanged except that a window needing a fit already moves. Ship it together with Task 6b.
- **Files:** new `GrandStaffEndingBracket.cs` (scene record), `GrandStaffScene.cs` and `GrandStaffStaticScoreParts.cs` (one list), `GrandStaffSceneBuilder.cs` (placement, both compose methods), `GrandStaffVerticalFit.cs` (measure and remap), tests beside them.
- **Depends on:** Tasks 2 and 5.
- **Acceptance criteria:**
  - Height: 4.2 sp above the top line, or higher when the notation or the fingering row of any spanned measure in that window needs it. Hooks and label end above that row. Fingerings do not move. Brackets that meet share one height.
  - Across a row break: the first row's part has no right hook, the next row's part starts at the opening barline without left hook or label, and only the real end has a hook. Each row's part depends only on the score and that row's window.
  - A window whose bracket fits (the six brackets with fingering off) gets no vertical fit; one that does not (with fingering on) is moved down only as far as needed, without shrinking, and the bracket is remapped with it. Only notation as tall as a C7 shrinks a window.
  - Notation tops are computed when a window has a bracket, also with fingering off; a window without brackets does no extra work.
- **Verification:** tests (fingering on and off, beam and tie above the staff, 8va guide, C7, row break at 3 per page); full suite.
- **Size:** M

### Task 6b: The canvas draws the ending brackets

- **Goal:** the 1./2. brackets above the treble staff, as in the PDF.
- **Files:** `canvas.js` (draw function, two palette entries), `canvas.test.mjs`.
- **Depends on:** Task 6a.
- **Acceptance criteria:**
  - Line, hooks and label follow the engraving table. Insets keep a 1. and a 2. bracket that meet at a repeat sign apart.
  - Label and line are readable in both palettes; the label touches no fingering, note name or note (measured with `measureText` where needed).
  - Nothing leaves the canvas at 240 px or 304 px.
- **Verification:** JavaScript tests; pixels for rows starting at m. 11, 36, 41 and 56 with fingering on and off, a bracket split over two rows (3 measures per page), and a synthetic bracket over a C7.
- **Size:** S

### Task 7: Phase 1 documentation

- **Goal:** the docs describe what is drawn, and say that playback still goes straight through.
- **Files:** `README.md` (notation list), `docs/browser-test-matrix.md` (repeat signs, brackets, row break, 12 per page, light and dark), `docs/research/musicxml-coverage.md` (repeat signs and voltas now drawn), `docs/music-basics.md`, `.agents/lessons.md` only if the user corrected something.
- **Depends on:** Tasks 1-6b.
- **Acceptance criteria:** every statement matches code and tests; the matrix rows carry the real result and date of the pixel run.
- **Verification:** `verify-readme-docs` skill.
- **Size:** S

### Checkpoint: Phase 1 (shippable)

- [x] Both suites pass; `rtk git diff --check` is clean; a Release build has no new warnings.
- [x] Side by side with the PDF, all twelve signs and six brackets are right, on both canvas sizes, light and dark, fingering on and off.
- [x] Rows without signs are pixel-identical to the build before Phase 1 (compare the window from m. 1).
- [x] Playback, practice and note checking behave exactly as before. (Full suites, and identical flattened events and schedule in 20 meter and range combinations; not checked by ear.)
- [ ] The user has looked at the result, has accepted D10 in pixels, and has confirmed D1-D3, D4 and D8 before Phase 2 starts.

Phase 1 implementation notes (2026-11-29):

- Task 3: an interior sign is centred on its boundary, so it reaches into both measures beside it, and both make room. "A measure without a sign" is one with no sign at either of its barlines: those keep every note X at 1-12 measures per page (22 of the 68 measures touch a sign somewhere).
- Task 3: the room is capped at half of the note area at the start (a third at the end). Where the room an accidental keeps would push the other notes onto one X (m. 41 and 58 at 12 per page), the measure shrinks evenly instead.
- Task 1: the dots are drawn in the color of the score's other dots, because in dark mode the barline gray was hard to see, and are never smaller than a dotted note's.
- Task 4, added after review (user decision): **Save score** stores the shown score, so a meter that drops the repeats would have deleted them from storage. `ScoreTiming.GetScoreToSave` then saves the score in its own meter, at the tempo that sounds the same.
- Task 5: `ScoreEndingBracket` has no left-hook property: a bracket that has a start always has one. Only a row's part (`GrandStaffEndingBracket`) can lack it.
- Task 6a, not met as written: with note names shown, four of the five-measure windows (from m. 11 and 36 with fingering, from m. 41 and 56 also without) have no room below to move into, so the fit shrinks the scene and the row grows taller to make up for it (staves keep their size on screen). Without note names they only move, as planned.

## Phase 2: Follow repeats and endings

### Task 8: Flatten without the quadratic lookups

- **Goal:** make the one expensive derivation cheap before the score it runs on gets longer.
- **Files:** `ScoreDerivation.cs` (`DeriveEvents`: prefix sums of measure starts, onsets computed once), `ScoreDerivationTests.cs`.
- **Depends on:** nothing.
- **Why:** measured on .NET JIT with the reference piece: `Flatten` takes 3.0 ms, and 5.4-5.7 ms on the 89-measure expansion. A throwaway version with precomputed onsets took 0.55 ms and 0.82 ms and produced the same event counts. In WASM the same call cost about 47 ms for a 74-measure score, so this more than pays for the extra measures.
- **Acceptance criteria:** identical events (pitch, onset, duration, staff, source-note instances, order) for every existing test score and the fixtures, with the public API and the per-instance memo unchanged.
- **Verification:** a test that compares against the old definition on fixtures with pickups, ties and chords; full suite.
- **Size:** S

### Task 9: `ScorePlayOrder`

- **Goal:** the written measure indexes in the order they are played, for a From/To range.
- **Files:** new `PianoMapper.Core/Music/ScorePlayOrder.cs`, new `ScorePlayOrderTests.cs`.
- **Depends on:** nothing. Decisions D3 and D7.
- **Acceptance criteria:**
  - All rules and every test vector above, including both saved scores' ending numbers.
  - D3 for ranges: 11-14, 11-15, 12-13, 13-15, 15-15, 14-16, 18-20, 18-21, 1-11 and 11-21 of the reference structure, plus invalid ranges.
  - Always terminates, never leaves the range, plays a score without repeats as 0..n-1, and respects the pass cap.
- **Verification:** the new tests (theory data from the table).
- **Size:** S

### Task 10: `ScorePerformance`

- **Goal:** the seam: played score, segments and the maps back.
- **Files:** new `PianoMapper.Core/Music/ScorePerformance.cs` (with the small segment record), new `ScorePerformanceTests.cs`.
- **Depends on:** Task 9.
- **Acceptance criteria:**
  - Built from the loaded score (for the sections), the selected score and its range; `Played` has the repeated measures with renumbered notes and rests. Its key marks are copied as they are: `Played` is never drawn, and no engine reads keys (pitches are sounding pitches).
  - `ToWrittenBeats` at run starts, inside runs, before 0 and past the end; a pickup measure (`LengthInBeats`) repeats with its own length.
  - A played note maps to the same written `ScoreNote` **instance** (reference lookup, no record hashing).
  - Tie rule 6, both directions.
  - Identity: without repeats, `Played` is the written instance and `IsLinear` is true.
- **Verification:** the new tests; `ScorePlayback.CreateSchedule(performance.Played)` on the reference structure ends at 89 x 4 beats.
- **Size:** M

### Task 11: The browser cursor understands segments

- **Goal:** `canvas.js` turns played beats into written beats.
- **Files:** `ScoreCursorPlaybackState.cs` (two parallel arrays, empty by default), `canvas.js` (`getScorePlaybackBeats` only), `canvas.test.mjs`, `Piano.razor` (`BuildScoreCursorState` passes them and `GetUpdatedScoreCursorState` compares them; empty until Task 13).
- **Depends on:** Task 10.
- **Acceptance criteria:**
  - Without segments, every existing cursor test passes unchanged.
  - With segments: at the jump the cursor goes to the target measure, on the canvas that shows it and only there; the highlight follows; a paused beat is mapped too; before beat 0 and after completion behave as today.
  - No allocation per frame, and a lookup that does not grow with the score (walk or binary search over the few runs).
- **Verification:** JavaScript tests with a mocked audio clock across a same-page jump, a jump to the other row, and an ending skip.
- **Size:** M

### Task 12: Pages turn in play order (D8)

- **Goal:** the active row shows the page being played and the other row the page played next.
- **Files:** `ScoreGrandStaffWindowPair.cs`, `ScoreGrandStaffWindowPairTests.cs`, `Piano.razor` (`UpdateScoreWindowPairFromCursor`, `GetScoreRowStatus`).
- **Depends on:** Task 10.
- **Design:** turn the played measures into a list of page visits, joining neighbours on the same page. Visit k uses the upper row when k is even; the other row shows visit k+1, or k-1 at the end. For a linear score visit k is page k, which is today's rule. Build the list once per performance and page size, not per tick.
- **Acceptance criteria:**
  - For a linear score the result equals `FromCursorBeats` at every beat, at 1-12 measures per page, pickup included.
  - Reference piece at 5 per page: while m. 21 plays, the other row shows 16-20; after the jump it is the active row and the rows do not swap content under the cursor.
  - A jump inside one page turns nothing. The two rows never show the same page.
  - The status label says "Look ahead" for a row that is played next even when its measures come earlier.
- **Verification:** unit tests; pixels in Task 13.
- **Size:** M

### Task 13: Playback follows repeats (D1)

- **Goal:** the first usable slice: Play, click, Pause/Resume, cursor, pages and highlight follow the repeats. Practice and note checking still go straight through.
- **Files:** `Piano.razor` (one `SetSelectedScore` for the five assignments, the `ScorePerformance` field, the "Play repeats" checkbox, `PlayScoreAsync`, `TickScorePlaybackAsync`, the beat conversions in `RefreshCanvasScene`), `PianoTests.cs` for any new static helper, `BrowserScorePlaybackTests.cs`.
- **Depends on:** Tasks 8, 11, 12.
- **Acceptance criteria:**
  - The checkbox appears only when the selected range repeats something, uses the same control style as "Play with click", and is disabled while playback (paused included) or practice is active. Changing it rebuilds the performance and resets the window pair.
  - Pause in a second pass and Resume continues in the second pass. Stop, Play/restart, From/To, timing changes, fingering edits, unload and view toggle behave as today.
  - The performance is rebuilt only when `selectedScore` or the setting changes, never per tick. Its `Played.Flatten` is warmed when it is built (at load), so Play hits the memo.
  - The piano roll, the active-key display and FP-10 output follow the played notes without further changes.
- **Verification:** tests; headless Firefox run of the reference piece at a fast tempo that logs the cursor's measure at every jump (the played order above), with the click on and off, plus Pause/Resume inside a second pass; the performance probes below.
- **Size:** M

### Task 13b (only if measured necessary): Create a long score's notes in slices

- **Goal:** keep the first notes audible when a score has more notes than one task can create within the 50 ms lead.
- **Files:** `audio.js` (`createScoreNotes`), the audio JavaScript tests.
- **Depends on:** Task 13's measurement.
- **Why:** `scheduleScoreAhead` reads the anchor and then creates every note in the same task. The reference piece grows from 1,368 to 1,779 events. If creating them takes longer than the lead, the first notes are late, the bug already fixed once.
- **Acceptance criteria:** the first slice (the first seconds) is created in the anchor's task, the rest in later tasks; Stop and Pause between slices leave no note scheduled; sound-source behavior is unchanged.
- **Verification:** audio tests; the press-to-sound probe.
- **Size:** S

### Checkpoint: playback works

- [ ] Both suites pass; repeats on and off both checked in the browser on the reference piece, the older saved score and a score without repeats.
- [ ] Performance probes recorded, at or below today's numbers.
- [ ] The user has listened to a repeated section and confirmed D1, D3 and D8.

### Task 14: Show one verdict per written note (D4)

- **Goal:** a pure mapping from played verdicts and expected notes to the written notes on screen.
- **Files:** `ScorePerformance.cs` (or a small class beside it), `ScorePerformanceTests.cs`.
- **Depends on:** Task 10.
- **Acceptance criteria:**
  - While running at played measure P: a written measure inside the current run shows only this run's verdicts; any other shows its latest pass before the run; future passes never show.
  - Finished: a note shows the last mistake of any pass, or Correct when all were correct.
  - Expected and held notes map to written notes; the same note expected in one pass and still held from another appears once.
  - The result uses reference equality, and for a linear performance the input dictionary itself is returned.
- **Verification:** the new tests with a two-pass section and a first/second ending.
- **Size:** S

### Task 15: Timed practice follows repeats

- **Goal:** practice counts in, runs and grades the played score.
- **Files:** `Piano.razor` (`StartPracticeAsync`, `TickPracticeAsync`, `RefreshCanvasScene`), `BrowserPracticeCoordinatorTests.cs`, `PracticeSessionTests.cs`, `GraderTests.cs` as needed.
- **Depends on:** Tasks 13 and 14.
- **Acceptance criteria:**
  - Each pass is graded on its own: a note missed in pass 1 and right in pass 2 counts as one Missed and one Correct; accuracy is over all played notes.
  - Verdict colors follow D4 during the run and after it; a finished run's cursor and pages stay at the last played page.
  - Next-key hints point to the right notes across a jump and an ending skip.
  - Abort, retry, focus loss, the `C` clear and an exercise started during practice behave as today.
  - Generated play-along exercises, which share the engine, are unchanged.
- **Verification:** tests; a mocked-MIDI run over m. 11-15 with one deliberate mistake in each pass; the tick-time probe.
- **Size:** M

### Task 16: Note checking follows repeats

- **Goal:** all three idle modes expect the notes in played order.
- **Files:** `Piano.razor` (`ResetNoteReadingSession`, the idle branch of `RefreshCanvasScene`), `NoteReadingSessionTests.cs`.
- **Depends on:** Tasks 13 and 14.
- **Acceptance criteria:**
  - Over m. 11-15: 11-14, then the highlight goes back to 11 with cleared colors, then 13 is followed by 15. The page follows.
  - Pitch and order, holds (a key held across the jump), and rhythm (one anchor, the second pass on the same beat grid) all work.
  - "Reset highlights" returns to the first played note; the wrong-note marker shows at the cursor's written position.
  - Exercises, which share the session, are unchanged.
- **Verification:** tests; a mocked-MIDI run in each mode.
- **Size:** M

### Task 17: Phase 2 documentation

- **Goal:** the docs and the glossary describe following repeats.
- **Files:** `CONTEXT.md` (Written measure, Played measure, Run, Pass, ScorePerformance), `README.md`, `docs/browser-test-matrix.md` (playback, pause, pages, practice, idle modes, ranges, the older saved score, changed meter), `docs/research/musicxml-coverage.md`, `docs/music-basics.md`, the "Playback here is linear" comment in `MusicXmlScoreReader.Barlines.cs` (now true of jumps only).
- **Depends on:** Tasks 8-16.
- **Acceptance criteria:** every statement matches code and tests; the limits are stated (no segno/coda/D.C., desktop client linear, changed meter, partial ranges); what needs the physical FP-10 is marked Pending.
- **Verification:** `verify-readme-docs` skill.
- **Size:** S

### Checkpoint: Phase 2 complete

- [ ] Both suites pass, integration tests included; Release build without new warnings; `rtk git diff --check` clean.
- [ ] The reference piece plays, practises and checks 89 measures in order; the older saved score does too.
- [ ] Repeats off, scores without repeats, generated exercises and the desktop client behave exactly as before.
- [ ] Performance probes at or below the Phase 1 build.
- [ ] Review with the user, including one listening pass on the FP-10.

## Order and parallel work

```
Phase 1:  1 -> 2 -> 3 ---------+
          2 + 5 -> 6a -> 6b ---+-> 7 -> checkpoint
          4 -------------------+

Phase 2:  8 ----------------------+
          9 -> 10 -> 11 and 12 ---+-> 13 (13b) -> checkpoint
               10 -> 14 -> 15 (after 13) -> 16 -> 17 -> checkpoint
```

Tasks 4, 5, 8 and 9 are independent and can run in parallel. Tasks 2, 3 and 6a all edit `GrandStaffSceneBuilder.cs`, Tasks 1 and 6b edit `canvas.js`, and Tasks 11-13, 15 and 16 all edit `Piano.razor`, so do each group in sequence.

## Performance

Playback start and tick work were optimized before (the `Flatten` memo, byte-array interop, scene cache). Measure with the same probes before Phase 2, after Task 13 and at the end, on the reference piece, in headless Firefox:

| Probe | Budget |
|---|---|
| Load to first render | not worse than the Phase 1 build |
| Press to first note hand-off and first sound, cold and warm, repeats on | not worse than repeats off on the Phase 1 build |
| Time to create all notes in the anchor's task, 1,779 events | well inside the 50 ms lead, else Task 13b |
| Playback tick without a page turn | no scene rebuild and no new allocation per tick besides today's |
| Practice tick near the end of the piece | not worse than today, see risk 3 |
| Page turn at a jump | no more than a page turn today |

### Measurements (2026-11-29)

Headless Firefox 161, Release builds of committed Phase 1 and the current working tree, using the corrected 68-measure MusicXML and the synth sound. Each playback figure is five runs; the browser's `performance.now()` resolution was about 1 ms. Load was measured once per build from file selection until the score title appeared and is sensitive to browser warmup.

| Probe | Phase 1 | Current, repeats on | Current, repeats off |
|---|---:|---:|---:|
| File selection to first score render | 2,078 ms | 2,013 ms | 1,718 ms (warm) |
| Play press to audio scheduling task, cold / warm | 32 / 23–24 ms | 35 / 28–31 ms | 36 / 23–27 ms |
| Creating scheduled notes in the anchor task | 8–10 ms (1,368 events) | 10–13 ms (1,779 events) | 7–8 ms (1,368 events) |
| Practice tick near the end, synthetic correct performance | 1,186–1,282 ms | 1,974 ms before grading optimization; 72–80 ms warm after | 1,221–1,261 ms before grading optimization |

The synth scheduling task stays inside the 50 ms lead; first audible sound and other sound sources were not measured. Warm playback hand-off with repeats takes about 4–8 ms more than Phase 1, so the startup budget is not fully met. Practice was measured by seeding the coordinator with the expected performed notes and advancing the test audio clock close to the end; this is not a physical MIDI run. With approval, grading now bounds its search to the onset window. The resulting repeated-practice ticks were 72–80 ms once warm, with initial ticks of 154–209 ms. A Release build, all 3,866 .NET tests including integration, and all 227 JavaScript tests passed. Playback tick allocation and page-turn costs remain unmeasured.

## Risks

| # | Risk | Impact | Mitigation |
|---|---|---|---|
| 1 | A sign needs room in a crowded measure (sixteenths, 12 per page) and the notes get squeezed | High (visible) | Task 3: only the measures with a sign, only what is missing, capped, asserted at 1-12 per page, pixel checks at 928x240. |
| 2 | Creating 1,779 notes outlasts the 50 ms lead and the first notes are late again | High | Task 13 measures it on the audio thread; Task 13b is ready. |
| 3 | Practice re-grades the whole piece every tick (expected x performed), so a 30% longer piece costs up to 1.7 times as much at the end | Medium | Probe before and after. If over budget, bound `FindNearestCandidate` to notes within the tolerance window as its own behavior-preserving change, after asking. |
| 4 | Written and played beats get mixed up in `Piano.razor` | High | Conversion only at the entry points in the blast-radius table, names say which (`playedBeats`, `writtenBeats`), and the linear identity keeps every existing test as a guard. |
| 5 | Headroom above the treble staff is tight: the top line is at scene Y 0.774 and the canvas shows up to 1.104, which is 4.5 sp | Medium | Without fingering the bracket (4.2 sp, about 1.09) just fits. With fingering it ends near 5.7 sp, so the fit moves such a row down by about 0.1 (10-13 px); the bass side has room for that in the six bracket measures. See D10. Shrinking only happens with very high notes, checked with a C7. |
| 6 | Recognition errors in repeats or endings lead to a surprising order | Medium | Structure first, numbers second; test vectors for lost, duplicated and swapped marks; the checkbox turns following off. |
| 7 | The cursor jumps in JS one tick before C# turns the page | Low | D8 A has the target page on screen already. |
| 8 | Click accents drift after a measure of irregular length | Low | Exists today for pickups (the grid counts whole measures from the anchor). Not changed here; documented. |
| 9 | Phase 1 ships and the user expects playback to repeat | Low | README and matrix say playback goes straight through until Phase 2. |

## Out of scope

Segno, coda, D.C., D.S. and Fine (D6; followed since 2026-12-27, see the [user guide](../user-guide.md#repeats-endings-and-jumps)); other barline styles and barline fermatas (D9); repeats on the desktop client; printing measure numbers; a "Pass 2 of 2" indicator; fixing the missing test fixture and the Previous/Next snap-back during note checking (both known and reported).
