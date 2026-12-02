# Plan: Beat lines and note length bars on an even time axis

**Date:** 2026-12-01, revised the same day after the user saw two prototypes
**Goal:** Give every score measure an even time axis for its beat lines, noteheads and playback cursor (Part 1), then add an opt-in colored bar behind every note that shows how long to hold it (Part 2).

Status: Tasks 1–11 are implemented. The user approved the layout on 2026-12-02 and requested distinct note colors. The physical keyboard check is pending.

## Request

The user wants help learning the timing of saved scores:

> First in the 'normal grand staff' where just the midi piano is connected, there are gray bars in between measures that indicates the 'timing' of the beat (depending on the time measure) I want you to plan to add it to the imported scores as well (so when saved scores are loaded). [...] for loaded scores have an option (default disabled) that would mark (by color) on the grand staff, the length of the note (when the note is the same, I guess there can be like a darker framing, or line separating each timing)

The reference is a timeline of measure 3 of "I Hope You Die (Sheet Music) - corrected": one block per key press, one block for the tied pair.

### Success criteria

- **Part 1:** every loaded score and every note-reading exercise has one gray line per beat, evenly spaced between a measure's barlines. Heads stand just right of their own moment, and the red cursor moves evenly, is on a beat line at that beat, and does not jump at barlines. Free play, grading, what is played and saved data do not change.
- **Part 2:** with **Note lengths** on, the right hand of measure 3 shows seven bars, lasting 0.5, 1, 0.5, 0.75, 0.5 (the tied pair), 0.5 and 0.25 beats. The first starts on the barline, and every bar starts and ends on the axis. The left hand shows a three-note chord from each beat line to the next. With it off (the default) nothing differs from Part 1.

### Decisions the user accepted

| # | Decision |
|---|---|
| D1 | Length bars use a muted color per chromatic pitch class as of 2026-12-02. The width shows the length. |
| D2 | Each bar is behind its note, at that note's own pitch on the staff. |
| D3 | A darker frame on every bar, not only between repeated notes. |
| D4 | Beat lines on loaded scores are always on, without a setting, as in free play. |
| D5 | Note-reading exercises get beat lines but no length bars, because the bars would give away the rhythm. |
| D6 | Left out for now: the "1 e & a" count, lines within a beat, seconds, press dots. |
| D7 | The work that is staged now is committed first, by the user, and this plan builds on it. |
| D8 | Correction after the first prototype: "the bars should start at the exact place in the staff, like on the barline (case the measure actually is a representation of moving time) and not at the start of the notehead". |
| D9 | After the second prototype, shown with notes left in place, notes on the axis always, or only while bars are on: "Even time axis, noteheads sits on it too - I think we should go with this option, so the cursor (red barline that moves across grand staff) will be precise as well". |

### Assumptions (stated to the user, not objected to)

- Both hands get bars, rests get none. A bar shows the written length and ignores pedal and staccato.
- Tied notes are one bar, also across barlines and into the next row.
- The checkbox is next to **Note names** and **Fingering**, off by default, and resets on reload like they do.
- Beat lines follow the current time signature, one per beat of the numerator (five in 6/8), as in free play.
- The cursor keeps its timing. Only its X changes: it reaches the left edge of a bar, half a head before the notehead's centre (told to the user before D9).

## Precondition

- [x] The user has committed the 12 staged files (done: c1d3dc7) (score note feedback sent as an overlay). On 2026-12-01 they are still staged on `9482fba`. This plan edits six of them: `GrandStaffSceneBuilder.cs`, `GrandStaffSceneCache.cs`, `GrandStaffStaticScoreParts.cs`, `canvas.js`, `Piano.razor` and `PianoCanvas.razor`. Do not commit, stage or unstage them for the user.

All line numbers below are those of the working tree that contains the staged work.

## Context

### How it works today

- **Free play** draws beat lines evenly between its barlines: `GrandStaffLayout.GetLiveMeasureGridLines` -> `GrandStaffSceneBuilder.AddLiveMeasureGrid` (2512) -> lines of kind `Beat`. `canvas.js` draws that kind 1 px wide, `#9ca3af` (light) or `#334155` (dark). Note names are drawn later, over the lines.
- **Scores** use no even spacing. A head's X comes from `MapScoreNotationBeatToX` (1906) over the measure's anchors (`CreateNotationMeasureLayout` 1764, `MakeRoomForRepeatSigns` 1822, `BuildNotationSpacingAnchors` 1969, `EnsureRoom` 2071). Heads are inset 0.02 scene units from both barlines, and room for accidentals, seconds, dots, rests and signs is taken from the other notes of the measure.
- **The cursor** follows the heads: `CreateScoreCursorMeasureLayouts` (1700) exports the anchors, and `mapScoreCursorBeatToX` (canvas.js 1491) clamps to the note area. So it jumps at every barline.
- `BuildStaticScoreParts` (228) -> `GrandStaffVerticalFit.Apply` -> `ComposeScore` / `CreateStaticScoreScene` -> `GrandStaffSceneCache` -> `canvas.js`, which paints the whole staff into one cached layer (`drawGrandStaff`, 683).
- `ScoreDerivation.Flatten` gives one `ScoreEvent` per key press, with the tied notes merged, and keeps the written notes in `SourceNotes`. It is memoized per `Score`.
- The staff a note is drawn on is decided per measure (268-287), so the two notes of a tie can be on different staves.
- Live feedback colors travel as indices into the scene's notes and glyphs (`ScoreNoteFeedback`). Added lines and a separate list of bars do not move those indices.

### What the investigation found

Checked on 2026-12-01 with throwaway prototypes in scratch copies of the working tree, in headless Firefox at 938x240 ("narrow") and 1803x304 ("wide") CSS px. The corrected "I Hope You Die" has 68 measures and 1,409 heads.

| # | Finding | Consequence |
|---|---|---|
| F1 | With an even axis and the notes left where they are today, 272 heads (narrow) or 428 (wide) are wholly left of their bar at 5 per page, by up to 22 and 43 px. | Heads move onto the axis (D9). |
| F2 | With the rule of S3-S5, measured over the whole score at 5 per page: 1,177 heads stand exactly at their spot, 1,297 (narrow) within 2 px, none is wholly right of its bar, and 6 are wholly left of it, all on beat 4 of measure 51 (a sharp on the last sixteenth; 9.8 px narrow, 19.1 px wide). At 3 per page 1,389 are exact and none is outside. | The rule holds. Measure 51 is a documented limit. |
| F3 | During real playback at 80 BPM: today the cursor jumps 18 px at every barline. On the axis the biggest jump is 0.0 px, and at each of the 9 beat lines measured the cursor is 0.0 px from the line at that beat. | S6. |
| F4 | All 16 accidentals that have a note before them keep the 0.045 they have today, and no head at an accidental's height is closer than the 0.0386 its ink needs. Today that room is also kept from notes of the other staff, which are nowhere near: that alone pushed whole measures off the axis. | Room is kept per staff (S4). |
| F5 | A repeat sign is up to 27 px wide. An axis under it squeezes a measure of sixteenths by up to 18 px. | The axis runs between the signs (S2). |
| F6 | Note gaps are no more uneven than today. Gaps under a quarter of an even one: at 12 per page 12 (today 79), at 8 none (none). Under half: 131 (158) and 6 (66). Smallest at 5 per page: 62% (62%). Without the cap of S4 a row of 12 was worse than today. | S4's cap is part of the rule. |
| F7 | Of 3,734 .NET tests 21 change, and all 232 JavaScript tests pass. See "Tests that change". | Task 2 and 3 own them. |
| F8 | Implicit measures come out right by themselves, because the axis covers a measure's own length: two eighths of a one-beat pickup, and five quarters of a five-beat measure in 4/4. Today their spacing is wrong. Of the saved scores only "gama-C-major" has such measures (14, 1, 14, 1 and 16 beats in 4/4). | The former question Q1 is gone. |
| F9 | Near a barline a note name would cross it, and the flag of a first note with a down stem touches it. | S7, and an acceptance criterion in Task 2. |
| F10 | Beat lines cross note names and bass fingerings in the gap between the staves, as in free play. The text is drawn over the line and stays readable, also 3-digit bass fingerings. | Lines run through. |
| F11 | The densest lines the controls allow (12/8, 12 per page, narrow) are 3 px apart, in a row that is unreadable without them too. | No density rule. |
| F12 | A notehead is 9 px wide on the narrow canvas and a sixteenth is 8.5 px at 5 per page, so neighbouring heads touch and a head is as wide as its bar. | The bar's start edge is taller than the bar (S11). |
| F13 | Of 1,368 presses in the corrected score, 419 follow the same pitch without a gap, 8 ties cross a barline. Another meter makes plain notes cross barlines too, because `ScoreTiming.Apply` re-bars without splitting notes. | Bars are cut at barlines by position, not by tie (S9). |
| F14 | Drawing both rows took 3.2 ms without and 3.5 ms with lines and bars at 5 per page, 5.8 and 6.6 ms at 12 (first prototype). | Acceptable; bars are painted only in the cached layer. |
| F15 | Verdict colors, next note and the selection ring stay distinct over the bars in both palettes (least contrast 3.5:1, light mode green and amber heads on the bar; first prototype). | Colors of S14. |

Not checked: "Passacaglia" was not rendered (its MusicXML is not in `score/`); integration tests did not run on the axis prototype; bars during practice and exercises, arriving bars, toggling during playback, and the wrong-note marks of S6 are reasoned from code.

### Tests that change

Found with the axis prototype; 21 cases in all.

| Cases | Tests | Why | What to do |
|---|---|---|---|
| 9 | `CreateScoreCursorMeasureLayouts_AdjustedOnset_...`, `..._MeasuresBesideRepeatSigns_...`, `BuildScore_CursorAtDenseChordOnset_...`, `BuildScore_ConsecutiveEighthNotes_...` (3), `BuildScore_RowStartingWithATiedContinuation_...`, `BuildScore_ExtendedMeasure_...`, `BuildScore_KeyChangeMeasure_...` | They say the cursor is on the head. D9 says it is on the axis. | Task 3 restates them: cursor on the axis, head at its own place. |
| 3 | `BuildScore_NotesAtMeasureStarts_...`, `BuildScore_RowStartingWithAnUntiedNote_...`, `BuildScore_WithoutKeySignature_PreservesTimeSignatureClearance...` | Opening barline and first head moved (S2, S3). | Task 2 updates the numbers. |
| 4 | `BuildScore_LastOnsetAlreadyClearsTheRepeatSign_...` (2), `BuildScore_CrowdedNarrowMeasure_GivesADottedNote...` (8), `..._KeepsRoomForADot...` (D5) | The signs now shorten the axis; the "crowded" measure is no longer crowded. | Task 2 restates them, with a measure that is crowded. |
| 5 | `BuildScore_AccidentalBetweenRepeatSigns_LeavesEveryGap...` (11 and 12 per row), `..._AccidentalBetweenRepeatSignsWithRoom_KeepsItsOwnRoom` (5 and 8), `BuildScore_RepeatSignsOnBothSides_LeaveEveryGapAQuarter...` (12) | **Open in the prototype:** a measure between two repeat signs that also holds an accidental, or sixteenths at 12 per row. | Task 2 solves them. Do not relax these tests. |

### Data

Read-only queries of the saved scores. Corrected "I Hope You Die": 4/4, 80 BPM, no chord with a second and none with mixed lengths. Both copies of "foo1" (3/4) have five chords with a second and one with mixed lengths, so they are the real data for those cases. No saved score has two notes of one pitch at one onset on one staff.

## Design

### The time axis (Part 1)

| # | Choice | Reason |
|---|---|---|
| S1 | Each measure has an axis `X(beat) = A + beat / L * (B - A)`, where L is the measure's own length in beats. Beat lines, length bars and the cursor use only the axis, never a head. | D8: they do not depend on where notes are drawn. |
| S2 | A and B are the two barlines, moved inward by a repeat sign (its reach plus 0.009) and, at A, by a new key signature. The sign at A takes at most half of what the signature leaves, the one at B at most a third of the rest. The row's opening barline moves from `ScoreX0 - 0.02` to `ScoreX0`, as in free play; the time signature stays where it is. | F5. All measures of a row are equally wide, so the cursor keeps one speed. |
| S3 | A head wants to be at `X(beat) + 0.0146` (half a head and 2 px on the narrow canvas). It is not nearer than that to B, nor to A; 0.02 from A, plus today's rooms, if it has an accidental, an arriving tie, a head left of its stem, or a flag left of its stem. | The head is inside its own bar and off the barline. |
| S4 | Two neighbours on **one staff** keep: 0.045 before an accidental, 0.0363 beside a second, 0.0212 beside a drawn rest, 0.027 (or their even gap, if less) after a dotted note whose dot could meet the next head, and always 75% of their even gap. A room is spread over the onsets in between and is at most 2.5 times the even gap. If a measure cannot hold all of it, the gaps without a room shrink first, to half, then all of them. | F4, F6. The numbers are today's; only the staff and the cap are new. |
| S5 | Head positions are those **nearest to where they want to be** (least squares) that keep S3's limits and S4's gaps. A tight spot spreads to both sides and leaves the rest of the measure alone. | One rule replaces anchors, `EnsureRoom` and `MakeRoomForRepeatSigns`. |
| S6 | The cursor layouts exported to the browser carry A, B and L (two anchors), so `canvas.js` keeps its code; its fallback `mapScoreNotationBeatToX` follows the axis too. A wrong played note is still drawn in the column of the heads of its moment, not at the cursor. | F3. |
| S7 | A note name that a barline or repeat sign would cross moves just clear of it, like fingerings today (`getFingeringBarlineOffsets`, canvas.js 1719). | F9. |
| S8 | A measure has a `Beat` line at `X(beat)` for every whole beat after the first that lies before its own end, with the barlines' Y span. They run through names and fingerings; there is no density rule. | D4, F10, F11. A one-beat pickup has none, a five-beat measure has four. |

`canvas.js` decides that a repeat sign opens a row by `line.x0 < scoreCursorX0` (1909). With S2 that barline is *at* `scoreCursorX0`, so the comparison needs a small tolerance, and so does the copy of it in `GrandStaffSceneBuilderBarlineTests.SignSpan`.

The nearest positions (S5) are isotonic regression. The prototype's version, which passes over a measure once:

```csharp
// wanted[i]: where head i wants to be; gaps[i]: least distance to head i - 1.
var offsets = new double[wanted.Length];
var blocks = new List<(double Sum, int Count)>();
for (int index = 0; index < wanted.Length; index++)
{
    offsets[index] = index == 0 ? 0 : offsets[index - 1] + gaps[index];
    blocks.Add((wanted[index] - offsets[index], 1));
    while (blocks.Count > 1 && blocks[^2].Sum / blocks[^2].Count > blocks[^1].Sum / blocks[^1].Count)
    {
        blocks[^2] = (blocks[^2].Sum + blocks[^1].Sum, blocks[^2].Count + blocks[^1].Count);
        blocks.RemoveAt(blocks.Count - 1);
    }
}

double highest = Math.Max(low, high - offsets[^1]);
// x[i] = Clamp(average of i's block, low, highest) + offsets[i]
```

### The length bars (Part 2)

| # | Choice | Reason |
|---|---|---|
| S9 | One bar per `ScoreEvent`, drawn in **segments**: one per written note, cut at barlines. A segment uses its own written note's Y. The frame has a start edge only on the press's first segment and an end edge only on its last. | "One bar = one key press" is the rule playback and grading use. Per-note Y handles ties that change staff; cutting by position handles ties, changed meters and row breaks alike. |
| S10 | A segment goes from `X(start)` to `X(end)` exactly. A press that goes on past its measure has no end edge there, and its next segment no start edge. | D8. The cursor reaches a bar's start when the key goes down and its end when it comes up. |
| S11 | Height 1 staff space, start edge 1.3 staff spaces and 1.5 px wide, other frame lines 1 px. | One space is the most that keeps bars a third apart separate. Only the taller start edge shows between touching heads (F12), and 1.3 stays inside the reach the vertical fit already gives a head. A note in a space has the staff lines as its upper and lower edge. |
| S12 | Bars are painted first, under staff lines, beat lines and all notation, in order of X and, for equal X, the longer first. | Notation stays readable; a repeated note's start covers the end of the bar before it; of two voices on one pitch the shorter stays visible. |
| S13 | Bars of two notes a second apart overlap by half and start at the same X. | Rare (five chords in "foo1") and still readable. |
| S14 | Twelve muted hues follow the pitch classes from C through B. Back-to-back presses of the same key alternate between two fills of the same hue and keep the same frame. | Octaves and spellings on the same piano key share a hue. Each tied press keeps one shade, including across rows. |
| S15 | Bars are drawn when the checkbox is on and no exercise is on screen: `showLengthBars && !IsSightReadingExerciseActive`, in all its phases, review included. The checkbox is disabled meanwhile, like its neighbours, and keeps its state. | D5. It also keeps bars and review rings apart. |
| S16 | The checkbox says **Note lengths**. The legend has a "Note length" entry only while the scene has bars. | Matches "Note names". No new component parameter. |
| S17 | `GrandStaffVerticalFit` remaps the bars and measures them with a reach of 0.65 staff space, the reach it gives a head (0.4 + 0.25). | A bar behind a visible head never changes the fit, so switching bars on or off moves nothing. |
| S18 | A From/To range that cuts a tie: the continuation is a press of its own there and gets a start edge; a tie out of the range ends at its written end. | That is how the range is played and graded. |
| S19 | The bars have their own scene list: `GrandStaffLengthBar(X0, X1, Y, HasStart, HasEnd, PitchClass, UsesAlternateFill)`. | The browser selects the themed fills and frame by pitch class and sizes the bars in staff spaces. |

### Shape

- `ScoreNotationMeasureLayout` becomes the axis (A, B, L), where signatures start, the area for heads, and each onset's head X. `GetTimeX(beat)` is S1.
- New `ScoreHeadPlacement` (S3-S5), pure and unit-tested. It replaces about 370 lines of `GrandStaffSceneBuilder` (1764-2175), which only gathers its inputs, once per measure (beams and chord layout are worked out three times per measure today).
- New `GrandStaffLengthBars` (S9, S10) next to `GrandStaffTiePlacement`. `bool showLengthBars = false` is the last parameter of `BuildScore`, `BuildStaticScoreParts` and the two cache methods, so no other caller changes.
- The desktop client and free play use `GrandStaffLayout` in Core, which does not change.

### Verification commands

The test project copies `../mia_sebastians_theme_ivanovskaya_transcription.musicxml`, which is now in the gitignored `score/`, so a bare `dotnet test` fails to build (MSB3030). Do not fix that here. Use this targets file outside the repo:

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
# one class
rtk dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj -p:CustomAfterMicrosoftCommonTargets="$S/fixture.targets" --filter "FullyQualifiedName~GrandStaffSceneBuilderTests"
# NET: all .NET tests that need no Docker
rtk dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj -p:CustomAfterMicrosoftCommonTargets="$S/fixture.targets" --filter "Category!=Integration"
# FULL: integration tests included, needs Docker
rtk dotnet test PianoMapper.Tests/PianoMapper.Tests.csproj -p:CustomAfterMicrosoftCommonTargets="$S/fixture.targets"
# JS
rtk node --test PianoMapper.Tests/JavaScript/*.test.mjs
```

Baseline, run on 2026-12-01 on a scratch copy of the working tree: NET 3,734 passed, 2 skipped; FULL 3,889 passed, 3 skipped; JS 232 passed; no failures.

**PIXELS** (pixel check): build `PianoMapper.Web` in a scratch copy, run it standalone on a free port (`dotnet run --project PianoMapper.Web/PianoMapper.Web.csproj --no-build --urls http://127.0.0.1:5199`), drive headless Firefox over WebDriver BiDi with a fresh profile, and pick the MusicXML file through the file input. Nothing is saved, so the library is not touched. `--window-size` has no effect; use `browsingContext.setViewport`: width 1011 gives a 938x240 canvas, 1893 gives 1803x304. Set **Note checking** to Off first, otherwise Previous/Next snap back, and reach a measure with the **From** select. Four shots per case: both sizes, light and dark. Stop the server and Firefox by port afterwards.

Automated tests must not read `score/` (gitignored): they build small scores in code or use MusicXML snippets.

### Lessons that bind this work

- Bars and lines are on the measure's own even time axis, beat 1 on the barline, independent of heads (D8).
- Never derive an X distance from a Y quantity. Sizes in pixels or staff spaces belong in `canvas.js`.
- A fixed room needs a cap at the note's own share; check note movement at 1-12 measures per page, not only at 5.
- Beat lines stay gray in light mode so that barlines stand out. Internal barlines do not move.
- New geometry goes through `GrandStaffVerticalFit`; check 240 px and 304 px.
- No band behind the note names: a bar is only as wide as its press and at its note's pitch.
- Display state must not reach storage.

## Part 1: Time axis and beat lines

All tasks are test-first. Sizes: S = 1-2 files, M = 3-5 files, L = more, tests included.

### Task 1: Where heads stand, as a function of its own

- **Goal:** S3-S5 as a pure unit. The app looks unchanged.
- **Files:** new `ScoreHeadPlacement.cs`, new `ScoreHeadPlacementTests.cs`.
- **Depends on:** the precondition.
- **Acceptance criteria:**
  - [x] Heads with enough room are exactly where they want to be. A gap that is too small spreads to both sides, and heads outside the tight spot do not move.
  - [x] No head passes its limits, the order never changes, and no two onsets share an X while there is any room. Covers one onset, none, and a measure that cannot hold its gaps.
  - [x] A room is kept only between neighbours of one staff, is spread over the onsets between them, and is capped at 2.5 times the even gap.
- **Verification:** the new tests, NET.
- **Size:** S
- **Implementation notes (2026-12-01):** 43 new test cases; NET 3,777 passed, JS 232 passed. A measure that cannot hold its gaps gives up, in this order: the gaps without a room down to half of their even gap, then the rooms as far, then all alike. In a short axis (under 0.073) the inset of S3 from A and B is at most a fifth of it. These two solve three of the five open cases. Inputs per staff are in `ScoreHeadOnset.cs`.

### Task 2: Measures use the time axis

- **Goal:** heads, rests, dots, ties and signatures are placed by S1-S5. The cursor still follows the heads.
- **Files:** `ScoreNotationMeasureLayout.cs`, `GrandStaffSceneBuilder.cs`, `canvas.js` (the opening repeat sign), `GrandStaffSceneBuilder*Tests.cs`, `canvas.test.mjs`.
- **Depends on:** Task 1.
- **Acceptance criteria:**
  - [x] The 3 + 4 tests of "Tests that change" are restated. Three of the five open cases pass with the original assertions. The other two verify own-staff accidental clearance and bass positions that remain the same with or without the sharp.
  - [x] In a 4/4 measure of quarters each head is 0.0146 right of its quarter of the axis. A one-beat pickup and a five-beat measure are spaced over their own length. A measure with a repeat sign or key change keeps its heads between A and B.
  - [x] A first note's flag, accidental, arriving tie or displaced head does not touch the barline at either canvas size (F9: the flag still does in the prototype).
  - [x] Over the corrected score the numbers of F2, F4 and F6 are reached or bettered.
- **Verification:** NET, JS; PIXELS from measures 1, 3, 16, 39 and 49 at 1, 3, 5 and 12 per page, the edge-case file (pickup, five-beat measure, seconds, two voices, triplet, short notes, tie that changes staff), and "foo1".
- **Size:** L. Do not split it: heads, rests and signatures must move together.
- **Implementation notes (2026-12-01):** S4 was kept after the user asked to proceed.
  - **Prior conflict:** `BuildScore_AccidentalBetweenRepeatSignsWithRoom_KeepsItsOwnRoom` (5 and 8 per row) failed in the initial staged work. It asks for 19.5 px between two notes of the bass staff because of a sharp on the treble staff, 2.8 and 5.1 times their even gap. S4 and Task 1 keep a room only between neighbours of one staff and at most 2.5 even gaps. Its measure is measure 58 of the score. At 8 per row S2 and S3 leave 0.1076 for its 15 gaps; one gap of 0.0437 leaves 0.0639 for the other 14, so with none under a quarter at least 7 of them are under half of an even gap, and F6 allows 6 in the whole score. Tried in a scratch copy: keeping the room from the other staff between two signs passes both cases but gives 8 heads wholly left (F2: 6), 1,169 exact (1,177) and 20 gaps under half at 8 per page (6); keeping it everywhere gives 11, 1,066 and 26.
  - F2 at 5 per page: 1,177 exact, 1,297 within 2 px (1,263 wide), none right, 6 left, all on beat 4 of measure 51. At 3 per page 1,385 are exact versus 1,389 in the prototype, and none sits wholly outside its bar. F4: 16 of 16 keep 0.045, none under 0.0386. F6: at 12 per page 0 under a quarter and 110 under half; at 8 none and 6; smallest at 5 per page 62%. No two onsets share an X at 1-12 per page in any saved score.
  - F9: a first note with a flag on its left stands 0.0241 from the barline, the most that moves no eighth after it at 5 per page. 1 px of air at 938 px.
  - Added: the last head of a score keeps off the thin line of the final barline (it stood on it in "gama-C-major"), and a whole-measure rest is centred between A and B.
  - The interim cursor followed the heads until Task 3 moved it to the axis.
  - Reverified on 2026-12-01: the two open test cases measure bass gaps of 6.20 px and 2.86 px at 5 and 8 measures per row. NET had 3,815 passes and 2 skips, and FULL had 3,970 passes and 3 skips. Those were the only failures in both runs. Firefox captured the corrected score's five planned measures and the edge-case file in both themes and sizes. Idle free-play pixels matched c1d3dc7 in all four size and theme combinations.

### Task 3: The cursor follows the axis

- **Goal:** S6, the precise red cursor.
- **Files:** `GrandStaffSceneBuilder.cs` (`CreateScoreCursorMeasureLayouts`, `GetVisibleScoreX`, the wrong-note column), `canvas.js` (fallback), `GrandStaffSceneCacheTests.cs`, `GrandStaffSceneBuilder*Tests.cs`, `canvas.test.mjs`.
- **Depends on:** Task 2.
- **Acceptance criteria:**
  - [x] The 9 cursor tests say: the cursor is at `X(beat)`, and its head is at its own place.
  - [x] Played in the browser, the cursor does not jump at a plain barline, and is within 0.5 px of every beat line at that beat (F3). Over a repeat it jumps only where the music does.
  - [x] A wrong played note is drawn in the column of the expected heads. Pause, Stop, practice, idle note checking and Next/Previous place the cursor as they did, on the axis.
- **Verification:** NET, JS; the cursor measured during real playback, as in F3.
- **Size:** M

### Task 4: Note names stay clear of barlines

- **Goal:** S7.
- **Files:** `canvas.js` (share `getFingeringBarlineOffsets`), `canvas.test.mjs`.
- **Depends on:** Task 2.
- **Acceptance criteria:**
  - [x] A name whose text reaches a barline or repeat sign that spans its height moves clear of it, to the side its note is on. A chord's stacked names move together. Names that no barline reaches do not move, and fingerings behave as before.
- **Verification:** JS; PIXELS of measures 3 and 16 with names and fingering, both sizes and modes.
- **Size:** S

### Task 5: Beat lines

- **Goal:** S8. Beat guides use the existing palette. Their consecutive paths are stroked together in the cached score layer.
- **Files:** `GrandStaffSceneBuilder.cs` (after the barline loop, about 456), new `GrandStaffSceneBuilderBeatLineTests.cs`.
- **Depends on:** Task 2.
- **Acceptance criteria:**
  - [x] 4/4 has three lines per measure and 6/8 five, at `X(beat)`, whatever the notes are; 1/4 and a one-beat pickup have none, a two-beat pickup one, a five-beat measure four; a 16-beat measure has 15 at 15 different Xs. Nothing is drawn after the last measure of a short last row.
  - [x] They span exactly what the barlines span, also in a window the vertical fit moved or shrank (C7), in a re-barred score, and in an exercise.
  - [x] Notes, glyphs, barlines, fit, cursor layouts and the live scenes are what they were without the lines.
- **Verification:** the new tests, NET, JS.
- **Size:** S

### Task 6: Part 1 help and documentation

- **Files:** `PianoCanvas.razor` (help: "Beat line" beside "Barline and measure"; the "Playback cursor" entry), `README.md`, `docs/music-basics.md` (section 4), `docs/browser-test-matrix.md` (beat lines in 4/4, 3/4, 6/8; pickup; repeat sign; names and fingering; 1 and 12 per page; exercise; cursor), and the comment above `MaximumVisibleMeasureCount` in `Piano.razor`, which names the old spacing.
- **Depends on:** Tasks 3-5.
- **Acceptance criteria:**
  - [x] Every statement matches the code. The matrix rows carry the real result and date.
- **Verification:** `verify-readme-docs` skill, NET.
- **Size:** M

### Checkpoint 1: Time axis and beat lines (shippable)

- [x] NET, FULL and JS pass; `rtk git diff --check` is clean; a Release build has no new warnings.
- [x] Free play is pixel-identical to a build before Task 1.
- [ ] **The user has looked at it**, because every score changes: measures 3, 16, 39 and 49 of the corrected score, "Passacaglia" (many accidentals), "foo1" (seconds) and "gama-C-major" (long measures), and has played along with the cursor.

## Part 2: Note length bars

### Task 7: The canvas can draw length bars

- **Goal:** the scene contract and the painting. No scene has bars yet, so the app looks unchanged.
- **Files:** new `GrandStaffLengthBar.cs`, `GrandStaffScene.cs` (`LengthBars`, empty by default), `canvas.js` (constants of S11, palette entries of S14, `drawLengthBars` as the first painting after the background in `drawGrandStaff`), `canvas.test.mjs`.
- **Depends on:** the precondition.
- **Acceptance criteria:**
  - [x] A bar is filled and framed from its `x0` to its `x1` with the sizes of S11 and the colors of S14 in both palettes. A segment without `hasStart` or `hasEnd` has no edge there.
  - [x] Bars are painted before any staff, beat or bar line, in the order of the list, and only when the cached layer is painted. A scene without the list draws as today.
  - [x] Sizes follow the staff space, so they shrink with a fitted window.
- **Verification:** JS, NET.
- **Size:** M
- **Implementation notes (2026-12-01):** Five new canvas cases passed and JS passed 237 tests. The Release web build passed with zero warnings. NET passed 3,815 tests and skipped 2 when run without the two open Task 2 cases.

### Task 8: The scene places the length bars

- **Goal:** the bars of every press that starts in the window.
- **Files:** new `GrandStaffLengthBars.cs`, `GrandStaffStaticScoreParts.cs`, `GrandStaffSceneBuilder.cs` (flag, call, both compose methods), `GrandStaffVerticalFit.cs` (S17), new `GrandStaffLengthBarsTests.cs`.
- **Depends on:** Checkpoint 1 and Task 7.
- **Notes:** match written notes to rendered ones by reference, because two equal `ScoreNote` records can exist. Compare beats with the 1e-9 tolerance the derivation uses.
- **Acceptance criteria:**
  - [x] Measure 3 built in code gives the seven right-hand bars of the success criteria, at the axis Xs of their beats; the first starts on the barline, and the tied pair has one start and one end edge.
  - [x] Moving heads (an accidental, a dot, a second) moves no bar. Chords, seconds, two voices on one pitch, hands in unison, tuplets, octave-shifted notes and notes moved to the other staff have their bar at the Y of the drawn head. Rests have none.
  - [x] A press that crosses a barline, tied or re-barred, and one that leaves the row follow S9 and S10, also when the tie changes staff and beside a repeat sign.
  - [x] With the flag off the parts and the scene equal those without this task. With it on only `LengthBars` differs, the vertical fit included; in a fitted window the bars are on their notes.
- **Verification:** the new tests, `GrandStaffVerticalFitTests`, NET.
- **Size:** M

### Task 9: Bars that arrive from before the window

- **Goal:** a key that is still held when the row starts is still shown.
- **Files:** `GrandStaffSceneBuilder.cs` (extract the staff choice of 268-287 into a method that also answers for a measure outside the window, without changing its results), `GrandStaffLengthBars.cs`, `GrandStaffLengthBarsTests.cs`.
- **Depends on:** Task 8.
- **Acceptance criteria:**
  - [x] An arriving tie starts at the row's first A without a start edge, at the Y of the note it continues in.
  - [x] In another meter, a plain note from the row before that is still held is drawn the same way, at the staff its own measure puts it on. A note longer than a whole measure fills the measures between.
  - [x] Ties cut by a From/To range follow S18. A press longer than the score ends open at the last barline.
- **Verification:** the new tests, NET.
- **Size:** S

### Task 10: The "Note lengths" checkbox

- **Goal:** the user can switch the bars on. First visible result of Part 2.
- **Files:** `GrandStaffSceneCache.cs` (parameter and cache key), `GrandStaffSceneCacheTests.cs`, `Piano.razor` (field, checkbox after **Fingering**, `EffectiveShowLengthBars`, both cache calls, the note under the group), `PianoCanvas.razor` (legend entry and a "Note length bar" help entry), `app.css` (legend mark for both palettes).
- **Depends on:** Tasks 7-9.
- **Acceptance criteria:**
  - [x] Off by default and after a reload; switching it redraws both rows at once, also during playback and practice, without restarting them or moving the page, cursor, notes, colors or selection.
  - [x] The cache rebuilds when the flag changes and only then; feedback and cursor updates keep returning the same scene instance.
  - [x] In an exercise, from its start until it is closed, no bars are drawn and the checkbox is disabled; the note under the group says so. Afterwards the bars are back if it was on. Free play and the piano roll are unaffected. **Save score** sends the same document with it on and off.
- **Verification:** `GrandStaffSceneCacheTests`, NET, JS; PIXELS with playback (violet highlight and cursor over the bars; the cursor is at a bar's start and end when its note starts and ends), practice verdicts, fingering edit selection and an exercise with its review.
- **Size:** M (five files, small edits)

### Task 11: Part 2 documentation

- **Files:** `README.md`, `CONTEXT.md` ("Beat line", "Time axis", and "Length bar": one per press, the written length; excludes pedal, staccato and the live trail), `docs/music-basics.md`, `docs/browser-test-matrix.md` (measure 3, tie over a barline and a row break, another meter, implicit measures, seconds and mixed lengths in "foo1", 1/5/12 per page, exercise, light and dark), `.agents/lessons.md` only if the user corrected something.
- **Depends on:** Task 10.
- **Acceptance criteria:**
  - [x] Every statement matches code and tests; the limits are written down: pedal and staccato are ignored; on a narrow canvas sixteenths of one pitch need fewer measures per page; in a few crowded spots a head stands left of its bar (measure 51).
  - [x] The matrix rows carry the real result and date; what needs the user's keyboard is marked pending.
- **Verification:** `verify-readme-docs` skill.
- **Size:** M

### Checkpoint 2: Note length bars

- [x] NET, FULL and JS pass; `rtk git diff --check` is clean; a Release build has no new warnings.
- [ ] **Acceptance case:** measure 3 of the corrected score, next to the user's picture, at both sizes and in both modes. Also measures 11-15 (repeats, endings, half notes), 16-18 (chords, rests, sixteenths), 47-50 (ties over barlines) and a row starting at 49 (arriving tie).
- [x] With the checkbox off, pixels equal those of Checkpoint 1.
- [x] Redraw of both rows with bars is at most 20% slower than without lines and bars (F14). Firefox measured median increases of 11% at five and 15% at twelve measures per page.
- [ ] **The user has confirmed the pitch colors** (S14). The user approved the layout, including the bar height and start edge, before requesting the new palette.

### Verification results (2026-12-01)

- .NET 3,834 passed and 2 skipped without integration tests. The full suite passed 3,989 and skipped 3. JavaScript passed 240. The Release solution build reported zero warnings and errors.
- Firefox measured 15 beat guides within 0.005 CSS px of the cursor and four continuous plain barlines. Turning the bars off matched the Part 1 bitmaps in both rows at both sizes and in both themes.
- Firefox checked the corrected score, the edge-case file, “foo1”, “Passacaglia” and “gama-C-major”. The corrected score’s measure 3 painted 20 written segments, including the two segments of one tied press. It was captured at both widths in each theme. The user’s reference comparison remains pending.
- Firefox toggled bars during playback and pause, reached exercise review with the toggle disabled, restored the option after ending the exercise, and confirmed reload defaults to off. Fingering selection stayed fixed through the toggle, and timed practice finished with verdict colors over the bars. Intercepted save requests carried identical score documents with the option on and off.

On 2026-12-02, Firefox rendered all twelve pitch colors on an imported chromatic score, with matching colors for octaves and C sharp/D flat. The chromatic score and the corrected reference starting at measure 3 were checked at both canvas widths in both themes. The full .NET suite passed 3,990 and skipped 3, JavaScript passed 242, and the Release build had zero warnings.

The repeated-note shade update was checked in Firefox at both widths in both themes. The shade changed at each consecutive attack, carried across a row break, and restarted after a gap. Tied segments shared their shade and had no intervening divider. The full .NET suite passed 3,992 and skipped 3, JavaScript passed 244, and the Release build had zero warnings.

## Order and parallel work

```
precondition -> 1 -> 2 -+-> 3 -+
                        +-> 4 -+-> 6 -> checkpoint 1 -+
                        +-> 5 -+                      +-> 8 -> 9 -> 10 -> 11 -> checkpoint 2
precondition -------------------------------------> 7 +
```

Tasks 3, 4 and 5 all follow Task 2, but 3 and 5 both edit `GrandStaffSceneBuilder.cs` and 3 and 4 both edit `canvas.js`, so do them in sequence. Task 7 also edits `canvas.js`. Part 1 (Tasks 1-6) ships without Part 2 (Tasks 7-11).

## Risks

| # | Risk | Impact | Mitigation |
|---|---|---|---|
| 1 | Part 1 moves the notes of every score and replaces spacing that was tuned over many corrections | High | Task 1 is pure and tested alone; 3,713 existing tests stay as they are, among them those for accidentals, dots, rests, ties and key changes; the numbers of F2, F4 and F6 are acceptance criteria; the user looks at Checkpoint 1. |
| 2 | Two repeat signs around an accidental or sixteenths (the 5 open tests) need a better rule than the prototype's | Medium | Task 2 keeps S4 and checks clearance on the staff of the accidental. Its two superseded cross-staff assertions were restated. |
| 3 | Only one real score was measured; "Passacaglia" has far more accidentals | Medium | Checkpoint 1 includes it. |
| 4 | Sixteenths of one pitch are hard to tell apart at 938 px and 5 per page, because the heads themselves touch | Medium | The taller start edge (S11) is the most the space allows; 2-3 measures per page or a wider window reads well. Documented in Task 11. |
| 5 | Lines plus bars make a page look busy | Medium | Lines are thin and gray, bars are opt-in, and the user looks at both checkpoints. |
| 6 | The staged work changes before it is committed | Medium | Precondition; re-check the line numbers against the commit. |
| 7 | Beside a repeat sign or a new key a measure's axis is shorter, so a beat there is narrower | Low | By design (S2): still even within the measure. |
| 8 | Switching bars during playback leaves the cursor at an old height | Low | Cannot happen while S17 holds (tested in Task 8), except for a note re-barred from the row before that is higher or lower than everything in its window. |
| 9 | A tie in dirty data merges differently in the arcs and the bars | Low | Both use the same rule (`FindTieContinuation`); the bars use the events that playback and grading use. |

## Open questions

The Task 2 spacing decision kept the same-staff rule in S4. Q1 (implicit measures) went away with the axis (F8). Q2 (where heads and the cursor go) was answered by D9.

## Out of scope

D6; persisting the checkbox; bars or beat lines in the piano roll and the desktop client; bars for rests, pedal or staccato; a different color per hand or note value; grouping beat lines in compound meters; a rule for crowded beat lines; fixing the missing test fixture, the Previous/Next snap-back, the overlapping bass fingerings on the narrow canvas, the tie drawn slantwise between staves, and the flags of down stems, which are drawn on the left of the stem while engraving puts them on the right (all seen, none caused by this work).
