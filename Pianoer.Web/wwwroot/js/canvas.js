import { getAnalyserNode, getCurrentTime, isAudioActive } from "./audio.js";
import { toAudioTime } from "./audio-clock.js";
import { grandStaffBraceAspect, grandStaffBraceOutline } from "./grand-staff-brace.js";
import { noteFlagLengthInStaffSpaces, noteFlagOutline } from "./grand-staff-flag.js";
import { dynamicLetters, grandStaffMarks } from "./grand-staff-marks.js";
import { grandStaffSigns } from "./grand-staff-signs.js";
import {
    comfortableSize as comfortableNameSize, findFreeRow, findFreeRowAbove, getNameBox, readableSize as readableNameSize,
    spreadCrowdedNames,
} from "./note-name-rows.js";
import { darkPitchClassColors, lightPitchClassColors } from "./pitch-class-colors.js";
import { notationFontFamily } from "./staff-fonts.js";

const canvases = new Map();
let scoreFrameTimestamp;
let scoreFrameAudioTime;
// The Staff size option: 1 for the rows' own size, on the page and in full screen.
let staffScale = 1;
// Whether the rows had labels when they last got their room in full screen.
let screenHasRowLabels = false;

// Scene contract: every ordinal below is matched by hand against a C# enum, because this scene
// object crosses the JS interop seam as plain numbers with no shared source of truth. Changing
// either side's ordinals without the other breaks rendering silently — see
// Pianoer.Tests/UnitTests/GrandStaffSceneContractTests.cs and this file's own
// scene-contract.test.mjs for the pinning tests that catch that drift.
export const grandStaffSceneKind = 0; // Pianoer.Web.Rendering.PianoCanvasSceneKind.GrandStaff
export const staffLineKind = 0; // Pianoer.Web.Rendering.GrandStaffLineKind.Staff
export const ledgerLineKind = 1; // GrandStaffLineKind.Ledger
export const barlineKind = 2; // GrandStaffLineKind.Barline
export const cursorLineKind = 3; // GrandStaffLineKind.Cursor
export const beatLineKind = 4; // GrandStaffLineKind.Beat
export const glissandoLineKind = 5; // GrandStaffLineKind.Glissando
export const octaveShiftLineKind = 6; // GrandStaffLineKind.OctaveShift
export const braceLineKind = 7; // GrandStaffLineKind.Brace
export const finalBarlineKind = 8; // GrandStaffLineKind.FinalBarline
export const repeatForwardLineKind = 9; // GrandStaffLineKind.RepeatForward
export const repeatBackwardLineKind = 10; // GrandStaffLineKind.RepeatBackward
export const repeatBothLineKind = 11; // GrandStaffLineKind.RepeatBoth
export const clefGlyphKind = 0; // Pianoer.Web.Rendering.GrandStaffGlyphKind.Clef
export const accidentalGlyphKind = 1; // GrandStaffGlyphKind.Accidental
export const keySignatureGlyphKind = 2; // GrandStaffGlyphKind.KeySignature
export const timeSignatureGlyphKind = 3; // GrandStaffGlyphKind.TimeSignature
export const accidentalMarkGlyphKind = 8; // GrandStaffGlyphKind.AccidentalMark
export const octaveShiftNumeralGlyphKind = 9; // GrandStaffGlyphKind.OctaveShiftNumeral
export const directionKinds = { text: 0, expression: 1, boxedText: 2, dynamics: 3, pedal: 4, hairpin: 5 }; // GrandStaffDirectionKind
export const tremoloSpans = { none: 0, betweenStems: 1, betweenHeads: 2 }; // Pianoer.Web.Rendering.GrandStaffTremoloSpan
export const restGlyphKind = 10; // GrandStaffGlyphKind.Rest
// Review marks are their own channel (GrandStaffNote.reviewMark), never a Verdict: do not index verdictColors with them.
export const reviewMarkClean = 0; // Pianoer.Web.Rendering.ReviewMark.Clean
export const reviewMarkTiming = 1; // ReviewMark.Timing
export const reviewMarkPitch = 2; // ReviewMark.Pitch
export const reviewMarkMissed = 3; // ReviewMark.Missed
export const stemDirectionUp = 0; // Pianoer.Rendering.StemDirection.Up (also used for GrandStaffTie.CurveDirection)
// Index i must hold the color for Pianoer.Core.Practice.Verdict's i-th ordinal.
// Both palettes keep one color per meaning and one shared lightness and chroma per mode (picked in OKLCH): a bluish green
// for a right key, a red for a wrong one and pink for one nobody wrote, an orange and a gold for the two kinds of timing
// mistake, and gray for a note that was never played. The bluish green and the red also differ in lightness, so they
// still differ for a reader without red-green vision.
export const verdictColors = [
    "#5ed99e", // Correct
    "#ea6a64", // WrongPitch
    "#f2994e", // Early
    "#f2994e", // Late
    "#f2d76c", // TooShort
    "#f2d76c", // TooLong
    "#878c96", // Missed
    "#ed8ec0", // Extra
];
// The mark beside a graded head, indexed like verdictColors, so a grade never rests on its color alone: Early and Late
// share a color, as do Too short and Too long. A wedge points back (early) or on (late) in time, an end tick stands close
// to the head (released too soon) or at the end of a line (held too long), a cross is a wrong key, a plus one nobody
// wrote, a missed note keeps only a dashed outline, and a check marks a correct note.
export const verdictMarks = [
    "check", // Correct
    "cross", // WrongPitch
    "earlyWedge", // Early
    "lateWedge", // Late
    "shortEndTick", // TooShort
    "longEndTick", // TooLong
    "dashedHead", // Missed
    "plus", // Extra
];
const wrongPitchVerdict = 1;
const missedVerdict = 6;
// A wrong key note checking shows stands beside the note it was graded against, never over its head: this much air after
// that head, then its sign and its own head, all in staff spaces.
const wrongKeyAirInStaffSpaces = 0.2;
const wrongKeyAccidentalGapInStaffSpaces = 0.15;
const wrongKeyMinimumGapPixels = 1.5;
// Grade marks are measured in staff spaces, so they keep their size against the heads on the 240 px and 304 px canvases,
// with pixel floors for a staff drawn very small.
const gradeMarkHeightInStaffSpaces = 0.8;
const gradeMarkMinimumHeightPixels = 5;
const gradeMarkGapInStaffSpaces = 0.3;
const gradeMarkMinimumGapPixels = 2;
const gradeMarkLineWidthInStaffSpaces = 0.16;
const gradeMarkMinimumLineWidthPixels = 1.5;
const gradeMarkWedgeWidthInHeights = 0.7;
const gradeMarkShortLineInHeights = 0.35;
const gradeMarkLongLineInHeights = 1.4;
// Four or five dashes round a head: shorter ones read as dots on the 240 px canvas.
const missedHeadDashInStaffSpaces = [0.5, 0.3];
const missedHeadMinimumDashPixels = [3, 2];
const missedHeadLineWidthInStaffSpaces = 0.22;
const missedHeadMinimumLineWidthPixels = 2;
// Mirrors Pianoer.Core/Rendering/GrandStaffLayout.cs's ScoreX0/ScoreX1 constants, so the
// score-playback cursor can be positioned here every animation frame from the Web Audio clock,
// instead of C# rebuilding the whole grand-staff scene every tick just to move the cursor line.
// The visible-measure count itself is NOT duplicated here — it arrives per call, either on the
// ScoreCursorPlaybackState pushed from Piano.razor (cursor.visibleMeasureCount) or as an explicit
// parameter below, so a user-configured count never drifts out of sync with this file the way a
// second hardcoded copy would. defaultScoreCursorVisibleMeasureCount is only a defensive fallback
// for a stale cached module that predates this field.
const scoreCursorX0 = -0.74;
const scoreCursorX1 = 0.96;
const defaultScoreCursorVisibleMeasureCount = 5;
// The red playback cursor reaches this far above the treble staff and below the bass staff, so it stands out from the
// barlines, which end on the outer staff lines.
const cursorOverhangPixels = 8;
const scoreCursorFrameTimeoutMilliseconds = 100;
const preparedScoreHeightTolerancePixels = 0.1;
// The heights that the rows have on the page (app.css), and that the notation is laid out for: see GrandStaffVerticalFit.cs.
const lowestRowHeight = 216;
const highestRowHeight = 304;
// The line between the rows (.score-row).
const rowDividerPixels = 1;
const canvasPadding = 18;
const canvasBackground = "#030712";
const defaultStaffSpace = 11;
const noteHeadWidthInStaffSpaces = 1.2;
const noteHeadHeightInStaffSpaces = 0.8;
// The accidentals of the notes that sound together on a staff stand left of all their heads, this far from the leftmost one
// and from each other, as in Hutchinson's "Music Theory for the 21st-Century Classroom". The scene says which column each is
// in (GrandStaffAccidentalPlacement) and leaves room for them, but in scene X, which shrinks with the canvas width while the
// signs do not.
const accidentalGapInStaffSpaces = 0.327;
// Where a canvas leaves less room than that, all of a chord's gaps shrink together, to about a pixel on a 240 px canvas, then
// its signs, and only then do they run into what is left of them: never into their own head.
const accidentalMinimumGapInStaffSpaces = 0.13;
const accidentalMinimumScale = 0.75;
// Signs further apart than this (a seventh is 3) share a column.
const accidentalColumnReachInStaffSpaces = 2.75;
// The glyphs whose shapes are in grand-staff-signs.js.
const signGlyphKinds = new Set(
    [clefGlyphKind, accidentalGlyphKind, keySignatureGlyphKind, timeSignatureGlyphKind, accidentalMarkGlyphKind]);
// Between the digits of a 12, as in the book the signs' sizes were checked against (Hutchinson, "Music Theory for the
// 21st-Century Classroom").
const signGapInStaffSpaces = 0.14;
// Both clefs start at the same place there, this far left of the scene's one X for them.
const clefLeftReachInStaffSpaces = 1.235;
// The row's opening signatures, as spaced there: the gaps after the clef, before the meter and after it (the last is this
// app's, which has a barline there), and the distance between a key signature's signs as a multiple of their width.
const openingSignatureGapsInStaffSpaces = [1.1, 1.7, 1];
const keySignatureSpacingInSignWidths = 1.185;
// The scene keeps the opening area narrow, and a canvas can be narrower still. The gaps shrink first, to this share of
// themselves, then the key signature's signs, down to two staff spaces for a sharp, then they move this close together, and
// only where that is not enough (four signs, or a 12/8, on a phone) do they and the meter shrink further, together.
const openingSignatureMinimumGapShare = 0.2;
const keySignatureMinimumScale = 0.735;
const keySignatureMinimumSpacingInSignWidths = 0.6;
// What a new key or meter inside the row keeps from what is before it at least, and a meter from what is after it. A meter gets
// smaller where its room is too narrow for that, to this share of its size.
const signatureChangeMinimumGapInStaffSpaces = 0.25;
const meterChangeMinimumScale = 0.5;
// The outline that thickens a key signature's signs, which stand small in the staff lines without a head beside them. Their
// stems are 0.1 staff space thick, less than a pixel on the 240 px canvas; this makes them a full one.
const keySignatureEmboldenInStaffSpaces = 0.05;
const ledgerLineWidthInStaffSpaces = 2;
const noteHeadRotationRadians = -Math.PI / 8;
// A head's outline is a tilted oval, in staff spaces, and an open head has another cut out of it at another tilt, so its stroke
// swells from thin to thick as if drawn with a pen. Both open heads are fitted to the durations table (figure 4.2.1, p. 18) of
// Hutchinson, "Music Theory for the 21st-Century Classroom". openingRoom is the outline's radius where the opening comes
// nearest to it. As in the book's two-voice examples a whole note starts where the other heads do, so its centre is offsetX
// right of its column.
const filledNoteHead = {
    radiusX: noteHeadWidthInStaffSpaces / 2,
    radiusY: noteHeadHeightInStaffSpaces / 2,
    rotation: noteHeadRotationRadians,
    offsetX: 0,
};
const halfNoteHead = {
    radiusX: 0.7,
    radiusY: 0.49,
    rotation: -28 * Math.PI / 180,
    offsetX: 0,
    opening: { radiusX: 0.61, radiusY: 0.225, rotation: -28 * Math.PI / 180 },
    openingRoom: 0.7,
};
const wholeNoteHead = {
    radiusX: 0.845,
    radiusY: 0.533,
    rotation: 2 * Math.PI / 180,
    offsetX: 0.19,
    opening: { radiusX: 0.448, radiusY: 0.328, rotation: 72 * Math.PI / 180 },
    openingRoom: 0.533,
};
// Staff lines, ledger lines, barlines and stems are ruled in one weight, as in the same table of the book. On a short canvas
// that is less than a pixel, which would fade. The thinnest part of an open head's stroke, 0.1 staff space, would fade too.
const ruledLineInStaffSpaces = 0.08;
// A pixel of the page, or of the screen where a small staff is zoomed out.
let thinnestLinePixels = 1;
const durationTrailWidth = 2;
const noteFlagWidthInStaffSpaces = Math.max(...noteFlagOutline.filter((_, index) => index % 2 === 0));
// An octave, also as in the book.
const stemLengthInStaffSpaces = 3.5;
// The flags of a sixteenth (and shorter) stack this far apart, as in an engraved sixteenth note, each shortened so the stack
// ends where an eighth's flag ends. Only four flags (a 64th) would leave each less than the shortest length, and they stack
// closer instead.
const flagSpacingInStaffSpaces = 0.7;
const flagShortestLengthInStaffSpaces = 0.9;
// A dotted note's dot, as in the engraved reference score: this far from its head (and from an up stem, which stands on the
// head's right edge), and this big, but never so small that it is lost on a short canvas.
const dotClearanceInStaffSpaces = 0.4;
const dotRadiusInStaffSpaces = 0.2;
const dotMinimumRadiusPixels = 2;
// In a narrow row a dot gives way to the next thing at its height: it keeps this much air before it, moves towards its own
// head for that, at most to the middle of the gap, and only then shrinks, to no less than this.
const dotAirBeforeLimitInStaffSpaces = 0.2;
const dotNarrowestRadiusPixels = 1;
// A beam lies inside its stems' ends, and the next one of the group starts this far from it: half as much air as beam.
const beamThicknessInStaffSpaces = 0.5;
const beamSpacingInStaffSpaces = 0.75;
// A partial beam (hook) is as long as in the engraved reference score, unless the scene leaves it less room than that.
const beamHookLengthInStaffSpaces = 1;
// Grace notes have 0.6 of the usual size in everything but their lines, as in the music-theory book (p. 145), where the rest
// is measured too; GrandStaffGraceNoteBuilder has the same scale. The gaps are in staff spaces: between two heads, after the
// last head of a beam, after a flag, and what is left of them in a tight spot.
const graceNoteScale = 0.6;
const graceNoteGapInStaffSpaces = 0.56;
const graceNoteGapToMainNoteInStaffSpaces = 0.61;
const graceNoteGapAfterFlagInStaffSpaces = 1.1;
const graceNoteMinimumGapInStaffSpaces = 0.12;
const graceNoteGapBeforeInStaffSpaces = 0.25;
const graceNoteAccidentalGapInStaffSpaces = 0.25;
const graceNoteMinimumShare = 0.65;
// From the stem's X and end to both ends of the slash, along the stem towards the head.
const graceNoteSlash = { x0: -0.29, y0: 1.38, x1: 0.88, y1: 0.62 };
// The book has no slash through a beam: this one crosses the corner that the first stem makes with it, as usual in print.
const graceNoteBeamSlash = { x0: -0.45, y0: 1.05, x1: 0.6, y1: -0.15 };
const slurTipOffsetFromGraceNoteInStaffSpaces = 0.85;
const slurTipOffsetFromGraceStemInStaffSpaces = 0.4;
// A slur between a grace note and its main note ends beside that note's head.
const graceSlurTipBesideHeadInStaffSpaces = { x: 0.37, y: 0.66 };
// After a leap it ends lower or higher than that, at the main note's stem: a steeper one runs through the grace note's flag.
const graceSlurMaximumSlope = 2;
// The strokes of a tremolo across a stem, measured in the music-theory book (pp. 122 and 307). GrandStaffTremoloPlacement keeps
// the room for them.
const tremoloStrokeWidthInStaffSpaces = 1.12;
const tremoloStrokeRiseInStaffSpaces = 0.55;
const tremoloStrokeSpacingInStaffSpaces = 0.73;
// The strokes between two notes keep off the stems, or off the heads of whole notes, unless that leaves too little of them.
const tremoloStemGapInStaffSpaces = 0.6;
const tremoloHeadGapInStaffSpaces = 0.4;
const tremoloMinimumShareOfRoom = 0.5;
// Review marks (the halo): a ring around the heads of one prompt on one staff. The ring stays outside the head by
// this much (never less than the pixel floor, so it still clears the head on a very short canvas).
const reviewMarkHaloPaddingInStaffSpaces = 0.4;
const reviewMarkHaloMinimumPaddingPixels = 3;
// Clear pixels kept between a ring's outer edge and an annotation strip or the canvas edge.
const reviewMarkStripGapPixels = 1.5;
// The least gap kept when the head leaves no room for the preferred one.
const reviewMarkStripHardGapPixels = 0.25;
// Own constants, never looked up in verdictColors (D3), but in the color of the verdict each mark sums up, so one color
// keeps one meaning: early/late orange for timing, wrong-pitch red for pitch, missed gray for missed. Shape carries the
// meaning as well as color (thick for pitch, dashed for missed), so the marks still read without telling orange from
// red. Clean notes have no entry on purpose, so no ring is drawn for them.
const darkReviewMarkStyles = new Map([
    [reviewMarkTiming, { color: "#f2994e", lineWidth: 2, dash: [] }],
    [reviewMarkPitch, { color: "#ea6a64", lineWidth: 3, dash: [] }],
    [reviewMarkMissed, { color: "#878c96", lineWidth: 2, dash: [6, 4] }],
]);
const lightReviewMarkStyles = new Map([
    [reviewMarkTiming, { color: "#ca6719", lineWidth: 2, dash: [] }],
    [reviewMarkPitch, { color: "#a21a1e", lineWidth: 3, dash: [] }],
    [reviewMarkMissed, { color: "#6f757e", lineWidth: 2, dash: [6, 4] }],
]);
// Note-name labels are 16 px text centred under their note. Two labels in one row that would touch are drawn smaller (see
// getNoteLabelFitScales), never below this fraction of their size and keeping this much air between neighbours.
const noteLabelFontSizePixels = 16;
const noteLabelMinimumGapPixels = 2;
const noteLabelMinimumFitScale = 0.5;
// Fingerings are 600-weight 15 px text centred over their note in a lane above the staff. Crowded neighbours in one lane
// shrink the same way note names do; a fingering that a barline would cross moves just clear of it, keeping this much air.
const fingeringFontSizePixels = 15;
const annotationBarlineGapPixels = 2;
const fingeringDigitWidthInSizes = 0.6;
// A stack of note names that hangs down into a fingering closes up to keep this much air from the fingering's ink.
const noteNameFingeringGapPixels = 2;
// Labels this close are the same moment drawn a little apart (a chord's notes, a live note and the one it overlaps), not a
// run of neighbours, and shrinking them cannot separate them, so they are left at their own size.
const noteLabelSameMomentPixels = 4;
// The scene says how far a tie's ends stand in from its notes' centres (GrandStaffTiePlacement). Notes too close together
// for that take less of it, so a tie between two neighbouring sixteenths still reads as an arc: it is never shorter than
// this, or than the notes are apart.
const tieMinimumVisibleLengthInStaffSpaces = 1;
// The air between a barline and a head left of its stem, when free play has to make room for it.
const liveHeadBarlineGapInStaffSpaces = 0.25;
const tieMinimumHeightInStaffSpaces = 0.3;
const tieMaximumHeightInStaffSpaces = 0.45;
const tieHeightToLengthRatio = 0.04;
const tieCenterThicknessInStaffSpaces = 0.08;
// 0.08 staff space is only 0.6 px on the smallest score canvas (7.5 px staff space), which reads as a hairline. A tie is
// never thinner than this at its thickest point, so it stays visible on either background. The taper (zero thickness at
// both ends) and the endpoint gaps are not touched.
const tieMinimumCenterThicknessPixels = 2;
const slurMinimumHeightInStaffSpaces = 0.6;
const slurMaximumHeightInStaffSpaces = 1.6;
const slurHeightToLengthRatio = 0.12;
// Measured on the book's slurs (p. 151).
const slurCenterThicknessInStaffSpaces = 0.19;
const slurTipOffsetInStaffSpaces = 1;
const arpeggioMarkStrokeWidthInStaffSpaces = 0.12;
const arpeggioMarkAccidentalGapInStaffSpaces = 0.6;
const arpeggioMarkWaveAmplitudeInStaffSpaces = 0.25;
const arpeggioMarkWaveSegmentHeightInStaffSpaces = 0.5;
const arpeggioMarkBracketTickWidthInStaffSpaces = 0.35;
const octaveShiftDashLengthInStaffSpaces = 0.7;
const octaveShiftDashGapInStaffSpaces = 0.45;
const lengthBarHeightInStaffSpaces = 1;
const lengthBarStartHeightInStaffSpaces = 1.3;
const lengthBarFrameWidth = 1;
const lengthBarStartWidth = 1.5;
// A key pressed in timed practice: a see-through band at its pitch from press to release on the time axis, thinner than a
// length bar so the written bar and the heads still show, with a solid edge at each end where the key went down and up.
// Keys a step apart (half a staff space) keep at least a clear pixel between their bars, so a bar is never taller than a
// step less that pixel, and its edges are no taller than its band: taller edges ran into a neighbour's and read as one key.
const playedBarHeightInStaffSpaces = 0.45;
const playedBarNeighbourGapPixels = 1;
const playedBarMinimumHeightPixels = 1;
const playedBarEdgeWidth = 2;
// A wrong key's sign stands before its press as a note's accidental does before its head, its ink this far clear of the
// press edge.
const playedBarAccidentalGapPixels = 2;
// A repeat sign, measured on the engraved reference score: a heavy line through both staves, a thin line beside it (never
// less than a pixel) on each side that repeats, and that side's dots next to each staff's middle line.
const repeatHeavyLineInStaffSpaces = 0.6;
const repeatLineGapInStaffSpaces = 0.45;
const repeatThinLineInStaffSpaces = 0.13;
const repeatThinLineToDotInStaffSpaces = 0.57;
// A final barline's thin line is the scene's plain barline on the last measure's end, stroked as drawLine strokes one, and
// its thick line stands after it, as heavy as a repeat sign's and as far clear of the thin line as a repeat sign's lines are.
const finalBarlineThickLineInStaffSpaces = repeatHeavyLineInStaffSpaces;
const finalBarlineGapInStaffSpaces = repeatLineGapInStaffSpaces;
// A score beat line nearer than this to a repeat sign's ink is left out: against the sign it reads as another of its lines.
const beatLineRepeatSignClearancePixels = 3;
const staffLineCount = 5;
// The bracket over a first or second ending, measured on the same score: the scene places its line, the hooks hang down
// from it, and the label's digits stand between them, this far right of the left hook and under the line.
const endingBracketHookInStaffSpaces = 1.8;
const endingLabelInsetInStaffSpaces = 0.55;
const endingLabelGapInStaffSpaces = 0.4;
const endingLabelHeightInStaffSpaces = 1.3;
const endingLabelMinimumFitScale = 0.5;
// A tuplet's bracket: how far past the centres of its outer heads it runs, its hooks, and the gap beside its numeral.
const tupletBracketOverhangInStaffSpaces = 0.7;
const tupletBracketHookInStaffSpaces = 0.8;
const tupletBracketNumeralGapPixels = 3;
const tupletNumeralFontSizeInStaffSpaces = 1.6;
// The marks around the staves (tempo, dynamics, hairpins, pedal), in lanes 2.2 staff spaces tall.
const directionFontSizeInStaffSpaces = 1.9;
const directionSignMaximumHeightInStaffSpaces = 2.1;
// The texts beside the notes use the bundled serif and music fonts. Engraved signs are in grand-staff-marks.js.
const textFontFamily = notationFontFamily;
const directionSignPattern = /([𝆮𝆯𝄋𝄌])/u;
// The words of a dynamic that are all letters with an outline: the "p" of "subito p".
const dynamicLettersPattern = new RegExp(`(?<!\\S)([${Object.keys(dynamicLetters).join("")}]+)(?!\\S)`, "u");
const directionTextOutdentInStaffSpaces = 0.6;
// A space between words is about as wide as the first gap, so "D.S. al Coda" would read as one phrase with the coda sign of
// the next measure. The second one, four such spaces, goes between what ends a measure and whatever follows it.
const directionGapInStaffSpaces = 0.5;
const directionMeasureGapInStaffSpaces = 2;
const directionBoxPaddingInStaffSpaces = 0.3;
const hairpinOpeningInStaffSpaces = 1.2;
const grandStaffBraceGapPixels = 5;
const spectrumReleaseClearMilliseconds = 120;
const scoreNoteHitRadiusPixels = 12;
const plotLeftMargin = 44;
const plotRightMargin = 16;
const plotTopMargin = 12;
const plotBottomMargin = 12;

const darkGrandStaffPalette = {
    activeNote: "#22d3ee",
    arpeggio: "#e2e8f0",
    barline: "#64748b",
    beam: "#64748b",
    beatLine: "#334155",
    clefGlyph: "#e2e8f0",
    cursor: "#fb7185",
    endingBracket: "#cbd5e1",
    endingLabel: "#f8fafc",
    fingering: "#f8fafc",
    glissando: "#f472b6",
    glyph: "#f8fafc",
    ledgerLine: "#cbd5e1",
    lengthBarColors: darkPitchClassColors,
    // Notes are drawn in the notation's own ink, as in light mode, so that only notes that mean something are colored.
    note: "#e2e8f0",
    // A playing note's length bar: this tint, by pitch class, is screened over the bar, which lightens it to the bar's
    // hue at Oklch lightness 0.5 and chroma 0.12 (or as close as screen allows). Screen keeps the white notes on the
    // bar white. The "Playing now" violet falls to about 2:1 on a lit bar; the cursor through it marks it too.
    playingLengthBarBlend: "screen",
    playingLengthBarColors: [
        "#61151f", "#530b00", "#552100", "#371d00", "#2a3500", "#003e13",
        "#003321", "#003d4a", "#002a53", "#062f6d", "#1a1960", "#431c57",
    ],
    // The part of a playing bar that the cursor has passed. One neutral tint for every pitch, blended over the finished
    // frame, lightens the lit bar and what is drawn on it alike, so the bar keeps its hue and the notes on it stand out
    // from it as much as before.
    elapsedLengthBarBlend: "color-dodge",
    elapsedLengthBarColor: "#3c3c3c",
    // The part of an unlit bar that a released key was held for. The elapsed tint would hardly show on a bar this dark;
    // screen lifts the bar and leaves the colors of the verdicts on it nearly as they are.
    heldLengthBarBlend: "screen",
    heldLengthBarColor: "#303030",
    octaveShift: "#e2e8f0",
    // The color of what the learner presses (activeNote), see-through for the band.
    playedBar: "#22d3ee",
    playedBarBand: "rgba(34, 211, 238, 0.4)",
    // A key other than its written note's (or one nobody wrote): the WrongPitch verdict color, see-through for the band.
    wrongPlayedBar: "#ea6a64",
    wrongPlayedBarBand: "rgba(234, 106, 100, 0.4)",
    reviewMarkStyles: darkReviewMarkStyles,
    scoreNoteSelection: "#38bdf8",
    scorePlaybackHighlight: "#a78bfa",
    slur: "#e2e8f0",
    staffLine: "#94a3b8",
    tie: "#f8fafc",
    activeTie: "#22d3ee",
    verdictColors,
};

const lightGrandStaffPalette = {
    activeNote: "#0369a1",
    arpeggio: "#111827",
    background: "#fff",
    barline: "#111827",
    beam: "#6b7280",
    beatLine: "#9ca3af",
    clefGlyph: "#111827",
    cursor: "#dc2626",
    endingBracket: "#111827",
    endingLabel: "#111827",
    fingering: "#111827",
    glissando: "#111827",
    glyph: "#111827",
    ledgerLine: "#111827",
    // A playing note's length bar: this tint, by pitch class, is multiplied over the bar, which darkens it to the bar's
    // hue at Oklch lightness 0.72 and chroma 0.13. Multiply keeps the black notes on the bar black. The "Playing now"
    // violet falls to about 2:1 on a lit bar; the cursor through it marks it too.
    playingLengthBarBlend: "multiply",
    playingLengthBarColors: [
        "#ea9caa", "#e8ae8f", "#dbac59", "#d8c352", "#b5c164", "#7ec997",
        "#2bd4c4", "#00c9d2", "#4ccee9", "#67c1ef", "#bbbef4", "#cea6dd",
    ],
    // The part of a playing bar that the cursor has passed, as in dark mode, but darker.
    elapsedLengthBarBlend: "multiply",
    elapsedLengthBarColor: "#c8c8c8",
    // The part that a released key was held for.
    heldLengthBarBlend: "multiply",
    heldLengthBarColor: "#c8c8c8",
    lengthBarColors: lightPitchClassColors,
    note: "#111827",
    octaveShift: "#111827",
    playedBar: "#0369a1",
    playedBarBand: "rgba(3, 105, 161, 0.35)",
    wrongPlayedBar: "#a21a1e",
    wrongPlayedBarBand: "rgba(162, 26, 30, 0.35)",
    reviewMarkStyles: lightReviewMarkStyles,
    scoreNoteSelection: "#0369a1",
    scorePlaybackHighlight: "#6c3faf",
    slur: "#111827",
    staffLine: "#111827",
    tie: "#000000",
    activeTie: "#0369a1",
    // The same hues as verdictColors, darker for a white page.
    verdictColors: [
        "#007650", // Correct
        "#a21a1e", // WrongPitch
        "#ca6719", // Early
        "#ca6719", // Late
        "#816500", // TooShort
        "#816500", // TooLong
        "#6f757e", // Missed
        "#911b6a", // Extra
    ],
};

export function initialize(canvas, waveformCanvas, spectrumCanvas, analysisLayout, scoreCursorElement) {
    initializeCanvas(canvas, waveformCanvas, spectrumCanvas, analysisLayout, scoreCursorElement);
}

export function initializeScoreCanvas(canvas, scoreCursorElement) {
    initializeCanvas(canvas, undefined, undefined, undefined, scoreCursorElement);
}

function initializeCanvas(canvas, waveformCanvas, spectrumCanvas, analysisLayout, scoreCursorElement) {
    dispose(canvas);

    const state = {
        canvas,
        waveformCanvas,
        spectrumCanvas,
        scene: { kind: grandStaffSceneKind, lines: [], glyphs: [], notes: [], beams: [], ties: [] },
        scoreLayerCanvas: document.createElement("canvas"),
        scoreLayerDirty: true,
        scoreLayerWidth: undefined,
        scoreLayerHeight: undefined,
        scoreLayerPixelRatio: undefined,
        preparedScorePages: [],
        preparedScorePage: undefined,
        scoreCursor: undefined,
        liveGrandStaffCursor: undefined,
        growingLiveNotesScene: undefined,
        growingLiveNotes: [],
        growingLiveNotesEndX: undefined,
        drawnLiveDurationX: undefined,
        scoreCursorElement,
        scoreCanvasWidth: undefined,
        scoreCanvasHeight: undefined,
        scoreCanvasPixelRatio: undefined,
        scorePlaybackHighlightKey: undefined,
        scorePlaybackHighlightRange: undefined,
        playingLengthBars: [],
        growingPlayedBars: [],
        pressedLengthBars: [],
        elapsedColumn: undefined,
        elapsedLayerCanvas: undefined,
        elapsedLayerRegion: undefined,
        canvasDrawRequested: false,
        scoreOverlay: undefined,
        selectedScoreNoteAddress: undefined,
        cachedStaffSpaceScene: undefined,
        cachedStaffSpaceHeight: undefined,
        cachedStaffSpace: undefined,
        cachedSelectedNoteScene: undefined,
        cachedSelectedNoteAddress: undefined,
        cachedSelectedNote: undefined,
        animationFrame: undefined,
        lastAudioActiveTimeMilliseconds: undefined,
        analyser: undefined,
        timeDomainData: undefined,
        frequencyData: undefined,
        analysisLayout,
        isWaveformVisible: false,
        isFrequencySpectrumVisible: false,
        analysisCardToggles: new AbortController(),
        isLightMode: false,
        showBeatLines: true,
        verticalFitScale: 1,
        reservedRowFitScale: 1,
        zoom: 1,
        unfittedRowHeight: undefined,
    };
    state.resizeObserver = new ResizeObserver(() => {
        applyGrandStaffVerticalFitScale(canvas, state.verticalFitScale, state.reservedRowFitScale);
        const { width, height, pixelRatio } = getDrawingSize(canvas, state.zoom);
        // A page replacement may already have drawn at the new size before this observer runs.
        if (width !== state.scoreCanvasWidth || height !== state.scoreCanvasHeight ||
            pixelRatio !== state.scoreCanvasPixelRatio ||
            showsWaveform(state) || showsFrequencySpectrum(state)) {
            draw(state);
        }
    });
    state.resizeObserver.observe(canvas);
    const sheet = canvas.closest(".score-sheet");
    if (sheet) {
        // In full screen the room for the rows changes, and their canvases have to follow.
        state.resizeObserver.observe(sheet);
    }
    for (const analysisCanvas of [waveformCanvas, spectrumCanvas].filter(Boolean)) {
        state.resizeObserver.observe(analysisCanvas);
        // Nothing is drawn in a closed card, so its canvas catches up when it opens.
        analysisCanvas.closest("details")
            .addEventListener("toggle", () => draw(state), { signal: state.analysisCardToggles.signal });
    }
    canvases.set(canvas, state);
    draw(state);
}

// A written page is sent once and kept for both rows, so a refill or a repeat visit sends only its index.
export function prepareScorePage(canvas, secondaryCanvas, pageIndex, scene) {
    const state = canvases.get(canvas);
    const secondaryState = canvases.get(secondaryCanvas);
    if (!state || !secondaryState) {
        return;
    }

    secondaryState.preparedScorePages = state.preparedScorePages;
    state.preparedScorePages[pageIndex] = { scene };
}

// Drops the pages past the score's end and paints the given pages off screen, ready for their first refill.
export function prepareScorePages(canvas, secondaryCanvas, pageCount, lookAheadPageIndices, isLightMode, showBeatLines = true) {
    const state = canvases.get(canvas);
    const secondaryState = canvases.get(secondaryCanvas);
    if (!state || !secondaryState) {
        return;
    }

    state.preparedScorePages.length = Math.min(state.preparedScorePages.length, pageCount);
    secondaryState.preparedScorePages = state.preparedScorePages;
    if (isInFullScreen(state)) {
        fitRowsToScreen();
    }
    if (lookAheadPageIndices.length === 0) {
        return;
    }
    const { width, height, pixelRatio } = getDrawingSize(canvas, state.zoom);
    if (width <= 0 || height <= 0) {
        return;
    }
    const unfittedDrawableHeight = Math.max(0, height - 2 * canvasPadding) * state.verticalFitScale;
    for (const index of lookAheadPageIndices) {
        const page = state.preparedScorePages[index];
        if (!page) {
            continue;
        }
        const fittedHeight = state.unfittedRowHeight !== undefined
            ? getRowHeightOnScreen(state, page.scene.verticalFitScale) / state.zoom
            : unfittedDrawableHeight / page.scene.verticalFitScale + 2 * canvasPadding;
        if (matchesPreparedScoreLayer(page.layer, width, fittedHeight, pixelRatio, isLightMode, showBeatLines)) {
            continue;
        }

        const bitmap = page.layer?.bitmap ?? document.createElement("canvas");
        paintScoreLayer(bitmap, { scene: page.scene, isLightMode, showBeatLines }, width, fittedHeight, pixelRatio);
        page.layer = { bitmap, width, height: fittedHeight, pixelRatio, isLightMode, showBeatLines };
    }
}

export function render(canvas, sceneOrPageIndex, isWaveformVisible, isFrequencySpectrumVisible, selectedScoreNoteAddress, isLightMode = false, overlay, scoreCursor, showBeatLines = true, packedLiveScene) {
    const state = canvases.get(canvas);
    if (!state) {
        throw new Error("Canvas is not initialized.");
    }

    state.preparedScorePage = typeof sceneOrPageIndex === "number"
        ? state.preparedScorePages[sceneOrPageIndex]
        : undefined;
    const incoming = sceneOrPageIndex?.livePacked
        ? unpackLiveScene(packedLiveScene) : state.preparedScorePage?.scene ?? sceneOrPageIndex;
    const scene = incoming?.liveMeasures ? assembleLiveScene(state, incoming) : incoming;
    if (!incoming?.liveMeasures) {
        state.liveMeasurePayloads = undefined;
        state.liveLayerTiles = undefined;
    }
    const isScorePageReplacement = state.scoreCursor && scoreCursor &&
        state.scoreCursor.firstVisibleMeasure !== scoreCursor.firstVisibleMeasure;
    state.scene = scene;
    if (scoreCursor !== undefined) {
        state.scoreCursor = scoreCursor ?? undefined;
    }
    state.selectedScoreNoteAddress = selectedScoreNoteAddress;
    state.isWaveformVisible = isWaveformVisible;
    state.isFrequencySpectrumVisible = isFrequencySpectrumVisible;
    const nextIsLightMode = isLightMode === true;
    if (state.isLightMode !== nextIsLightMode) {
        state.isLightMode = nextIsLightMode;
        state.scoreLayerDirty = true;
    }
    state.showBeatLines = showBeatLines !== false;
    state.scoreOverlay = scene.kind === grandStaffSceneKind ? overlay : undefined;
    state.scoreFeedback = undefined;
    applyScoreFeedback(state, state.scoreOverlay?.feedback);
    state.scoreLayerDirty = true;
    const screenSheet = isInFullScreen(state) ? canvas.closest(".score-sheet") : null;
    if (screenSheet && (screenSheet.querySelector(".score-row-label") !== null) !== screenHasRowLabels) {
        fitRowsToScreen();
    }
    if (isScorePageReplacement) {
        requestDraw(state);
    } else {
        draw(state);
    }
}

// Matches LiveCanvasScenePacket.cs. Blazor transfers byte arrays directly, so the active
// measure's numbers avoid decimal formatting, JSON property names and JSON parsing.
export function unpackLiveScene(packet) {
    const values = new Float64Array(packet.slice().buffer);
    let offset = 0;
    const read = () => values[offset++];
    const optional = () => {
        const value = read();
        return Number.isNaN(value) ? null : value;
    };
    const text = () => {
        const length = read();
        const value = String.fromCharCode(...values.subarray(offset, offset + length));
        offset += length;
        return value;
    };
    const scene = () => {
        const verticalFitScale = read();
        const lineCount = read();
        const glyphCount = read();
        const noteCount = read();
        const shiftCount = read();
        const tieCount = read();
        const bandCount = read();
        const lines = Array.from({ length: lineCount }, () => ({
            x0: read(), y0: read(), x1: read(), y1: read(), kind: read(), isWholeNoteLedger: read() === 1,
        }));
        const glyphs = Array.from({ length: glyphCount }, () => ({
            text: text(), x: read(), y: read(), kind: read(), height: optional(), isActive: read() === 1,
            verdict: optional(), dots: read(), noteX: optional(), anchorX: optional(), signatureX: optional(), roomEndX: optional(),
        }));
        const notes = Array.from({ length: noteCount }, () => {
            const label = text();
            const x = read(), y = read(), durationSeconds = read();
            const flags = read();
            return {
                label, x, y, durationSeconds, isActive: Boolean(flags & 1), isFilled: Boolean(flags & 2),
                hasStem: Boolean(flags & 4), hasDot: Boolean(flags & 8), isWhole: Boolean(flags & 16),
                stemDirection: read(), flagCount: read(), durationEndX: optional(), stemEndY: optional(), labelY: optional(),
                labelFontScale: read(), durationGrowthLimitX: optional(), dotAnchorX: optional(), dotLimitX: optional(),
                dotOffsetInHalfSpaces: read(), verdict: optional(),
            };
        });
        const headShifts = Array.from({ length: shiftCount }, () => ({
            x: read(), columnX: read(), distanceInStaffSpaces: read(), limitX: read(), columnLimitX: optional(),
        }));
        const ties = Array.from({ length: tieCount }, () => ({
            x0: read(), y0: read(), x1: read(), y1: read(), curveDirection: read(), isActive: read() === 1,
            tipOffsetInStaffSpaces: read(), startInsetInStaffSpaces: read(), endInsetInStaffSpaces: read(),
        }));
        const bands = Array.from({ length: bandCount }, () => ({ x0: read(), y0: read(), x1: read(), y1: read() }));
        return { kind: grandStaffSceneKind, shouldClipNotesAtClefs: true, verticalFitScale, lines, glyphs, notes, headShifts, ties, bands };
    };
    if (read() !== 1) {
        throw new Error("Unsupported live staff packet version.");
    }
    const measureCount = read();
    const liveBase = scene();
    const liveMeasures = Array.from({ length: measureCount }, () => read() === 0 ? null : scene());
    if (offset !== values.length) {
        throw new Error("Invalid live staff packet length.");
    }
    return { liveBase, liveMeasures };
}

// Measure payloads stay in their original scene coordinates. The assembled drawing may move
// chord heads at the current canvas size, so never mutate the reusable payloads themselves.
function assembleLiveScene(state, { liveBase, liveMeasures }) {
    const previous = state.liveMeasurePayloads ?? [];
    const measures = liveMeasures.map((measure, index) => measure ?? previous[index]);
    if (measures.some(measure => !measure)) {
        throw new Error("A live measure is missing from the canvas cache.");
    }
    state.liveMeasurePayloads = measures;
    const copy = items => (items ?? []).map(item => ({ ...item }));
    return {
        ...liveBase,
        lines: [...copy(liveBase.lines), ...measures.flatMap(measure => copy(measure.lines))],
        glyphs: [...copy(liveBase.glyphs), ...measures.flatMap(measure => copy(measure.glyphs))],
        notes: measures.flatMap(measure => copy(measure.notes)),
        headShifts: measures.flatMap(measure => copy(measure.headShifts)),
        ties: copy(liveBase.ties),
    };
}

// Collect a chord's key changes up to the next frame without delaying any audio callbacks. With the piano in view, its keys
// are painted first: drawing the staff in the same frame would hold them back.
export async function nextLiveFrameTime(showsPiano) {
    if (showsPiano) {
        await afterPaint();
    } else if (!document.hidden) {
        await waitForFrame();
    }
    return getCurrentTime();
}

// Yield through a paint so the visible rows can hand off the cursor before Blazor builds the next page.
export async function afterScoreCursorFrame() {
    await afterPaint();
}

// A message ends the wait and not a timer: for 100 ms after a finger lands, Chromium holds timers back.
async function afterPaint() {
    if (!document.hidden) {
        await waitForFrame();
        await new Promise(resolve => {
            const { port1, port2 } = new MessageChannel();
            port1.onmessage = () => {
                port1.close();
                resolve();
            };
            port2.postMessage(null);
        });
    }
}

// A tab can become hidden between requesting a frame and receiving it.
function waitForFrame() {
    return new Promise(resolve => {
        const frame = requestAnimationFrame(() => {
            clearTimeout(timeout);
            resolve();
        });
        const timeout = setTimeout(() => {
            cancelAnimationFrame(frame);
            resolve();
        }, scoreCursorFrameTimeoutMilliseconds);
    });
}

// Expand the canvas by the reciprocal of its scene's fit to preserve staff spacing in pixels.
export function setGrandStaffVerticalFitScale(canvas, verticalFitScale, reservedRowFitScale = 1) {
    const state = canvases.get(canvas);
    if (state) {
        state.verticalFitScale = verticalFitScale;
        state.reservedRowFitScale = reservedRowFitScale;
    }

    applyGrandStaffVerticalFitScale(canvas, verticalFitScale, reservedRowFitScale);
}

// Gives the rows the height for the page or for full screen as soon as one turned into the other (full-screen.js). The resize
// observer would do it too, but only after the page has been scrolled to its place.
export function fitRows() {
    for (const { canvas, verticalFitScale, reservedRowFitScale } of canvases.values()) {
        applyGrandStaffVerticalFitScale(canvas, verticalFitScale, reservedRowFitScale);
    }
}

// Scales the picture of every row, so playback and runs go on.
export function setStaffScale(scale) {
    staffScale = scale;
    fitRows();
}

function applyGrandStaffVerticalFitScale(canvas, verticalFitScale, reservedRowFitScale) {
    const state = canvases.get(canvas);
    if (state) {
        if (isInFullScreen(state)) {
            fitRowsToScreen();
            return;
        }

        state.zoom = 1;
        state.unfittedRowHeight = undefined;
    }

    canvas.style.removeProperty("height");
    const shouldExpandCanvas = Number.isFinite(verticalFitScale) && verticalFitScale > 0 && verticalFitScale < 1;
    const shouldReserveRow = Number.isFinite(reservedRowFitScale) && reservedRowFitScale > 0 && reservedRowFitScale < 1;
    const layerStyle = canvas.parentElement?.style;
    if (!shouldReserveRow && layerStyle) {
        layerStyle.minHeight = "";
    }
    if (!shouldExpandCanvas && !shouldReserveRow && staffScale === 1) {
        return;
    }

    const baselineHeight = canvas.getBoundingClientRect().height;
    if (state && staffScale !== 1 && baselineHeight > 0) {
        zoomRow(state, floorPixels(baselineHeight * staffScale), 1);
        canvas.style.height = `${getRowHeightOnScreen(state, verticalFitScale)}px`;
        if (shouldReserveRow && layerStyle) {
            layerStyle.minHeight = `${getRowHeightOnScreen(state, reservedRowFitScale)}px`;
        }
        return;
    }

    const drawableHeight = Math.max(0, baselineHeight - (canvasPadding * 2));
    if (shouldExpandCanvas) {
        canvas.style.height = `${(drawableHeight / verticalFitScale) + (canvasPadding * 2)}px`;
    }
    // Keep the following row in place while the upper canvas changes height during playback.
    if (shouldReserveRow && layerStyle) {
        layerStyle.minHeight = `${(drawableHeight / reservedRowFitScale) + (canvasPadding * 2)}px`;
    }
}

function isInFullScreen(state) {
    return state.canvas.closest(".staff-full-screen") !== null;
}

// In full screen the rows share the sheet. For its width a row is at most as high as the page ever has it, 19rem to the 40rem of
// an upright phone: the notes grow with it, and a full measure needs the width. Where two rows have no room (a low window, as on
// a phone on its side, or a large staff size), app.css shows one at a time, the one that is played. Both rows and all pages of a
// score have the zoom at which the tallest one fits, or the staff would change its size at the turn of a page.
function fitRowsToScreen() {
    const rows = [...canvases.values()]
        .filter(state => isInFullScreen(state) && state.canvas.parentElement.getBoundingClientRect().width > 0);
    if (rows.length === 0) {
        return;
    }

    const sheet = rows[0].canvas.closest(".score-sheet");
    const label = sheet.querySelector(".score-row-label");
    const labelHeight = label?.offsetHeight ?? 0;
    screenHasRowLabels = label !== null;
    const roomForOne = sheet.clientHeight - labelHeight;
    const roomForTwo = ((sheet.clientHeight - rowDividerPixels) / 2) - labelHeight;
    const isWindowLow = matchMedia("(height < 36rem)").matches;
    const wholeRoom = rows.length === 1 || isWindowLow ? roomForOne : roomForTwo;
    const wantedRoom = Math.min(wholeRoom, Math.max(innerWidth * 0.475, highestRowHeight)) * staffScale;
    // A low window has room for two rows of half the size, but for a few pixels.
    const showsOneRow = rows.length > 1 && (isWindowLow ? staffScale > 0.5 : wantedRoom > roomForTwo);
    const room = floorPixels(Math.min(wantedRoom, rows.length === 1 || showsOneRow ? roomForOne : roomForTwo));
    sheet.toggleAttribute("data-one-row", showsOneRow);

    const smallestFit = Math.min(...rows.flatMap(state => [
        state.verticalFitScale,
        state.reservedRowFitScale,
        ...state.preparedScorePages.filter(Boolean).map(page => page.scene.verticalFitScale),
    ]));
    for (const state of rows) {
        zoomRow(state, room, smallestFit);
        state.canvas.style.height = `${getRowHeightOnScreen(state, state.verticalFitScale)}px`;
        state.canvas.parentElement.style.minHeight = `${room}px`;
    }
}

// Lays a row out for a height the rows have on the page and zooms it from there to its room, so that the text grows with the
// notes and nothing that fits on the page is cut off.
function zoomRow(state, room, fit) {
    state.unfittedRowHeight =
        Math.min(Math.max(((room - (2 * canvasPadding)) * fit) + (2 * canvasPadding), lowestRowHeight), highestRowHeight);
    state.zoom = room / getFittedHeight(state.unfittedRowHeight, fit);
}

function getRowHeightOnScreen(state, verticalFitScale) {
    return floorPixels(getFittedHeight(state.unfittedRowHeight, verticalFitScale) * state.zoom);
}

// Whole pixels, or the browser would stretch the picture a little.
function floorPixels(value) {
    return Math.floor(value + 1e-6);
}

function getFittedHeight(height, verticalFitScale) {
    return ((height - (2 * canvasPadding)) / verticalFitScale) + (2 * canvasPadding);
}

export function updateScoreOverlay(canvas, overlay) {
    const state = canvases.get(canvas);
    if (!state) {
        throw new Error("Canvas is not initialized.");
    }

    state.scoreOverlay = overlay ?? undefined;
    applyScoreFeedback(state, state.scoreOverlay?.feedback);
    requestDraw(state);
}

function applyScoreFeedback(state, feedback = []) {
    const previous = state.scoreFeedback ?? [];
    if (previous.length === feedback.length && previous.every((mark, index) => {
        const next = feedback[index];
        return mark.noteIndex === next.noteIndex
            && mark.accidentalGlyphIndex === next.accidentalGlyphIndex
            && mark.isActive === next.isActive
            && mark.verdict === next.verdict;
    })) {
        return;
    }

    // Feedback belongs to this view. A prepared page can be shown again on either row with its original colors.
    if (state.preparedScorePage) {
        const { headShifts = [] } = state.scene;
        const copy = items => items?.map(item => ({ ...item }));
        state.scene = {
            ...state.scene,
            notes: copy(state.scene.notes),
            glyphs: copy(state.scene.glyphs),
            // What a shifted head moves with it, when this view is resized and the page is not.
            ...(headShifts.length > 0 && {
                headShifts: copy(headShifts),
                lines: copy(state.scene.lines),
                ties: copy(state.scene.ties),
                slurs: copy(state.scene.slurs),
                beams: copy(state.scene.beams),
            }),
        };
        state.preparedScorePage = undefined;
    }
    const { notes, glyphs } = state.scene;
    for (const mark of previous) {
        const note = notes[mark.noteIndex];
        note.isActive = false;
        note.verdict = null;
        if (Number.isInteger(mark.accidentalGlyphIndex)) {
            const glyph = glyphs[mark.accidentalGlyphIndex];
            glyph.isActive = false;
            glyph.verdict = null;
        }
    }
    for (const mark of feedback) {
        const note = notes[mark.noteIndex];
        note.isActive = mark.isActive;
        note.verdict = mark.verdict;
        if (Number.isInteger(mark.accidentalGlyphIndex)) {
            const glyph = glyphs[mark.accidentalGlyphIndex];
            glyph.isActive = mark.isActive;
            glyph.verdict = mark.verdict;
        }
    }
    state.scoreFeedback = feedback;
    state.scoreLayerDirty = true;
}

export function updateScoreSelection(canvas, selectedScoreNoteAddress) {
    const state = canvases.get(canvas);
    if (!state) {
        throw new Error("Canvas is not initialized.");
    }

    state.selectedScoreNoteAddress = selectedScoreNoteAddress;
    draw(state);
}

export function updateAnalysisVisibility(canvas, isWaveformVisible, isFrequencySpectrumVisible) {
    const state = canvases.get(canvas);
    if (!state) {
        throw new Error("Canvas is not initialized.");
    }

    state.isWaveformVisible = isWaveformVisible;
    state.isFrequencySpectrumVisible = isFrequencySpectrumVisible;
    draw(state);
}

export function hitTestScoreNote(canvas, offsetX, offsetY) {
    const state = canvases.get(canvas);
    if (!state
        || state.scene.kind !== grandStaffSceneKind
        || !Number.isFinite(offsetX)
        || !Number.isFinite(offsetY)) {
        return null;
    }

    const { width, height } = getDrawingSize(canvas, state.zoom);
    if (width <= 0 || height <= 0) {
        return null;
    }

    const staffSpace = getStaffSpace(state.scene, height);
    // A finger stays as large as it is when the staff gets smaller.
    const smallestRadius = scoreNoteHitRadiusPixels / Math.min(state.zoom, 1);
    const radiusX = Math.max(smallestRadius, staffSpace * noteHeadWidthInStaffSpaces / 2);
    const radiusY = Math.max(smallestRadius, staffSpace * noteHeadHeightInStaffSpaces / 2);
    let closestAddress = null;
    let closestDistance = Number.POSITIVE_INFINITY;
    for (const note of state.scene.notes) {
        if (!isScoreNoteAddress(note.address)) {
            continue;
        }

        const deltaX = ((offsetX / state.zoom) - mapX(note.x, width)) / radiusX;
        const deltaY = ((offsetY / state.zoom) - mapY(note.y, height)) / radiusY;
        const distance = (deltaX * deltaX) + (deltaY * deltaY);
        if (distance <= 1 && distance < closestDistance) {
            closestAddress = note.address;
            closestDistance = distance;
        }
    }

    return closestAddress;
}

// `cursor` is a ScoreCursorPlaybackState pushed from Piano.razor whenever score playback starts,
// stops, completes, or the visible measure window changes. Its X position is then recomputed
// from the Web Audio clock on every animation frame in drawScoreCursor(), fully independently of
// any further C#/interop calls.
export function startScoreCursor(canvas, cursor) {
    const state = canvases.get(canvas);
    if (!state) {
        throw new Error("Canvas is not initialized.");
    }

    state.scoreCursor = cursor;
    draw(state);
}

export function stopScoreCursor(canvas) {
    const state = canvases.get(canvas);
    if (!state) {
        return;
    }

    state.scoreCursor = undefined;
    if (state.animationFrame !== undefined) {
        cancelAnimationFrame(state.animationFrame);
        state.animationFrame = undefined;
    }

    draw(state);
}

export function startLiveGrandStaffCursor(canvas, cursor) {
    const state = canvases.get(canvas);
    if (!state) {
        throw new Error("Canvas is not initialized.");
    }

    state.liveGrandStaffCursor = cursor;
    if (!state.scoreCursorElement || state.scene.kind !== grandStaffSceneKind) {
        draw(state);
        return;
    }

    const scorePlaybackBeats = getScorePlaybackBeats(state);
    const liveGrandStaffPlaybackBeats = getLiveGrandStaffPlaybackBeats(state);
    updateCompositedCursorOverlay(state, scorePlaybackBeats, liveGrandStaffPlaybackBeats);
    if (hasGrowingLiveNoteDurations(state, liveGrandStaffPlaybackBeats)) {
        draw(state, scorePlaybackBeats, liveGrandStaffPlaybackBeats);
    } else {
        ensureAnimation(state, scorePlaybackBeats, liveGrandStaffPlaybackBeats);
    }
}

export function stopLiveGrandStaffCursor(canvas) {
    const state = canvases.get(canvas);
    if (!state) {
        return;
    }

    state.liveGrandStaffCursor = undefined;
    if (!state.scoreCursor) {
        hideScoreCursorOverlay(state);
    }

    draw(state);
}

export function dispose(canvas) {
    const state = canvases.get(canvas);
    if (!state) {
        return;
    }

    state.resizeObserver.disconnect();
    state.analysisCardToggles.abort();
    if (state.animationFrame !== undefined) {
        cancelAnimationFrame(state.animationFrame);
    }

    hideScoreCursorOverlay(state);
    canvases.delete(canvas);
}

function draw(
    state,
    knownScorePlaybackBeats = undefined,
    knownLiveGrandStaffPlaybackBeats = undefined,
    frameTimestamp = undefined) {
    const { canvas, scene } = state;
    const palette = getGrandStaffPalette(state);
    // The last pixels of a fitted canvas are partly covered, so what is under the notation shows through there.
    const surface = prepareCanvas(canvas, palette.background, state.zoom);
    if (!surface) {
        return;
    }

    const { context, width, height, pixelRatio } = surface;
    setThinnestLine(pixelRatio);
    state.scoreCanvasWidth = width;
    state.scoreCanvasHeight = height;
    state.scoreCanvasPixelRatio = pixelRatio;
    state.canvasDrawRequested = false;

    let scorePlaybackBeats;
    let liveGrandStaffPlaybackBeats;
    const scoreLayer = prepareScoreLayer(state, width, height, pixelRatio);
    context.drawImage(scoreLayer, 0, 0, width, height);
    const staffSpace = getCachedStaffSpace(state, height);
    scorePlaybackBeats = knownScorePlaybackBeats ?? getScorePlaybackBeats(state);
    liveGrandStaffPlaybackBeats = knownLiveGrandStaffPlaybackBeats ??
        getLiveGrandStaffPlaybackBeats(state);
    state.drawnLiveDurationX = getLiveDurationX(state, liveGrandStaffPlaybackBeats);
    drawGrowingLiveNoteDurations(context, state, width, height, state.drawnLiveDurationX, palette);
    drawScoreNoteSelection(
        context,
        state,
        scene,
        width,
        height,
        state.selectedScoreNoteAddress,
        staffSpace,
        palette);
    state.scorePlaybackHighlightKey = drawScorePlaybackHighlights(
        context,
        state,
        width,
        height,
        scorePlaybackBeats,
        staffSpace,
        palette);
    state.pressedLengthBars = getPressedLengthBars(state, frameTimestamp);
    lightPressedLengthBars(context, state, palette);
    drawLedgerLines(context, scene, width, height, staffSpace, palette);
    state.elapsedColumn = Number.isFinite(scorePlaybackBeats) ? getElapsedColumn(state, scorePlaybackBeats) : undefined;
    drawScoreOverlay(context, state, width, height, staffSpace, palette);
    // Kept for the frames until the next full draw, which only carry these bars on to the cursor (advanceElapsedBars).
    state.growingPlayedBars = state.elapsedColumn === undefined
        ? []
        : (state.scoreOverlay?.playedBars ?? []).filter(isGrowingPlayedBar);
    state.playingLengthBars = state.scorePlaybackHighlightKey === undefined || state.scoreCursor?.fillsLengthBars === false
        ? []
        : (scene.lengthBars ?? []).filter(bar => isPlayingAt(bar, scorePlaybackBeats));
    state.elapsedLayerRegion = undefined;
    if (state.playingLengthBars.length > 0) {
        tintElapsedLengthBars(context, state, 0, state.elapsedColumn / pixelRatio);
    }
    fillPressedLengthBars(context, state, palette);
    if (state.scoreCursorElement) {
        updateCompositedCursorOverlay(state, scorePlaybackBeats, liveGrandStaffPlaybackBeats);
    } else {
        drawScoreCursor(context, state, width, height, scorePlaybackBeats, palette);
    }

    drawAnalysis(state);
    ensureAnimation(state, scorePlaybackBeats, liveGrandStaffPlaybackBeats);
}

function getGrandStaffPalette(state) {
    return state.isLightMode ? lightGrandStaffPalette : darkGrandStaffPalette;
}

function drawScoreOverlay(context, state, width, height, staffSpace, palette) {
    const overlay = state.scoreOverlay;
    if (!overlay) {
        return;
    }

    drawPlayedBars(context, state, height, staffSpace, palette);
    if (overlay.cursor) {
        drawLine(context, overlay.cursor, width, height, staffSpace, palette);
    }
    for (const note of overlay.notes ?? []) {
        drawNote(context, note, width, height, staffSpace, undefined, undefined, palette);
    }
    drawLedgerLines(context, { lines: overlay.ledgerLines ?? [] }, width, height, staffSpace, palette);
    for (const wrongKey of overlay.wrongKeys ?? []) {
        drawWrongKey(context, wrongKey, width, height, staffSpace, palette);
    }
}

// A wrong key as a wrong-pitch grade: its head, cross and ledger lines in the wrong-pitch color, after its sign, right of the
// column of the note it was graded against so that note's own head stays readable.
function drawWrongKey(context, wrongKey, width, height, staffSpace, palette) {
    const color = palette.verdictColors[wrongPitchVerdict];
    const radiusX = staffSpace * noteHeadWidthInStaffSpaces / 2;
    const y = mapY(wrongKey.y, height);
    const gradedHead = wrongKey.isBesideWholeNote ? wholeNoteHead : filledNoteHead;
    let left = mapX(wrongKey.x, width) + (staffSpace * (gradedHead.offsetX + gradedHead.radiusX)) +
        Math.max(wrongKeyMinimumGapPixels, staffSpace * wrongKeyAirInStaffSpaces);
    if (wrongKey.accidental) {
        const signs = getSigns(wrongKey.accidental);
        context.fillStyle = color;
        drawSigns(context, signs, left, y, staffSpace);
        left += (signs.width * staffSpace) +
            Math.max(wrongKeyMinimumGapPixels, staffSpace * wrongKeyAccidentalGapInStaffSpaces);
    }

    const headX = left + radiusX;
    if (wrongKey.ledgerLineYs?.length) {
        const halfWidth = staffSpace * ledgerLineWidthInStaffSpaces / 2;
        context.strokeStyle = color;
        context.lineWidth = getRuledLineWidth(staffSpace);
        context.beginPath();
        for (const ledgerY of wrongKey.ledgerLineYs) {
            const lineY = mapY(ledgerY, height);
            context.moveTo(headX - halfWidth, lineY);
            context.lineTo(headX + halfWidth, lineY);
        }
        context.stroke();
    }

    context.fillStyle = color;
    context.strokeStyle = color;
    context.beginPath();
    context.ellipse(
        headX, y, radiusX, staffSpace * noteHeadHeightInStaffSpaces / 2, noteHeadRotationRadians, 0, Math.PI * 2);
    context.fill();
    drawGradeMark(context, getGradeMark(wrongPitchVerdict, headX + radiusX, y, staffSpace));
}

function drawPlayedBars(context, state, height, staffSpace, palette) {
    for (const bar of state.scoreOverlay.playedBars ?? []) {
        const color = bar.isWrongPitch ? palette.wrongPlayedBar : palette.playedBar;
        const [x0, top, bandWidth, barHeight] = getPlayedBarBand(bar, state);
        const x1 = x0 + bandWidth;
        const y = mapY(bar.y, height);
        // A key still held arrives with its bar reaching to its barline, and the bar grows to the cursor here, a frame at a
        // time, from the clock that moves the cursor, so holding a key costs no overlay rebuilt and sent from C# per tick.
        // With no clock (the run is over) it stands at its full length.
        const isGrowing = isGrowingPlayedBar(bar) && state.elapsedColumn !== undefined;
        drawPlayedBarBand(
            context, bar, x0, isGrowing ? state.elapsedColumn / state.scoreCanvasPixelRatio : x1, state, palette);
        context.fillStyle = color;
        if (bar.hasStart) {
            context.fillRect(x0 - playedBarEdgeWidth / 2, top, playedBarEdgeWidth, barHeight);
        }
        if (bar.hasEnd) {
            context.fillRect(x1 - playedBarEdgeWidth / 2, top, playedBarEdgeWidth, barHeight);
        }
        drawPlayedBarLedgerLines(context, bar, x0, height, staffSpace, color);
        drawPlayedBarAccidental(context, bar.accidental, x0, y, staffSpace, color);
    }
}

// The whole band of a played bar, from its press to its release or, while its key is held, to its barline.
function getPlayedBarBand(bar, state) {
    const { scoreCanvasWidth: width, scoreCanvasHeight: height } = state;
    const staffSpace = getCachedStaffSpace(state, height);
    const barHeight = Math.max(
        playedBarMinimumHeightPixels,
        Math.min(staffSpace * playedBarHeightInStaffSpaces, (staffSpace / 2) - playedBarNeighbourGapPixels));
    const x0 = mapX(bar.x0, width);
    return [x0, mapY(bar.y, height) - barHeight / 2, mapX(bar.x1, width) - x0, barHeight];
}

// The band of a played bar between two pixel positions.
function drawPlayedBarBand(context, bar, left, right, state, palette) {
    const [x, y, width, height] = getPlayedBarBand(bar, state);
    const x0 = Math.max(x, left);
    const x1 = Math.min(x + width, right);
    if (x1 > x0) {
        context.fillStyle = bar.isWrongPitch ? palette.wrongPlayedBarBand : palette.playedBarBand;
        context.fillRect(x0, y, x1 - x0, height);
    }
}

// A key off the staff brings the ledger lines of its pitch, in the bar's colour so they read as part of the bar.
function drawPlayedBarLedgerLines(context, bar, x0, height, staffSpace, color) {
    if (!bar.ledgerLineYs?.length) {
        return;
    }

    const halfWidth = staffSpace * ledgerLineWidthInStaffSpaces / 2;
    context.strokeStyle = color;
    context.lineWidth = getRuledLineWidth(staffSpace);
    context.beginPath();
    for (const ledgerY of bar.ledgerLineYs) {
        const y = mapY(ledgerY, height);
        context.moveTo(x0 - halfWidth, y);
        context.lineTo(x0 + halfWidth, y);
    }
    context.stroke();
}

// A wrong key whose line or space alone would read as another pitch brings its sign, as a note's accidental is drawn, ending
// just clear of the press edge on any canvas height.
function drawPlayedBarAccidental(context, accidental, x0, y, staffSpace, color) {
    if (!accidental) {
        return;
    }

    const signs = getSigns(accidental);
    const inkRight = x0 - (playedBarEdgeWidth / 2) - playedBarAccidentalGapPixels;
    context.fillStyle = color;
    drawSigns(context, signs, inkRight - (signs.width * staffSpace), y, staffSpace);
}

function isGrowingPlayedBar(bar) {
    return Number.isFinite(bar.growStartBeat) && Number.isFinite(bar.growEndBeat);
}

function drawScoreNoteSelection(context, state, scene, width, height, selectedAddress, staffSpace, palette) {
    if (!isScoreNoteAddress(selectedAddress)) {
        return;
    }

    const selectedNote = getSelectedScoreNote(state, scene, selectedAddress);
    if (!selectedNote) {
        return;
    }

    const head = getNoteHead(selectedNote);
    context.strokeStyle = palette.scoreNoteSelection;
    context.lineWidth = 3;
    context.beginPath();
    context.ellipse(
        mapX(selectedNote.x, width) + (staffSpace * head.offsetX),
        mapY(selectedNote.y, height),
        (staffSpace * head.radiusX) + 5,
        (staffSpace * head.radiusY) + 5,
        head.rotation,
        0,
        Math.PI * 2);
    context.stroke();
}

function getSelectedScoreNote(state, scene, selectedAddress) {
    if (state.cachedSelectedNoteScene === scene
        && scoreNoteAddressesEqual(state.cachedSelectedNoteAddress, selectedAddress)) {
        return state.cachedSelectedNote;
    }

    const selectedNote = scene.notes.find(note => scoreNoteAddressesEqual(note.address, selectedAddress));
    state.cachedSelectedNoteScene = scene;
    state.cachedSelectedNoteAddress = selectedAddress;
    state.cachedSelectedNote = selectedNote;
    return selectedNote;
}

function isScoreNoteAddress(address) {
    return address
        && Number.isInteger(address.measureIndex)
        && Number.isInteger(address.noteIndex);
}

function scoreNoteAddressesEqual(first, second) {
    return isScoreNoteAddress(first)
        && isScoreNoteAddress(second)
        && first.measureIndex === second.measureIndex
        && first.noteIndex === second.noteIndex;
}

function prepareScoreLayer(state, width, height, pixelRatio) {
    const preparedLayer = state.preparedScorePage?.layer;
    if (matchesPreparedScoreLayer(preparedLayer, width, height, pixelRatio, state.isLightMode, state.showBeatLines)) {
        return preparedLayer.bitmap;
    }

    const layer = state.scoreLayerCanvas;
    if (!state.scoreLayerDirty
        && state.scoreLayerWidth === width
        && state.scoreLayerHeight === height
        && state.scoreLayerPixelRatio === pixelRatio) {
        return layer;
    }

    paintScoreLayer(layer, state, width, height, pixelRatio);
    state.scoreLayerDirty = false;
    state.scoreLayerWidth = width;
    state.scoreLayerHeight = height;
    state.scoreLayerPixelRatio = pixelRatio;
    return layer;
}

function matchesPreparedScoreLayer(layer, width, height, pixelRatio, isLightMode, showBeatLines) {
    // Layout can round the fitted CSS height by a fraction of a pixel.
    return layer?.width === width && Math.abs(layer.height - height) < preparedScoreHeightTolerancePixels &&
        layer.pixelRatio === pixelRatio && layer.isLightMode === isLightMode && layer.showBeatLines === showBeatLines;
}

function paintScoreLayer(layer, state, width, height, pixelRatio) {
    // Assigning even the same dimensions clears the bitmap and resets the entire drawing context.
    sizeCanvas(layer, width, height, pixelRatio);
    setThinnestLine(pixelRatio);
    const context = layer.getContext("2d");
    if (state.liveMeasurePayloads) {
        paintLiveMeasureTiles(context, layer, state, width, height, pixelRatio);
        return;
    }
    context.clearRect(0, 0, layer.width, layer.height);
    context.save();
    context.setTransform(pixelRatio, 0, 0, pixelRatio, 0, 0);
    drawGrandStaff(context, state, width, height);
    context.restore();
}

// Layout still sees the entire row, including notes on both sides of each barline. The
// resolved geometry determines which pixel tiles need repainting, including any neighbor
// whose labels, accidentals or ties changed when a new key was played.
function paintLiveMeasureTiles(context, layer, state, width, height, pixelRatio) {
    const { scene } = state;
    const staffSpace = getCachedStaffSpace(state, height);
    placeShiftedHeads(scene, width, staffSpace);
    ledgerLineCache.delete(scene);
    const clefRight = Math.max(...scene.glyphs.filter(glyph => glyph.kind === clefGlyphKind).map(glyph =>
        mapX(glyph.x, width) + (getSigns(glyph.text).width - clefLeftReachInStaffSpaces) * staffSpace));
    const signaturePlaces = getSignaturePlaces(scene, clefRight, width, staffSpace);
    const accidentalPlaces = getAccidentalPlaces(scene, width, height, staffSpace, signaturePlaces);
    const textFits = getTextFits(context, scene, width, height, accidentalPlaces);
    const layout = { staffSpace, signaturePlaces, accidentalPlaces, textFits };
    const baseLines = scene.lines.filter(line => line.kind !== ledgerLineKind);
    const baseGlyphs = scene.glyphs.filter(glyph => glyph.kind !== accidentalGlyphKind);
    const baseKey = JSON.stringify([width, height, pixelRatio, state.isLightMode, state.showBeatLines, baseLines, baseGlyphs]);
    const previousTiles = state.liveLayerTiles?.baseKey === baseKey ? state.liveLayerTiles.keys : [];
    const count = defaultScoreCursorVisibleMeasureCount;
    // Clip at backing-store pixel boundaries so staff rules have no antialiased seams.
    const boundaries = [0];
    for (let index = 1; index < count; index++) {
        const x = mapX(scoreCursorX0 + (scoreCursorX1 - scoreCursorX0) * index / count, width);
        boundaries.push(Math.round(x * pixelRatio) / pixelRatio);
    }
    boundaries.push(layer.width / pixelRatio);
    const tiles = Array.from({ length: count }, (_, index) => ({
        left: boundaries[index], right: boundaries[index + 1], notes: [], glyphs: [], lines: [], ties: [],
    }));
    const assign = (item, collection, left, right) => {
        for (const tile of tiles) {
            if (right >= tile.left && left <= tile.right) {
                tile[collection].push(item);
            }
        }
    };
    for (const note of scene.notes) {
        const x = mapX(note.x, width);
        // Include stems, flags, dots, and a little antialiasing room around the head.
        const reach = staffSpace * Math.max(4, noteFlagWidthInStaffSpaces + 2) + 2;
        let left = x - reach;
        let right = x + reach;
        if (Number.isFinite(note.dotAnchorX)) {
            right = Math.max(right, mapX(note.dotAnchorX, width) + reach);
        }
        if (Number.isFinite(note.durationEndX)) {
            right = Math.max(right, mapX(note.durationEndX, width) + 2);
        }
        const fit = textFits.get(note);
        if (Number.isFinite(note.labelY) && !fit?.isLabelHidden && note.label) {
            const labelX = x + (fit?.labelOffset ?? 0);
            const labelWidth = measureAnnotation(context, getNameFont(noteLabelFontSizePixels * getNameScale(note, fit)), note.label).width;
            left = Math.min(left, labelX - labelWidth / 2 - 2);
            right = Math.max(right, labelX + labelWidth / 2 + 2);
        }
        assign(note, "notes", left, right);
    }
    for (const glyph of scene.glyphs) {
        if (glyph.kind === accidentalGlyphKind) {
            const place = accidentalPlaces.get(glyph);
            const x = mapX(glyph.x, width);
            const reach = getSigns(glyph.text).width * staffSpace / 2;
            assign(glyph, "glyphs", (place?.box.left ?? x - reach) - 2, (place?.box.right ?? x + reach) + 2);
        }
    }
    for (const line of scene.lines) {
        if (line.kind === ledgerLineKind) {
            const x = mapX((line.x0 + line.x1) / 2, width);
            assign(line, "lines", x - 2 * staffSpace - 2, x + 3 * staffSpace + 2);
        }
    }
    for (const tie of scene.ties ?? []) {
        const x0 = mapX(tie.x0, width);
        const x1 = mapX(tie.x1, width);
        assign(tie, "ties", Math.min(x0, x1) - 2, Math.max(x0, x1) + 2);
    }

    const keys = [];
    context.save();
    context.setTransform(pixelRatio, 0, 0, pixelRatio, 0, 0);
    for (const [index, tile] of tiles.entries()) {
        const key = JSON.stringify([tile.notes.map(note => [note, textFits.get(note)]),
            tile.glyphs.map(glyph => [glyph, accidentalPlaces.get(glyph)]), tile.lines, tile.ties]);
        keys.push(key);
        if (previousTiles[index] === key) {
            continue;
        }

        const tileScene = { ...scene, notes: tile.notes, glyphs: [...baseGlyphs, ...tile.glyphs],
            lines: [...baseLines, ...tile.lines], ties: tile.ties };
        context.save();
        context.beginPath();
        context.rect(tile.left, 0, tile.right - tile.left, layer.height / pixelRatio);
        context.clip();
        context.clearRect(tile.left, 0, tile.right - tile.left, layer.height / pixelRatio);
        drawGrandStaff(context, { ...state, scene: tileScene }, width, height, layout);
        context.restore();
    }
    context.restore();
    state.liveLayerTiles = { baseKey, keys };
}

function drawGrandStaff(context, state, width, height, preparedLayout) {
    const { scene } = state;
    const staffSpace = preparedLayout?.staffSpace ?? getCachedStaffSpace(state, height);
    if (!preparedLayout) {
        placeShiftedHeads(scene, width, staffSpace);
        ledgerLineCache.delete(scene);
    }
    const palette = getGrandStaffPalette(state);
    if (palette.background) {
        context.fillStyle = palette.background;
        context.fillRect(0, 0, width, height);
    }
    if (scene.lengthBars?.length) {
        drawLengthBars(context, scene.lengthBars, width, height, staffSpace, palette);
    }
    for (let index = 0; index < scene.lines.length; index += 1) {
        const line = scene.lines[index];
        if (line.kind === ledgerLineKind || (line.kind === beatLineKind && !state.showBeatLines)) {
            continue;
        }

        if (line.kind === beatLineKind && !scene.shouldClipNotesAtClefs) {
            index = drawScoreBeatLines(context, scene, index, width, height, staffSpace, palette);
            continue;
        }

        if (isRepeatSign(line)) {
            drawRepeatSign(context, line, scene, width, height, staffSpace, palette);
            continue;
        }

        if (line.kind === finalBarlineKind) {
            drawFinalBarline(context, line, scene, width, height, staffSpace, palette);
            continue;
        }

        drawLine(context, line, width, height, staffSpace, palette);
    }

    let clefRight;
    for (const glyph of scene.glyphs) {
        if (glyph.kind !== clefGlyphKind) {
            continue;
        }

        const glyphRight = drawGlyph(context, glyph, width, height, palette, staffSpace);
        clefRight = Math.max(clefRight ?? glyphRight, glyphRight);
    }

    const shouldClipNoteElements = scene.shouldClipNotesAtClefs && Number.isFinite(clefRight);
    if (shouldClipNoteElements) {
        const clefGap = 8;
        const noteAreaX0 = Math.max(clefRight + clefGap, mapX(scoreCursorX0, width));
        context.save();
        context.beginPath();
        context.rect(noteAreaX0, 0, Math.max(0, width - noteAreaX0), height);
        context.clip();
    }

    const signaturePlaces = preparedLayout?.signaturePlaces ?? getSignaturePlaces(scene, clefRight, width, staffSpace);
    const accidentalPlaces = preparedLayout?.accidentalPlaces ?? getAccidentalPlaces(scene, width, height, staffSpace, signaturePlaces);
    for (const glyph of scene.glyphs) {
        if (glyph.kind !== clefGlyphKind) {
            const place = signaturePlaces.get(glyph) ?? accidentalPlaces.get(glyph);
            drawGlyph(context, glyph, width, height, palette, staffSpace, place);
        }
    }

    const gracePlaces = getGracePlaces(scene, accidentalPlaces, signaturePlaces, width, height, staffSpace);

    // Under the ties and notes: a ring never covers the notation it surrounds.
    drawReviewMarks(context, scene, accidentalPlaces, width, height, staffSpace, palette);

    for (const tie of scene.ties ?? []) {
        drawTie(context, tie, width, height, staffSpace, palette);
    }

    for (const slur of scene.slurs ?? []) {
        drawSlur(context, slur, gracePlaces, width, height, staffSpace, palette);
    }

    for (const arpeggioMark of scene.arpeggioMarks ?? []) {
        drawArpeggioMark(context, arpeggioMark, accidentalPlaces, width, height, staffSpace, palette);
    }

    for (const bracket of scene.endingBrackets ?? []) {
        drawEndingBracket(context, bracket, scene, width, height, staffSpace, palette);
    }

    if (scene.directions?.length > 0) {
        drawDirections(context, scene, width, height, staffSpace, palette);
    }

    for (const bracket of scene.tupletBrackets ?? []) {
        drawTupletBracket(context, bracket, width, height, staffSpace, palette);
    }

    // Beams go over the stems and under every notehead: a middle note of a slanted group is not guaranteed to clear
    // the beam, and a head the beam runs through must still read as a head.
    const textFits = preparedLayout?.textFits ?? getTextFits(context, scene, width, height);
    for (const note of scene.notes) {
        if (!note.isActive) {
            drawNoteBody(context, note, width, height, staffSpace, undefined, textFits.get(note), palette);
        }
    }
    for (const beam of scene.beams ?? []) {
        drawBeam(context, beam, accidentalPlaces, width, height, staffSpace, palette);
    }
    for (const note of scene.notes) {
        if (note.isActive) {
            drawNoteBody(context, note, width, height, staffSpace, undefined, textFits.get(note), palette);
        }
    }
    for (const note of scene.notes) {
        if (!note.isActive) {
            drawNoteHead(context, note, width, height, staffSpace, undefined, palette);
        }
    }
    for (const note of scene.notes) {
        if (note.isActive) {
            drawNoteHead(context, note, width, height, staffSpace, undefined, palette);
        }
    }
    drawLedgerLines(context, scene, width, height, staffSpace, palette);
    for (const place of gracePlaces) {
        drawGraceGroup(context, place, height, staffSpace, palette);
    }

    if (shouldClipNoteElements) {
        context.restore();
    }
}

// A length bar's frame, its taller start mark at a press's start, and the fill inset in the frame. Open ends have no
// inset on that edge.
function getLengthBarRectangles(bar, width, height, staffSpace) {
    const barHeight = staffSpace * lengthBarHeightInStaffSpaces;
    const startHeight = staffSpace * lengthBarStartHeightInStaffSpaces;
    const halfFrame = lengthBarFrameWidth / 2;
    const halfStart = lengthBarStartWidth / 2;
    const x0 = mapX(bar.x0, width);
    const x1 = mapX(bar.x1, width);
    const y = mapY(bar.y, height);
    const top = y - barHeight / 2;
    const endInset = bar.hasEnd ? halfFrame : 0;
    const startInset = bar.hasStart ? halfStart : 0;
    const innerWidth = x1 - x0 - startInset - endInset;
    return {
        frame: [x0, top - halfFrame, x1 - x0 + endInset, barHeight + lengthBarFrameWidth],
        start: bar.hasStart ? [x0 - halfStart, y - startHeight / 2, lengthBarStartWidth, startHeight] : undefined,
        fill: innerWidth > 0 && barHeight > lengthBarFrameWidth
            ? [x0 + startInset, top + halfFrame, innerWidth, barHeight - lengthBarFrameWidth]
            : undefined,
    };
}

function drawLengthBars(context, bars, width, height, staffSpace, palette) {
    for (const bar of bars) {
        const [fill, alternateFill, frame] = palette.lengthBarColors[bar.pitchClass] ?? palette.lengthBarColors[0];
        const rectangles = getLengthBarRectangles(bar, width, height, staffSpace);

        context.fillStyle = frame;
        context.fillRect(...rectangles.frame);
        if (rectangles.start) {
            context.fillRect(...rectangles.start);
        }

        if (rectangles.fill) {
            context.fillStyle = bar.usesAlternateFill ? alternateFill : fill;
            context.fillRect(...rectangles.fill);
        }
    }
}

// Lights the bars of the notes playing at the beat by blending the palette's tint over what the static layer drew
// there, so the staff lines and notes on a bar keep their own ink. The frame and start mark are one path, filled once,
// so the blend does not land twice where they overlap.
function drawPlayingLengthBars(context, bars, width, height, scorePlaybackBeats, staffSpace, palette) {
    const operation = context.globalCompositeOperation;
    context.globalCompositeOperation = palette.playingLengthBarBlend;
    for (const bar of bars) {
        if (!isPlayingAt(bar, scorePlaybackBeats)) {
            continue;
        }

        const rectangles = getLengthBarRectangles(bar, width, height, staffSpace);
        context.fillStyle = palette.playingLengthBarColors[bar.pitchClass] ?? palette.playingLengthBarColors[0];
        context.beginPath();
        context.rect(...rectangles.frame);
        if (rectangles.start) {
            context.rect(...rectangles.start);
        }
        context.fill();
    }
    context.globalCompositeOperation = operation;
}

// The device-pixel column up to which the playing bars are filled: the cursor's, or an edge of the canvas when the cursor
// is not on this row. Whole columns leave no seam between what one frame filled and the next.
function getElapsedColumn(state, scorePlaybackBeats) {
    const width = state.scoreCanvasWidth;
    const x = mapX(getScoreCursorX(state.scoreCursor, scorePlaybackBeats), width);
    return Math.round(Math.min(Math.max(x, 0), width) * state.scoreCanvasPixelRatio);
}

// Blends the palette's elapsed tint over the playing bars between two pixel positions.
function tintElapsedLengthBars(context, state, left, right) {
    const palette = getGrandStaffPalette(state);
    tintOutlines(
        context,
        getPlayingLengthBarOutlines(state),
        left,
        right,
        palette.elapsedLengthBarBlend,
        palette.elapsedLengthBarColor);
}

// Blends a tint over the outlines between two pixel positions. They are one path, filled once, so the blend does not land
// twice where a bar overlaps its start mark or a bar a step away.
function tintOutlines(context, outlines, left, right, blend, color) {
    const operation = context.globalCompositeOperation;
    context.globalCompositeOperation = blend;
    context.fillStyle = color;
    context.beginPath();
    for (const [x, y, width, height] of outlines) {
        const x0 = Math.max(x, left);
        const x1 = Math.min(x + width, right);
        if (x1 > x0) {
            context.rect(x0, y, x1 - x0, height);
        }
    }
    context.fill();
    context.globalCompositeOperation = operation;
}

function getPlayingLengthBarOutlines(state) {
    return state.playingLengthBars.flatMap(bar => getLengthBarOutlines(state, bar));
}

// The frame of a bar, and its start mark when it has one.
function getLengthBarOutlines(state, bar) {
    const { scoreCanvasWidth: width, scoreCanvasHeight: height } = state;
    const { frame, start } = getLengthBarRectangles(bar, width, height, getCachedStaffSpace(state, height));
    return start ? [frame, start] : [frame];
}

// Fills the playing bars, and grows the held keys' bars, on to the cursor. The canvas is otherwise unchanged since its last
// full draw, so a frame costs one small copy: the columns the cursor passed, from a layer that already holds them filled.
// False when the cursor went back (a repeat within one held note), which only a full draw can show.
function advanceElapsedBars(state, scorePlaybackBeats) {
    const hasElapsingBars = state.playingLengthBars.length > 0 || state.growingPlayedBars.length > 0;
    if (!hasElapsingBars || !Number.isFinite(scorePlaybackBeats)) {
        return true;
    }

    const column = getElapsedColumn(state, scorePlaybackBeats);
    if (column <= state.elapsedColumn) {
        return column === state.elapsedColumn;
    }

    state.elapsedLayerRegion ??= paintElapsedLayer(state);
    const { top, bottom } = state.elapsedLayerRegion;
    copyFromElapsedLayer(state, state.elapsedColumn, top, column, bottom);
    state.elapsedColumn = column;
    return true;
}

// Copies a part of the elapsed layer, given in the canvas's device pixels, to its place on the canvas.
function copyFromElapsedLayer(state, left, top, right, bottom) {
    const { elapsedLayerRegion: region, scoreCanvasPixelRatio: pixelRatio } = state;
    const x = Math.max(region.left, left);
    const y = Math.max(region.top, top);
    const width = Math.min(region.right, right) - x;
    const height = Math.min(region.bottom, bottom) - y;
    if (width > 0 && height > 0) {
        const context = state.canvas.getContext("2d");
        context.setTransform(1, 0, 0, 1, 0, 0);
        context.drawImage(
            state.elapsedLayerCanvas, x - region.left, y - region.top, width, height, x, y, width, height);
        context.setTransform(pixelRatio, 0, 0, pixelRatio, 0, 0);
    }
}

// Copies the part of these bars ahead of the cursor from the canvas, filled in the order a full draw does it, and returns
// where it is in device pixels.
function paintElapsedLayer(state) {
    const { scoreCanvasWidth, elapsedColumn } = state;
    const left = elapsedColumn / state.scoreCanvasPixelRatio;
    const outlines = [
        ...getPlayingLengthBarOutlines(state),
        ...state.growingPlayedBars.map(bar => getPlayedBarBand(bar, state)),
    ];
    return paintOnElapsedLayer(state, outlines, elapsedColumn, context => {
        const palette = getGrandStaffPalette(state);
        for (const bar of state.growingPlayedBars) {
            drawPlayedBarBand(context, bar, left, scoreCanvasWidth, state, palette);
        }
        tintElapsedLengthBars(context, state, left, scoreCanvasWidth);
    });
}

// Copies the part of the canvas that holds the outlines, from a device-pixel column on, to the elapsed layer, lets `paint`
// fill them there in the canvas's own coordinates, and returns where the part is in device pixels.
function paintOnElapsedLayer(state, outlines, firstColumn, paint) {
    const { canvas, scoreCanvasPixelRatio: pixelRatio } = state;
    const region = {
        left: Math.max(
            firstColumn,
            Math.floor(Math.min(...outlines.map(([x]) => x)) * pixelRatio)),
        top: Math.max(0, Math.floor(Math.min(...outlines.map(([, y]) => y)) * pixelRatio)),
        right: Math.min(
            canvas.width,
            Math.ceil(Math.max(...outlines.map(([x, , width]) => x + width)) * pixelRatio)),
        bottom: Math.min(
            canvas.height,
            Math.ceil(Math.max(...outlines.map(([, y, , height]) => y + height)) * pixelRatio)),
    };
    const layer = state.elapsedLayerCanvas ??= document.createElement("canvas");
    layer.width = Math.max(0, region.right - region.left);
    layer.height = Math.max(0, region.bottom - region.top);
    if (layer.width > 0 && layer.height > 0) {
        const context = layer.getContext("2d");
        context.drawImage(canvas, -region.left, -region.top);
        context.setTransform(pixelRatio, 0, 0, pixelRatio, -region.left, -region.top);
        paint(context);
    }

    return region;
}

// The length bars the learner's keys play in an exercise that waits for them (GrandStaffLengthBarFill in C#). There is no
// cursor to fill them behind, so each has a device-pixel column of its own that follows the audio clock from its press.
function getPressedLengthBars(state, frameTimestamp) {
    const fills = state.scoreOverlay?.lengthBarFills ?? [];
    if (fills.length === 0) {
        return [];
    }

    const audioTime = getAudioTime(frameTimestamp);
    return fills.map(fill => {
        const bar = state.scene.lengthBars[fill.lengthBarIndex];
        const outlines = getLengthBarOutlines(state, bar);
        const [x, , width] = outlines[0];
        const pressedBar = { fill, bar, outlines, endColumn: Math.ceil((x + width) * state.scoreCanvasPixelRatio) };
        return { ...pressedBar, column: getPressedColumn(state, pressedBar, audioTime) };
    });
}

function getPressedColumn(state, { fill, bar, endColumn }, audioTime) {
    const time = fill.releasedSeconds ?? audioTime ?? fill.startSeconds;
    if (time >= fill.endSeconds) {
        return endColumn;
    }

    const progress = Math.max(0, (time - fill.startSeconds) / (fill.endSeconds - fill.startSeconds));
    const x = mapX(bar.x0 + (progress * (bar.x1 - bar.x0)), state.scoreCanvasWidth);
    return Math.round(x * state.scoreCanvasPixelRatio);
}

function isHeld({ fill }) {
    return !Number.isFinite(fill.releasedSeconds);
}

function isFilling(pressedBar) {
    return isHeld(pressedBar) && pressedBar.column < pressedBar.endColumn;
}

// A held key lights its whole bar, as in playback. The light goes out with the key, as it would drown the color of the
// note's verdict.
function lightPressedLengthBars(context, state, palette) {
    for (const { bar, outlines } of state.pressedLengthBars.filter(isHeld)) {
        tintOutlines(
            context,
            outlines,
            0,
            state.scoreCanvasWidth,
            palette.playingLengthBarBlend,
            palette.playingLengthBarColors[bar.pitchClass]);
    }
}

// Tints how long each released key was held. The held keys' bars are painted full on the elapsed layer and what is filled
// so far is copied from there; the frames until the next full draw copy the rest, a few columns at a time.
function fillPressedLengthBars(context, state, palette) {
    for (const { outlines, column } of state.pressedLengthBars.filter(pressedBar => !isHeld(pressedBar))) {
        const right = column / state.scoreCanvasPixelRatio;
        tintOutlines(context, outlines, 0, right, palette.heldLengthBarBlend, palette.heldLengthBarColor);
    }

    const heldBars = state.pressedLengthBars.filter(isHeld);
    if (heldBars.length === 0) {
        return;
    }

    const outlines = heldBars.flatMap(pressedBar => pressedBar.outlines);
    state.elapsedLayerRegion = paintOnElapsedLayer(state, outlines, 0, layerContext => tintOutlines(
        layerContext, outlines, 0, state.scoreCanvasWidth, palette.elapsedLengthBarBlend, palette.elapsedLengthBarColor));
    for (const { outlines: barOutlines, column } of heldBars) {
        copyPressedColumns(state, barOutlines, 0, column);
    }
}

function advancePressedLengthBars(state, frameTimestamp) {
    if (!state.pressedLengthBars.some(isFilling)) {
        return;
    }

    const audioTime = getAudioTime(frameTimestamp);
    for (const pressedBar of state.pressedLengthBars) {
        const column = getPressedColumn(state, pressedBar, audioTime);
        if (column > pressedBar.column) {
            copyPressedColumns(state, pressedBar.outlines, pressedBar.column, column);
            pressedBar.column = column;
        }
    }
}

// Outline by outline, so a copy never takes along the edge of a bar beside this one, which may be filled less far.
function copyPressedColumns(state, outlines, fromColumn, toColumn) {
    const pixelRatio = state.scoreCanvasPixelRatio;
    for (const [x, y, width, height] of outlines) {
        copyFromElapsedLayer(
            state,
            Math.max(fromColumn, Math.floor(x * pixelRatio)),
            Math.floor(y * pixelRatio),
            Math.min(toColumn, Math.ceil((x + width) * pixelRatio)),
            Math.ceil((y + height) * pixelRatio));
    }
}

// Whether a note or its length bar sounds at the beat: from its onset up to, not including, its end.
function isPlayingAt(item, beats) {
    return Number.isFinite(item.scoreOnsetBeats)
        && Number.isFinite(item.scoreEndBeats)
        && beats >= item.scoreOnsetBeats
        && beats < item.scoreEndBeats;
}

// Score beat guides are consecutive in the scene. Stroke the run together on a static layer redraw.
function drawScoreBeatLines(context, scene, index, width, height, staffSpace, palette) {
    const { lines } = scene;
    const signs = lines.filter(isRepeatSign).map(line => getRepeatSignShape(line, scene, width, staffSpace));
    const isBesideASign = x => signs.some(sign =>
        x > sign.left - beatLineRepeatSignClearancePixels && x < sign.right + beatLineRepeatSignClearancePixels);
    context.strokeStyle = palette.beatLine;
    context.lineWidth = 1;
    context.beginPath();
    do {
        const line = lines[index];
        const x = mapX(line.x0, width);
        if (!isBesideASign(x)) {
            context.moveTo(x, mapY(line.y0, height));
            context.lineTo(x, mapY(line.y1, height));
        }
        index += 1;
    } while (lines[index]?.kind === beatLineKind);
    context.stroke();
    return index - 1;
}

// Draws the review-mark halos of a finished exercise: one ring per prompt per staff (notes sharing reviewMarkGroup, so a
// chord gets one ring around its whole stack), none for a clean note. The scene only carries marks in Review.
function drawReviewMarks(context, scene, accidentalPlaces, width, height, staffSpace, palette) {
    const groups = new Map();
    scene.notes.forEach((note, index) => {
        const style = palette.reviewMarkStyles.get(note.reviewMark);
        if (!style) {
            return;
        }

        const key = Number.isInteger(note.reviewMarkGroup) ? note.reviewMarkGroup : `note-${index}`;
        const group = groups.get(key) ?? { style, indexes: [] };
        group.indexes.push(index);
        groups.set(key, group);
    });
    if (groups.size === 0) {
        return;
    }

    const inkBoxes = scene.notes.map(note => ({
        ...getReviewMarkInkBox(note, accidentalPlaces, width, height, staffSpace),
        hasHalo: palette.reviewMarkStyles.has(note.reviewMark),
    }));
    const fixedObstacles = getBarlineAndRestBoxes(scene, width, height, staffSpace);
    for (const group of groups.values()) {
        const members = new Set(group.indexes);
        drawReviewMarkHalo(
            context,
            group.style,
            group.indexes.map(index => inkBoxes[index]),
            [...fixedObstacles, ...inkBoxes.filter((_, index) => !members.has(index))],
            scene.bands ?? [],
            width,
            height,
            staffSpace);
    }
}

// Notation a ring or an accidental must stay off that is not another note: barlines (a first or last note sits only a few
// pixels from one) and rests, whose glyph is a narrow shape centered on its beat.
function getBarlineAndRestBoxes(scene, width, height, staffSpace) {
    const obstacles = [];
    for (const line of scene.lines) {
        if (isBarline(line)) {
            const { left, right } = getBarlineSpan(line, scene, width, staffSpace);
            obstacles.push({ sceneX: line.x0, left: left - 0.75, right: right + 0.75, top: Number.NEGATIVE_INFINITY, bottom: Number.POSITIVE_INFINITY, hasHalo: false });
        }
    }

    for (const glyph of scene.glyphs ?? []) {
        if (glyph.kind === restGlyphKind) {
            const x = mapX(glyph.x, width);
            const y = mapY(glyph.y, height);
            const { width: restWidth, top, bottom } = grandStaffMarks[glyph.text];
            obstacles.push({
                sceneX: glyph.x,
                left: x - (staffSpace * restWidth / 2),
                right: x + (staffSpace * restWidth / 2),
                top: y + (staffSpace * top),
                bottom: y + (staffSpace * bottom),
                hasHalo: false,
            });
        }
    }

    return obstacles;
}

// The ink of one note a halo has to respect: its head, plus its accidental, which belongs to the note, so the ring wraps it
// instead of cutting through it.
function getReviewMarkInkBox(note, accidentalPlaces, width, height, staffSpace) {
    const box = getHeadBox(note, width, height, staffSpace);
    for (const [glyph, { box: sign }] of accidentalPlaces) {
        if (glyph.noteX === note.x && glyph.y === note.y) {
            box.left = Math.min(box.left, sign.left);
            box.top = Math.min(box.top, sign.top);
            box.bottom = Math.max(box.bottom, sign.bottom);
            box.sign = sign;
        }
    }

    return box;
}

function getHeadBox(note, width, height, staffSpace) {
    const head = getNoteHead(note);
    const x = mapX(note.x, width) + (staffSpace * head.offsetX);
    const y = mapY(note.y, height);
    return {
        left: x - (staffSpace * head.radiusX),
        right: x + (staffSpace * head.radiusX),
        top: y - (staffSpace * head.radiusY),
        bottom: y + (staffSpace * head.radiusY),
    };
}

function drawReviewMarkHalo(context, style, memberBoxes, otherBoxes, bands, width, height, staffSpace) {
    const { color, lineWidth, dash } = style;
    const preferredPadding = Math.max(reviewMarkHaloMinimumPaddingPixels, staffSpace * reviewMarkHaloPaddingInStaffSpaces);
    // The ring has to clear the ink it surrounds, so its centerline never sits closer than half its stroke plus a hair.
    const minimumPadding = (lineWidth / 2) + 0.5;
    let left = Math.min(...memberBoxes.map(box => box.left));
    let right = Math.max(...memberBoxes.map(box => box.right));
    let top = Math.min(...memberBoxes.map(box => box.top));
    let bottom = Math.max(...memberBoxes.map(box => box.bottom));

    // Beside another note (a beamed eighth pair is only a notehead and a half apart) the ring stays off that note's head
    // and accidental, and when the neighbour has a ring of its own the two share the free space between them.
    let roomLeft = Number.POSITIVE_INFINITY;
    let roomRight = Number.POSITIVE_INFINITY;
    for (const other of otherBoxes) {
        if (other.bottom < top - preferredPadding || other.top > bottom + preferredPadding) {
            continue;
        }

        const share = other.hasHalo ? 2 : 1;
        if (other.left >= right) {
            roomRight = Math.min(roomRight, (other.left - right) / share);
        } else if (other.right <= left) {
            roomLeft = Math.min(roomLeft, (left - other.right) / share);
        }
    }

    const fit = room => Math.max(minimumPadding, Math.min(preferredPadding, room - (lineWidth / 2) - 0.5));
    left -= fit(roomLeft);
    right += fit(roomRight);
    top -= preferredPadding;
    bottom += preferredPadding;

    // The annotation strip is a hard boundary (lessons #23-#26): a ring never reaches into one, and never past the
    // canvas edge. A note sitting right on a strip gets a ring that stops short of it instead, hugging the head on that
    // side (the lowest treble note is only a few pixels above its strip), but it never draws over the head itself.
    const half = lineWidth / 2;
    const inkTop = Math.min(...memberBoxes.map(box => box.top));
    const inkBottom = Math.max(...memberBoxes.map(box => box.bottom));
    const centerY = (top + bottom) / 2;
    let lowestTop = 0;
    let highestBottom = Number.POSITIVE_INFINITY;
    for (const band of bands) {
        const bandTop = Math.min(mapY(band.y0, height), mapY(band.y1, height));
        const bandBottom = Math.max(mapY(band.y0, height), mapY(band.y1, height));
        if (right < mapX(band.x0, width) || left > mapX(band.x1, width)) {
            continue;
        }

        if (centerY <= bandTop) {
            highestBottom = Math.min(highestBottom, bandTop);
        } else if (centerY >= bandBottom) {
            lowestTop = Math.max(lowestTop, bandBottom);
        }
    }

    top = Math.max(top, lowestTop + half + reviewMarkStripGapPixels);
    bottom = Math.min(bottom, highestBottom - half - reviewMarkStripGapPixels);
    top = Math.min(top, inkTop - half);
    bottom = Math.max(bottom, inkBottom + half);
    top = Math.max(top, lowestTop + half + reviewMarkStripHardGapPixels);
    bottom = Math.min(bottom, highestBottom - half - reviewMarkStripHardGapPixels);

    // As round as the ring can be with the accidentals of a chord, which stand in columns, inside its corners.
    const signs = memberBoxes.flatMap(box => box.sign ?? []);
    const radius = getLargest(0, Math.min(right - left, bottom - top) / 2, value => signs.every(sign =>
        [sign.top - top, bottom - sign.bottom].every(fromEnd =>
            Math.hypot(Math.max(0, value - (sign.left - left)), Math.max(0, value - fromEnd)) <= Math.max(0, value - (lineWidth / 2)))));

    context.strokeStyle = color;
    context.lineWidth = lineWidth;
    context.setLineDash(dash);
    context.beginPath();
    context.roundRect(left, top, right - left, bottom - top, radius);
    context.stroke();
    context.setLineDash([]);
}

// The heads that stand beside their stem's column (GrandStaffHeadShift): a 2nd touches its stem from both sides, which is a
// distance on the staff and not in the scene's X. Everything the scene has at such a head's X goes with it.
function placeShiftedHeads(scene, width, staffSpace) {
    if (!scene.headShifts?.length) {
        return;
    }

    const pixelsPerSceneX = mapX(1, width) - mapX(0, width);
    const headWidth = 2 * getHeadReach(filledNoteHead) * staffSpace / pixelsPerSceneX;
    const wantedDistance = shift =>
        ((Math.abs(shift.distanceInStaffSpaces) * staffSpace) - getRuledLineWidth(staffSpace)) / pixelsPerSceneX;
    // Live chords can have hundreds of displaced heads in a single row. Index the mutable
    // X coordinates once so that each move only visits the notation at that position.
    const moveX = scene.shouldClipNotesAtClefs && scene.headShifts.length > 1
        ? createSceneXIndex(scene) : (from, to) => moveSceneX(scene, from, to);
    placeLiveColumns(scene, wantedDistance, headWidth, staffSpace / pixelsPerSceneX, moveX);
    for (const shift of scene.headShifts) {
        shift.sceneDistance ??= Math.abs(shift.x - shift.columnX);
        const room = Math.abs(shift.limitX - shift.columnX) - (shift.clearance ?? headWidth);
        const to = shift.columnX +
            (Math.sign(shift.distanceInStaffSpaces) * Math.min(wantedDistance(shift), Math.max(room, shift.sceneDistance)));
        if (Math.abs(to - shift.x) >= sameSceneX) {
            moveX(shift.x, to);
            shift.x = to;
        }
    }
}

// A chord played live stands where its keys were pressed, which can leave no room for a head on that side of its stem: the
// first one of all stands right behind a barline. The whole chord then moves the other way, as far as the next head is off.
function placeLiveColumns(scene, wantedDistance, headWidth, staffSpaceInSceneX, moveX) {
    const moves = new Map();
    for (const shift of scene.headShifts) {
        if (!Number.isFinite(shift.columnLimitX)) {
            continue;
        }

        shift.sceneColumnX ??= shift.columnX;
        const isAtBarline = scene.lines.some(line => isBarline(line) && Math.abs(line.x0 - shift.limitX) < sameSceneX);
        shift.clearance = isAtBarline ? (headWidth / 2) + (liveHeadBarlineGapInStaffSpaces * staffSpaceInSceneX) : headWidth;
        const missing = wantedDistance(shift) + shift.clearance - Math.abs(shift.limitX - shift.sceneColumnX);
        const available = Math.abs(shift.columnLimitX - shift.sceneColumnX) - headWidth;
        const move = -Math.sign(shift.distanceInStaffSpaces) * Math.max(0, Math.min(missing, available));
        // Both staves' chords of one moment move together.
        if (Math.abs(move) >= Math.abs(moves.get(shift.sceneColumnX)?.move ?? 0)) {
            moves.set(shift.sceneColumnX, { move, from: shift.columnX });
        }
    }

    const shiftsByColumn = Map.groupBy(scene.headShifts, shift => shift.sceneColumnX);
    for (const [sceneColumnX, { move, from }] of moves) {
        moveX(from, sceneColumnX + move);
        for (const shift of shiftsByColumn.get(sceneColumnX)) {
            shift.columnX = sceneColumnX + move;
        }
    }
}

function createSceneXIndex(scene) {
    const buckets = new Map();
    const bucketAt = x => Math.floor(x / sameSceneX);
    const add = entry => {
        const key = bucketAt(entry.x);
        if (!buckets.has(key)) {
            buckets.set(key, new Set());
        }
        buckets.get(key).add(entry);
    };
    const register = (items, ...keys) => {
        for (const item of items ?? []) {
            for (const key of keys) {
                if (Number.isFinite(item[key])) {
                    add({ x: item[key], set: to => { item[key] = to; } });
                }
            }
        }
    };
    register(scene.notes, "x", "dotAnchorX", "dotLimitX");
    register(scene.glyphs, "x", "noteX", "anchorX");
    register(scene.ties, "x0", "x1");
    register(scene.slurs, "x0", "x1");
    register(scene.beams, "x0", "x1");
    register(scene.graceGroups, "anchorX");
    for (const line of scene.lines) {
        if (line.kind === ledgerLineKind) {
            add({ x: (line.x0 + line.x1) / 2, set: (to, from) => {
                line.x0 += to - from;
                line.x1 += to - from;
                return (line.x0 + line.x1) / 2;
            } });
        }
    }

    return (from, to) => {
        const key = bucketAt(from);
        const matches = [];
        for (let nearby = key - 1; nearby <= key + 1; nearby++) {
            for (const entry of buckets.get(nearby) ?? []) {
                if (Math.abs(entry.x - from) < sameSceneX) {
                    matches.push(entry);
                }
            }
        }
        for (const entry of matches) {
            buckets.get(bucketAt(entry.x)).delete(entry);
            entry.x = entry.set(to, from) ?? to;
            add(entry);
        }
    };
}

function moveSceneX(scene, from, to) {
    const move = (items, ...keys) => {
        for (const item of items ?? []) {
            for (const key of keys) {
                if (Number.isFinite(item[key]) && Math.abs(item[key] - from) < sameSceneX) {
                    item[key] = to;
                }
            }
        }
    };
    move(scene.notes, "x", "dotAnchorX", "dotLimitX");
    move(scene.glyphs, "x", "noteX", "anchorX");
    move(scene.ties, "x0", "x1");
    move(scene.slurs, "x0", "x1");
    move(scene.beams, "x0", "x1");
    move(scene.graceGroups, "anchorX");
    for (const line of scene.lines) {
        if (line.kind === ledgerLineKind && Math.abs(((line.x0 + line.x1) / 2) - from) < sameSceneX) {
            line.x0 += to - from;
            line.x1 += to - from;
        }
    }
}

const ledgerLineCache = new WeakMap();

function getLedgerLines(scene, width, height, staffSpace) {
    const cached = ledgerLineCache.get(scene);
    if (cached?.width === width && cached.height === height && cached.staffSpace === staffSpace) {
        return cached;
    }

    const halfWidth = staffSpace * ledgerLineWidthInStaffSpaces / 2;
    const wholeNoteExtraWidth = 2 * staffSpace * wholeNoteHead.offsetX;
    const lines = (scene.lines ?? []).filter(line => line.kind === ledgerLineKind).map(line => {
        const centerX = mapX((line.x0 + line.x1) / 2, width);
        return {
            left: centerX - halfWidth,
            right: centerX + halfWidth + (line.isWholeNoteLedger ? wholeNoteExtraWidth : 0),
            y0: mapY(line.y0, height),
            y1: mapY(line.y1, height),
        };
    }).sort((a, b) => a.left - b.left);
    const geometry = { width, height, staffSpace, lines, maximumWidth: 2 * halfWidth + wholeNoteExtraWidth };
    ledgerLineCache.set(scene, geometry);
    return geometry;
}

function drawLedgerLines(context, scene, width, height, staffSpace, palette = darkGrandStaffPalette,
    clipLeft = -Infinity, clipRight = Infinity) {
    const { lines, maximumWidth } = getLedgerLines(scene, width, height, staffSpace);
    const lineWidth = getRuledLineWidth(staffSpace);
    const left = clipLeft - lineWidth;
    const right = clipRight + lineWidth;
    // The lines are sorted by left edge. Find the first one that could reach the changed strip.
    let first = 0;
    let end = lines.length;
    while (first < end) {
        const middle = Math.floor((first + end) / 2);
        if (lines[middle].left < left - maximumWidth) {
            first = middle + 1;
        } else {
            end = middle;
        }
    }

    let hasLedgerLines = false;
    context.strokeStyle = palette.ledgerLine;
    context.lineWidth = lineWidth;
    context.beginPath();
    for (let index = first; index < lines.length && lines[index].left <= right; index++) {
        const line = lines[index];
        if (line.right >= left) {
            context.moveTo(line.left, line.y0);
            context.lineTo(line.right, line.y1);
            hasLedgerLines = true;
        }
    }
    if (hasLedgerLines) {
        context.stroke();
    }
}

function getCachedStaffSpace(state, height) {
    if (state.cachedStaffSpaceScene === state.scene && state.cachedStaffSpaceHeight === height) {
        return state.cachedStaffSpace;
    }

    const staffSpace = getStaffSpace(state.scene, height);
    state.cachedStaffSpaceScene = state.scene;
    state.cachedStaffSpaceHeight = height;
    state.cachedStaffSpace = staffSpace;
    return staffSpace;
}

function getStaffSpace(scene, height) {
    const staffLines = scene.lines.filter(line => line.kind === staffLineKind);
    return staffLines.length >= 2
        ? mapHeight(Math.abs(staffLines[1].y0 - staffLines[0].y0), height)
        : defaultStaffSpace;
}

function sizeCanvas(canvas, width, height, pixelRatio) {
    const pixelWidth = Math.round(width * pixelRatio);
    const pixelHeight = Math.round(height * pixelRatio);
    if (canvas.width !== pixelWidth) {
        canvas.width = pixelWidth;
    }
    if (canvas.height !== pixelHeight) {
        canvas.height = pixelHeight;
    }
}

// The canvas's size in the pixels it is drawn in, each of which is `pixelRatio` pixels of the screen wide.
function getDrawingSize(canvas, zoom = 1) {
    const { width, height } = canvas.getBoundingClientRect();
    return { width: width / zoom, height: height / zoom, pixelRatio: (window.devicePixelRatio || 1) * zoom };
}

function prepareCanvas(canvas, background = canvasBackground, zoom = 1) {
    const { width, height, pixelRatio } = getDrawingSize(canvas, zoom);
    if (width <= 0 || height <= 0) {
        return undefined;
    }

    sizeCanvas(canvas, width, height, pixelRatio);
    const context = canvas.getContext("2d");
    context.setTransform(pixelRatio, 0, 0, pixelRatio, 0, 0);
    context.clearRect(0, 0, width, height);
    context.fillStyle = background;
    // The whole bitmap: a fractional size would leave some of the picture before in its last pixels.
    context.fillRect(0, 0, canvas.width / pixelRatio, canvas.height / pixelRatio);
    return { context, width, height, pixelRatio };
}

function drawPlotFrame(context, x0, x1, y0, y1) {
    context.strokeStyle = "#334155";
    context.lineWidth = 1;
    context.strokeRect(x0, y1, x1 - x0, y0 - y1);
}

function drawPlotText(context, text, x, y) {
    context.fillStyle = "#cbd5e1";
    context.font = "12px system-ui, sans-serif";
    context.textAlign = "center";
    context.textBaseline = "middle";
    context.fillText(text, x, y);
}

function drawRotatedPlotText(context, text, x, y) {
    context.save();
    context.translate(x, y);
    context.rotate(-Math.PI / 2);
    drawPlotText(context, text, 0, 0);
    context.restore();
}

// A canvas in a closed card can keep its size, so its bounds do not tell that nobody sees it.
function showsWaveform(state) {
    return state.isWaveformVisible && state.waveformCanvas.closest("details").open;
}

function showsFrequencySpectrum(state) {
    return state.isFrequencySpectrumVisible && state.spectrumCanvas.closest("details").open;
}

function drawAnalysis(state) {
    if (showsWaveform(state)) {
        drawOscilloscope(state);
    }
    if (showsFrequencySpectrum(state)) {
        drawSpectrum(state);
    }
}

function drawOscilloscope(state) {
    const surface = prepareCanvas(state.waveformCanvas);
    if (!surface) {
        return;
    }

    const { context, width, height } = surface;
    const x0 = plotLeftMargin;
    const x1 = width - plotRightMargin;
    const y0 = height - plotBottomMargin;
    const y1 = plotTopMargin;
    const centerY = (y0 + y1) / 2;

    drawPlotFrame(context, x0, x1, y0, y1);
    drawRotatedPlotText(context, "amplitude", 14, centerY);
    drawPlotText(context, "+", x0 - 12, y1);
    drawPlotText(context, "0", x0 - 12, centerY);
    drawPlotText(context, "-", x0 - 12, y0);

    context.strokeStyle = "#334155";
    context.lineWidth = 1;
    context.beginPath();
    context.moveTo(x0, centerY);
    context.lineTo(x1, centerY);
    context.stroke();

    const analyser = prepareAnalyser(state);
    if (!analyser) {
        return;
    }

    state.timeDomainData ??= new Uint8Array(analyser.fftSize);
    analyser.getByteTimeDomainData(state.timeDomainData);
    context.strokeStyle = "#38bdf8";
    context.lineWidth = 2;
    context.beginPath();
    for (let index = 0; index < state.timeDomainData.length; index++) {
        const x = x0 + (index / (state.timeDomainData.length - 1)) * (x1 - x0);
        const normalized = state.timeDomainData[index] / 255;
        const y = y1 + normalized * (y0 - y1);
        if (index === 0) {
            context.moveTo(x, y);
        } else {
            context.lineTo(x, y);
        }
    }

    context.stroke();
}

function drawSpectrum(state) {
    const surface = prepareCanvas(state.spectrumCanvas);
    if (!surface) {
        return;
    }

    const { context, width, height } = surface;
    const panelX0 = plotLeftMargin;
    const panelX1 = width - plotRightMargin;
    const panelY0 = height - plotBottomMargin;
    const panelY1 = plotTopMargin;

    drawPlotFrame(context, panelX0, panelX1, panelY0, panelY1);
    drawRotatedPlotText(context, "magnitude", 14, (panelY0 + panelY1) / 2);
    drawPlotText(context, "max", panelX0 - 14, panelY1);
    drawPlotText(context, "0", panelX0 - 14, panelY0);

    const analyser = prepareAnalyser(state);
    if (!analyser) {
        return;
    }

    state.frequencyData ??= new Uint8Array(analyser.frequencyBinCount);
    if (isAudioActive()) {
        analyser.getByteFrequencyData(state.frequencyData);
    } else {
        state.frequencyData.fill(0);
    }
    const layout = state.analysisLayout;
    const visibleCount = Math.min(layout.spectrumVisibleBinCount, state.frequencyData.length);
    let maximum = 0;
    for (let index = 0; index < visibleCount; index++) {
        maximum = Math.max(maximum, state.frequencyData[index]);
    }

    if (maximum === 0 || visibleCount === 0) {
        return;
    }

    const barWidth = (panelX1 - panelX0) / visibleCount;
    context.fillStyle = "#a78bfa";
    for (let index = 0; index < visibleCount; index++) {
        const normalizedHeight = state.frequencyData[index] / maximum;
        const heightPixels = normalizedHeight * (panelY0 - panelY1);
        context.fillRect(
            panelX0 + (index * barWidth),
            panelY0 - heightPixels,
            barWidth * 0.85,
            heightPixels);
    }
}

function prepareAnalyser(state) {
    const analyser = getAnalyserNode();
    if (!analyser) {
        return undefined;
    }

    if (state.analyser !== analyser) {
        state.analyser = analyser;
        state.timeDomainData = undefined;
        state.frequencyData = undefined;
    }

    return analyser;
}

function ensureAnimation(state, scorePlaybackBeats, liveGrandStaffPlaybackBeats) {
    const audioActive = isAudioActive();
    const now = performance.now();
    if (audioActive) {
        state.lastAudioActiveTimeMilliseconds = now;
    }

    const isAnalysisVisible = showsWaveform(state) || showsFrequencySpectrum(state);
    const shouldAnimateScore = Number.isFinite(scorePlaybackBeats)
        && typeof state.scoreCursor?.pausedBeats !== "number"
        && !state.scoreCursorReachedPracticeEnd;
    const shouldAnimate = shouldAnimateScore
        || Number.isFinite(liveGrandStaffPlaybackBeats)
        || state.pressedLengthBars.some(isFilling)
        || (isAnalysisVisible
            && (audioActive
            || (state.lastAudioActiveTimeMilliseconds !== undefined
                && now - state.lastAudioActiveTimeMilliseconds < spectrumReleaseClearMilliseconds)));

    if (!shouldAnimate) {
        return;
    }

    requestAnimationFrameForState(state);
}

function requestDraw(state) {
    state.canvasDrawRequested = true;
    requestAnimationFrameForState(state);
}

function requestAnimationFrameForState(state) {
    if (state.animationFrame !== undefined) {
        return;
    }

    state.animationFrame = requestAnimationFrame(frameTimestamp => {
        state.animationFrame = undefined;
        drawAnimationFrame(state, frameTimestamp);
    });
}

function drawAnimationFrame(state, frameTimestamp) {
    const scorePlaybackBeats = getScorePlaybackBeats(state, frameTimestamp);
    const liveGrandStaffPlaybackBeats = getLiveGrandStaffPlaybackBeats(state, frameTimestamp);
    const durationX = getLiveDurationX(state, liveGrandStaffPlaybackBeats);
    const shouldRedrawCanvas = state.canvasDrawRequested ||
        !state.scoreCursorElement ||
        hasScorePlaybackHighlightsChanged(state, scorePlaybackBeats) ||
        (durationX === undefined) !== (state.drawnLiveDurationX === undefined);
    if (shouldRedrawCanvas || !advanceElapsedBars(state, scorePlaybackBeats)) {
        draw(state, scorePlaybackBeats, liveGrandStaffPlaybackBeats, frameTimestamp);
        return;
    }

    if (durationX !== state.drawnLiveDurationX) {
        updateLiveDurations(state, durationX);
    }
    advancePressedLengthBars(state, frameTimestamp);
    updateCompositedCursorOverlay(state, scorePlaybackBeats, liveGrandStaffPlaybackBeats);
    drawAnalysis(state);
    ensureAnimation(state, scorePlaybackBeats, liveGrandStaffPlaybackBeats);
}

// The beat of the notation that is playing. The audio clock gives the beat of what is played, where a repeated measure comes
// again later: cursor.segments say where each run of it is in the notation (see ScorePerformance in C#).
function getScorePlaybackBeats(state, frameTimestamp) {
    state.scoreCursorReachedPracticeEnd = false;
    const cursor = state.scoreCursor;
    if (!cursor) {
        return undefined;
    }

    // A paused score stands still at its beat while the audio clock keeps going.
    if (typeof cursor.pausedBeats === "number") {
        return toWrittenBeats(cursor.segments, cursor.pausedBeats);
    }

    const currentTime = getAudioTime(frameTimestamp);
    if (currentTime === undefined) {
        return undefined;
    }

    const playedBeats = (currentTime - cursor.anchorSeconds) / 60 * cursor.beatsPerMinute;
    if (typeof cursor.practiceEndBeats === "number") {
        state.scoreCursorReachedPracticeEnd = currentTime >= cursor.completionSeconds;
        const practiceBeats = state.scoreCursorReachedPracticeEnd
            ? cursor.practiceEndBeats
            : Math.max(cursor.practiceStartBeats, playedBeats);
        return toWrittenBeats(cursor.segments, practiceBeats);
    }

    return currentTime > cursor.completionSeconds ? undefined : toWrittenBeats(cursor.segments, playedBeats);
}

// The audio time of a frame, or now without one; undefined while no audio runs.
function getAudioTime(frameTimestamp) {
    try {
        return (frameTimestamp === undefined ? getCurrentTime() : getScoreFrameAudioTime(frameTimestamp)) ?? undefined;
    } catch {
        return undefined;
    }
}

// Both rows must agree on which side of a repeat or page boundary this frame belongs to, so a frame is placed once.
// Each frame is placed at its frame time on the audio clock: Firefox moves currentTime on only once per audio block
// (11 or 21 ms) while frames come every 16.7 ms, so a frame placed at its own reading would move the cursor unevenly.
function getScoreFrameAudioTime(frameTimestamp) {
    if (scoreFrameTimestamp !== frameTimestamp) {
        scoreFrameTimestamp = frameTimestamp;
        scoreFrameAudioTime = toAudioTime(frameTimestamp);
    }

    return scoreFrameAudioTime;
}

function toWrittenBeats(segments, playedBeats) {
    if (!segments?.length) {
        return playedBeats;
    }

    let index = 0;
    while (index + 1 < segments.length && playedBeats >= segments[index + 1].playedStartBeat) {
        index += 1;
    }

    return playedBeats - segments[index].playedStartBeat + segments[index].writtenStartBeat;
}

function getLiveGrandStaffPlaybackBeats(state, frameTimestamp) {
    const cursor = state.liveGrandStaffCursor;
    if (!cursor) {
        return undefined;
    }

    // Free play waits on the first beat for the first key, whose time is then the anchor.
    if (typeof cursor.anchorSeconds !== "number") {
        return 0;
    }

    const time = getAudioTime(frameTimestamp);
    return time === undefined ? undefined : (time - cursor.anchorSeconds) / 60 * cursor.beatsPerMinute;
}

// A live note still being held reaches the browser without a durationEndX: its scene carries a durationGrowthLimitX (the
// end of its measure) and its duration trail is grown here, a frame at a time, from the same audio clock that moves the
// cursor. Holding a key therefore costs no scene rebuilt and sent from C# per tick, and the trail ends exactly at the
// cursor. The staff layer never holds these trails, so growing one repaints only the cheap blit and the trails.
function getGrowingLiveNotes(state) {
    const { scene } = state;
    if (state.growingLiveNotesScene !== scene) {
        state.growingLiveNotesScene = scene;
        state.growingLiveNotes = scene.kind === grandStaffSceneKind
            ? scene.notes.filter(note => Number.isFinite(note.durationGrowthLimitX))
            : [];
        state.growingLiveNotesEndX = state.growingLiveNotes.reduce(
            (end, note) => Math.max(end, note.durationGrowthLimitX), -Infinity);
    }

    return state.growingLiveNotes;
}

function hasGrowingLiveNoteDurations(state, liveGrandStaffPlaybackBeats) {
    return Number.isFinite(liveGrandStaffPlaybackBeats) && getGrowingLiveNotes(state).length > 0;
}

function getLiveDurationX(state, liveGrandStaffPlaybackBeats) {
    if (!hasGrowingLiveNoteDurations(state, liveGrandStaffPlaybackBeats)) {
        return undefined;
    }

    const cursor = state.liveGrandStaffCursor;
    const clockX = mapAbsoluteBeatToScoreX(
        Math.max(0, liveGrandStaffPlaybackBeats),
        cursor.beatsPerMeasure,
        cursor.firstVisibleMeasure);
    return Math.min(clockX, state.growingLiveNotesEndX);
}

// A key change draws a new scene. Between changes only the columns traced by the tail tips can
// differ. Restore those columns from the staff, including the fractional tip of the previous frame.
function updateLiveDurations(state, clockX) {
    const { scoreCanvasWidth: width, scoreCanvasHeight: height, scoreCanvasPixelRatio: ratio } = state;
    const previous = mapX(state.drawnLiveDurationX, width);
    const next = mapX(clockX, width);
    const left = Math.floor(Math.min(previous, next) * ratio) / ratio;
    const right = Math.ceil(Math.max(previous, next) * ratio) / ratio;
    const context = state.canvas.getContext("2d");
    const palette = getGrandStaffPalette(state);
    context.save();
    context.beginPath();
    context.rect(left, 0, right - left, height);
    context.clip();
    context.fillStyle = palette.background ?? canvasBackground;
    context.fillRect(left, 0, right - left, height);
    // Copy only the affected pixels from the static layer, in its backing-store coordinates.
    const sourceScale = state.scoreLayerCanvas.width / width;
    const sourceLeft = left * sourceScale;
    const sourceWidth = (right - left) * sourceScale;
    if (sourceWidth > 0) {
        context.drawImage(state.scoreLayerCanvas, sourceLeft, 0, sourceWidth, state.scoreLayerCanvas.height,
            left, 0, right - left, height);
    }
    drawGrowingLiveNoteDurations(context, state, width, height, clockX, palette);
    drawLedgerLines(context, state.scene, width, height, getCachedStaffSpace(state, height), palette, left, right);
    context.restore();
    state.drawnLiveDurationX = clockX;
}

function drawGrowingLiveNoteDurations(context, state, width, height, clockX, palette) {
    if (clockX === undefined) {
        return;
    }

    for (const note of getGrowingLiveNotes(state)) {
        const x = mapX(note.x, width);
        const durationEndX = mapX(Math.min(clockX, note.durationGrowthLimitX), width);
        if (durationEndX > x) {
            const y = mapY(note.y, height);
            // A rectangle keeps its antialiasing consistent as the clipped trail grows.
            context.fillStyle = getNoteColor(note, undefined, palette);
            context.fillRect(x, y - 1, durationEndX - x, 2);
        }
    }
}

function drawScorePlaybackHighlights(context, state, width, height, scorePlaybackBeats, staffSpace, palette) {
    const { scene } = state;
    const highlightKey = getScorePlaybackHighlightKey(state, scorePlaybackBeats);
    if (highlightKey === undefined) {
        return highlightKey;
    }

    if (scene.lengthBars?.length) {
        drawPlayingLengthBars(context, scene.lengthBars, width, height, scorePlaybackBeats, staffSpace, palette);
    }

    const textFits = getTextFits(context, scene, width, height);
    for (let index = 0; index < scene.notes.length; index++) {
        const note = scene.notes[index];
        if (isPlayingAt(note, scorePlaybackBeats)) {
            drawNote(
                context,
                note,
                width,
                height,
                staffSpace,
                palette.scorePlaybackHighlight,
                textFits.get(note),
                palette);
        }
    }

    return highlightKey;
}

function hasScorePlaybackHighlightsChanged(state, scorePlaybackBeats) {
    return state.scene.kind === grandStaffSceneKind &&
        getScorePlaybackHighlightKey(state, scorePlaybackBeats) !== state.scorePlaybackHighlightKey;
}

function getScorePlaybackHighlightKey(state, scorePlaybackBeats) {
    if (!Number.isFinite(scorePlaybackBeats) || typeof state.scoreCursor?.practiceEndBeats === "number") {
        return undefined;
    }

    const { scene, scorePlaybackHighlightRange: range } = state;
    if (range?.scene === scene && scorePlaybackBeats >= range.start && scorePlaybackBeats < range.end) {
        return range.key;
    }

    // Inside this half-open interval no note starts or ends. Check both edges so repeats can jump backwards.
    let start = -Infinity;
    let end = Infinity;
    let highlightKey;
    for (let index = 0; index < scene.notes.length; index++) {
        const { scoreOnsetBeats: onset, scoreEndBeats: stop } = scene.notes[index];
        if (!Number.isFinite(onset) || !Number.isFinite(stop) || onset >= stop) {
            continue;
        }

        if (scorePlaybackBeats < onset) {
            end = Math.min(end, onset);
        } else if (scorePlaybackBeats < stop) {
            start = Math.max(start, onset);
            end = Math.min(end, stop);
            highlightKey = highlightKey === undefined ? `${index}` : `${highlightKey},${index}`;
        } else {
            start = Math.max(start, stop);
        }
    }

    state.scorePlaybackHighlightRange = { scene, start, end, key: highlightKey };
    return highlightKey;
}

// Where the cursor stands on the row's time axis: -Infinity while it is before the row's measures, Infinity once it is past
// them.
function getScoreCursorX(cursor, scorePlaybackBeats) {
    const visibleMeasureCount = cursor.visibleMeasureCount ?? defaultScoreCursorVisibleMeasureCount;
    const beats = Math.max(0, scorePlaybackBeats);
    const measureStartBeats = cursor.measureStartBeats;
    const windowStartBeat = getMeasureStartBeat(
        measureStartBeats,
        cursor.beatsPerMeasure,
        cursor.firstVisibleMeasure);
    const lastMeasureIndex = Array.isArray(measureStartBeats)
        ? Math.min(cursor.firstVisibleMeasure + visibleMeasureCount, measureStartBeats.length - 1)
        : cursor.firstVisibleMeasure + visibleMeasureCount;
    const windowEndBeat = getMeasureStartBeat(measureStartBeats, cursor.beatsPerMeasure, lastMeasureIndex);
    if (beats < windowStartBeat) {
        return Number.NEGATIVE_INFINITY;
    }
    if (beats >= windowEndBeat) {
        return Number.POSITIVE_INFINITY;
    }

    return mapScoreCursorBeatToX(cursor, beats, visibleMeasureCount, measureStartBeats);
}

function drawScoreCursor(context, state, width, height, scorePlaybackBeats, palette) {
    const cursor = state.scoreCursor;
    if (!cursor || !Number.isFinite(scorePlaybackBeats)) {
        return;
    }

    const x = getScoreCursorX(cursor, scorePlaybackBeats);
    if (!Number.isFinite(x)) {
        return;
    }

    drawLine(
        context,
        { x0: x, y0: cursor.cursorY0, x1: x, y1: cursor.cursorY1, kind: cursorLineKind },
        width,
        height,
        getCachedStaffSpace(state, height),
        palette);
}

function updateScoreCursorOverlay(state, scorePlaybackBeats) {
    const cursorElement = state.scoreCursorElement;
    const cursor = state.scoreCursor;
    const width = state.scoreCanvasWidth;
    const height = state.scoreCanvasHeight;
    if (!cursorElement ||
        !cursor ||
        !Number.isFinite(scorePlaybackBeats) ||
        !Number.isFinite(width) ||
        !Number.isFinite(height)) {
        hideScoreCursorOverlay(state);
        return;
    }

    const cursorX = getScoreCursorX(cursor, scorePlaybackBeats);
    if (!Number.isFinite(cursorX)) {
        hideScoreCursorOverlay(state);
        return;
    }

    const x = mapX(cursorX, width);
    showScoreCursorOverlay(state, x, mapY(cursor.cursorY0, height), mapY(cursor.cursorY1, height));
}

function updateCompositedCursorOverlay(state, scorePlaybackBeats, liveGrandStaffPlaybackBeats) {
    if (state.scoreCursor) {
        updateScoreCursorOverlay(state, scorePlaybackBeats);
        return;
    }

    updateLiveGrandStaffCursorOverlay(state, liveGrandStaffPlaybackBeats);
}

function updateLiveGrandStaffCursorOverlay(state, liveGrandStaffPlaybackBeats) {
    const cursorElement = state.scoreCursorElement;
    const cursor = state.liveGrandStaffCursor;
    const width = state.scoreCanvasWidth;
    const height = state.scoreCanvasHeight;
    if (!cursorElement ||
        !cursor ||
        !Number.isFinite(liveGrandStaffPlaybackBeats) ||
        !Number.isFinite(width) ||
        !Number.isFinite(height)) {
        hideScoreCursorOverlay(state);
        return;
    }

    const beats = Math.max(0, liveGrandStaffPlaybackBeats);
    const windowStartBeat = cursor.firstVisibleMeasure * cursor.beatsPerMeasure;
    const windowEndBeat = windowStartBeat + (defaultScoreCursorVisibleMeasureCount * cursor.beatsPerMeasure);
    if (beats < windowStartBeat || beats >= windowEndBeat) {
        hideScoreCursorOverlay(state);
        return;
    }

    const x = mapX(mapAbsoluteBeatToScoreX(beats, cursor.beatsPerMeasure, cursor.firstVisibleMeasure), width);
    showScoreCursorOverlay(state, x, mapY(cursor.cursorY0, height), mapY(cursor.cursorY1, height));
}

function showScoreCursorOverlay(state, x, y0, y1) {
    const { scoreCursorElement: { style }, zoom } = state;
    style.display = "block";
    markPlayedRow(state, true);
    style.height = `${(Math.abs(y1 - y0) + (2 * cursorOverhangPixels)) * zoom}px`;
    style.transform = `translate3d(${(x * zoom) - 1}px, ${(Math.min(y0, y1) - cursorOverhangPixels) * zoom}px, 0)`;
}

function hideScoreCursorOverlay(state) {
    if (state.scoreCursorElement) {
        state.scoreCursorElement.style.display = "none";
        markPlayedRow(state, false);
    }
}

// In full screen a low window shows only the row that is played (app.css).
function markPlayedRow(state, isPlayed) {
    state.canvas.parentElement?.classList.toggle("score-canvas-layer-played", isPlayed);
}

function mapScoreCursorBeatToX(cursor, beats, visibleMeasureCount, measureStartBeats) {
    const layout = (cursor.measureLayouts ?? []).find(candidate =>
        beats >= candidate.startBeat && beats < candidate.endBeat);
    if (!layout) {
        return mapScoreNotationBeatToX(
            beats,
            cursor.beatsPerMeasure,
            cursor.firstVisibleMeasure,
            visibleMeasureCount,
            measureStartBeats);
    }

    const beatOffset = beats - layout.startBeat;
    const fraction = getScoreCursorSpacingFraction(layout, beatOffset);
    return Math.min(
        Math.max(
            layout.noteAreaStartX + fraction * (layout.noteAreaEndX - layout.noteAreaStartX),
            layout.noteAreaStartX),
        layout.noteAreaEndX);
}

function getScoreCursorSpacingFraction(layout, beatOffset) {
    const anchorBeats = layout.spacingAnchorBeats;
    const anchorFractions = layout.spacingAnchorFractions;
    if (!Array.isArray(anchorBeats)
        || !Array.isArray(anchorFractions)
        || anchorBeats.length < 2
        || anchorBeats.length !== anchorFractions.length) {
        const measureLength = layout.endBeat - layout.startBeat;
        return measureLength > 0 ? beatOffset / measureLength : 0;
    }

    for (let index = 1; index < anchorBeats.length; index += 1) {
        if (beatOffset <= anchorBeats[index] || index === anchorBeats.length - 1) {
            const beat0 = anchorBeats[index - 1];
            const beat1 = anchorBeats[index];
            const span = beat1 - beat0;
            const progress = span <= 0 ? 0 : (beatOffset - beat0) / span;
            return anchorFractions[index - 1] + progress * (anchorFractions[index] - anchorFractions[index - 1]);
        }
    }

    return anchorFractions.at(-1);
}

// Mirrors GrandStaffLayout.MapAbsoluteBeatToScoreX / MapScoreOnsetToX.
export function mapAbsoluteBeatToScoreX(
    absoluteBeat,
    beatsPerMeasure,
    firstVisibleMeasure,
    visibleMeasureCount = defaultScoreCursorVisibleMeasureCount,
    measureStartBeats = undefined) {
    const firstMeasureStartBeat = getMeasureStartBeat(measureStartBeats, beatsPerMeasure, firstVisibleMeasure);
    return scoreCursorX0 + ((absoluteBeat - firstMeasureStartBeat) / beatsPerMeasure / visibleMeasureCount)
        * (scoreCursorX1 - scoreCursorX0);
}

// Fallback for an axis without repeat-sign or key-signature insets. Match the displayed widths of pickups and extended measures.
export function mapScoreNotationBeatToX(
    absoluteBeat,
    beatsPerMeasure,
    firstVisibleMeasure,
    visibleMeasureCount = defaultScoreCursorVisibleMeasureCount,
    measureStartBeats = undefined) {
    if (!Array.isArray(measureStartBeats) || measureStartBeats.length < 2) {
        return mapAbsoluteBeatToScoreX(absoluteBeat, beatsPerMeasure, firstVisibleMeasure, visibleMeasureCount);
    }

    const measureIndex = findMeasureIndex(absoluteBeat, beatsPerMeasure, measureStartBeats);
    const measureStartBeat = getMeasureStartBeat(measureStartBeats, beatsPerMeasure, measureIndex);
    const measureLength = getMeasureStartBeat(measureStartBeats, beatsPerMeasure, measureIndex + 1) - measureStartBeat;
    const direction = Math.sign(measureIndex - firstVisibleMeasure);
    let displayedBeats = 0;
    for (let index = Math.min(firstVisibleMeasure, measureIndex);
        index < Math.max(firstVisibleMeasure, measureIndex); index++) {
        displayedBeats += direction * Math.min(beatsPerMeasure, measureStartBeats[index + 1] - measureStartBeats[index]);
    }

    const fraction = Math.min(Math.max(0, (absoluteBeat - measureStartBeat) / measureLength), 1);
    displayedBeats += fraction * Math.min(beatsPerMeasure, measureLength);
    return mapAbsoluteBeatToScoreX(displayedBeats, beatsPerMeasure, 0, visibleMeasureCount);
}

function getMeasureStartBeat(measureStartBeats, beatsPerMeasure, measureIndex) {
    if (Array.isArray(measureStartBeats)
        && measureIndex >= 0
        && measureIndex < measureStartBeats.length
        && Number.isFinite(measureStartBeats[measureIndex])) {
        return measureStartBeats[measureIndex];
    }

    return measureIndex * beatsPerMeasure;
}

function findMeasureIndex(absoluteBeat, beatsPerMeasure, measureStartBeats) {
    if (Array.isArray(measureStartBeats) && measureStartBeats.length >= 2) {
        for (let measureIndex = 0; measureIndex < measureStartBeats.length - 1; measureIndex += 1) {
            if (absoluteBeat < measureStartBeats[measureIndex + 1]) {
                return measureIndex;
            }
        }

        return measureStartBeats.length - 2;
    }

    return Math.floor(absoluteBeat / beatsPerMeasure);
}

// A fit is a pure function of the scene and the canvas size, and playback highlights redraw labels every frame, so the last
// result is kept per notes array.
const textFitCache = new WeakMap();
const annotationMetrics = new WeakMap();
const annotationMetricsLimit = 1000;

/**
 * What each note's text needs so it stays readable at this canvas size: labelScale and fingeringScale shrink crowded
 * neighbours (see getNoteLabelFitScales and getFingeringFitScales), offsets keep annotations clear of barlines, and
 * labelY (a pixel row) with stackScale keeps names above a fingering (see getNamesOverFingerings). Names and fingerings that
 * would still run into each other get a size and a row (labelY, fingeringY) of their own from note-name-rows.js, or
 * isLabelHidden and isFingeringHidden when there is no room at all. dotLimit is the left edge of the accidental that a dot
 * gives way to. Only notes that need a fit get one.
 */
function getTextFits(context, scene, width, height, accidentalPlaces) {
    const cached = textFitCache.get(scene.notes);
    if (cached?.width === width && cached.height === height && cached.lines === scene.lines) {
        return cached.fits;
    }

    const fits = scene.shouldClipNotesAtClefs
        ? getLiveLabelFits(context, scene, width, height, accidentalPlaces)
        : getScoreTextFits(context, scene, width, height);
    textFitCache.set(scene.notes, { width, height, lines: scene.lines, fits });
    return fits;
}

// Live scenes have one label lane per staff and no score fingerings. Events from one
// chord can be a few pixels apart. Stack them like score names without moving the heads.
function getLiveLabelFits(context, scene, width, height, accidentalPlaces) {
    const fits = new Map();
    const lanes = new Map();
    const columns = [];
    // A head beside its stem belongs to the chord of that stem.
    const columnXs = new Map((scene.headShifts ?? []).map(shift => [shift.x, shift.columnX]));
    const columnX = note => columnXs.get(note.x) ?? note.x;
    for (const note of scene.notes) {
        if (note.label && Number.isFinite(note.labelY)) {
            if (!lanes.has(note.labelY)) {
                lanes.set(note.labelY, []);
            }
            lanes.get(note.labelY).push(note);
        }
    }

    for (const [labelY, notes] of lanes) {
        if (notes.length < 2) {
            columns.push(notes);
            continue;
        }
        const top = mapY(labelY, height);
        let bottom = height - noteLabelMinimumGapPixels;
        for (const line of scene.lines) {
            if (line.kind === staffLineKind && line.y0 < labelY) {
                bottom = Math.min(bottom, mapY(line.y0, height) - noteLabelMinimumGapPixels);
            }
        }

        const rows = [[]];
        notes.sort((a, b) => columnX(a) - columnX(b));
        for (let first = 0; first < notes.length;) {
            const limit = mapX(columnX(notes[first]), width) + noteLabelSameMomentPixels;
            let end = first + 1;
            while (end < notes.length && mapX(columnX(notes[end]), width) <= limit) {
                end++;
            }
            if (end === first + 1) {
                rows[0].push(notes[first]);
                columns.push([notes[first]]);
            } else {
                const chord = notes.slice(first, end).sort((a, b) => b.y - a.y);
                const step = Math.min(noteLabelFontSizePixels + noteLabelMinimumGapPixels, (bottom - top) / chord.length);
                const scale = Math.max(noteLabelMinimumFitScale, (step - noteLabelMinimumGapPixels) / noteLabelFontSizePixels);
                columns.push(chord);
                chord.forEach((note, index) => {
                    (rows[index] ??= []).push(note);
                    fits.set(note, { labelScale: scale, labelY: top + index * step });
                });
            }
            first = end;
        }
        for (const row of rows) {
            if (row.length < 2) {
                continue;
            }
            for (const [note, scale] of getNoteLabelFitScales(context, row, width)) {
                const fit = fits.get(note);
                fits.set(note, { labelScale: Math.min(scale, fit?.labelScale ?? 1), labelY: fit?.labelY });
            }
        }
    }

    // The first key's note stands right behind the barline, where a phone would cut its name off.
    const scales = new Map([...fits].map(([note, fit]) => [note, fit.labelScale]));
    const rows = new Map([...fits].map(([note, fit]) => [note, { y: fit.labelY }]));
    const barlines = getAnnotationBarlines(scene, width, height);
    for (const [note, labelOffset] of getNameBarlineOffsets(context, scene, scales, rows, barlines, width, height)) {
        fits.set(note, { ...fits.get(note), labelOffset });
    }

    let notationBoxes;
    const getObstacles = () => notationBoxes ??= getNotationBoxes(context, scene, barlines, width, height, accidentalPlaces);
    spreadNames(context, scene, columns, fits, getObstacles, barlines, width, height);
    return fits;
}

function getScoreTextFits(context, scene, width, height) {
    const labelScales = getNoteLabelFitScales(context, scene.notes, width);
    const fingeringScales = getFingeringFitScales(context, scene.notes, width, height);
    const barlines = getAnnotationBarlines(scene, width, height);
    const fingeringOffsets = getFingeringBarlineOffsets(context, scene, fingeringScales, barlines, width, height);
    const fits = new Map();
    for (const note of scene.notes) {
        if (fingeringScales.has(note) || fingeringOffsets.has(note)) {
            fits.set(note, { fingeringScale: fingeringScales.get(note), fingeringOffset: fingeringOffsets.get(note) });
        }
    }

    let notationBoxes;
    const getNotation = () => notationBoxes ??= getNotationBoxes(context, scene, barlines, width, height);
    // Only the first row of fingerings can stand over a name. One in a second row is beside it.
    const firstRowOfFingerings = getFingeringBoxes(scene, fits, width, height);
    const placeNamesOverFingerings = () => getNamesOverFingerings(
        context, scene, labelScales, fits, () => [...getNotation(), ...firstRowOfFingerings], barlines, width, height);
    let nameStacks = placeNamesOverFingerings();
    // A second row goes where it leaves the names over the lower staff alone, if it can. Else they go out of its way.
    const getNameOffsets = () => getNameBarlineOffsets(context, scene, labelScales, nameStacks, barlines, width, height);
    const getNameBoxes = () => {
        const offsets = getNameOffsets();
        return scene.notes.filter(note => note.label && Number.isFinite(note.labelY)).map(note => {
            const { y: labelY, scale: stackScale } = nameStacks.get(note) ?? {};
            const fit = { labelScale: labelScales.get(note), stackScale, labelY, labelOffset: offsets.get(note) };
            return { ...getNameBox(getPlacedName(context, note, fit, width, height)), isThin: true };
        });
    };
    if (spreadFingerings(context, scene, fits, () => [...getNotation(), ...getNameBoxes()], barlines, width, height)) {
        nameStacks = placeNamesOverFingerings();
    }

    const nameOffsets = getNameOffsets();
    const dotLimits = getDotLimits(scene, width, height);
    for (const note of scene.notes) {
        const fit = {
            ...fits.get(note),
            labelScale: labelScales.get(note),
            stackScale: nameStacks.get(note)?.scale,
            labelY: nameStacks.get(note)?.y,
            labelOffset: nameOffsets.get(note),
            dotLimit: dotLimits.get(note),
        };
        if (Object.values(fit).some(value => value !== undefined)) {
            fits.set(note, fit);
        }
    }

    const moments = new Map();
    const heldNotes = [];
    for (const note of scene.notes) {
        if (!note.label || !Number.isFinite(note.labelY)) {
            continue;
        }

        if (!Number.isFinite(note.scoreOnsetBeats)) {
            heldNotes.push(note);
            continue;
        }

        const key = `${note.scoreOnsetBeats}:${getNameLaneBottom(scene, note, height)}`;
        moments.set(key, [...(moments.get(key) ?? []), note]);
    }

    let obstacles;
    const getObstacles = () => obstacles ??= [...getNotation(), ...getFingeringBoxes(scene, fits, width, height)];
    const columns = [...moments.values()].map(notes => notes.sort((first, second) => second.labelY - first.labelY));
    spreadNames(context, scene, columns, fits, getObstacles, barlines, width, height);
    if (heldNotes.length > 0) {
        placeHeldNames(context, scene, heldNotes, columns.flat(), fits, width, height);
    }

    return fits;
}

// A name as note-name-rows.js wants it, where its fit has it.
function getPlacedName(context, note, fit, width, height) {
    const metrics = measureAnnotation(context, getNameFont(noteLabelFontSizePixels), note.label);
    // One that closed up over a fingering has its size from that, not from its neighbours.
    const sizeBetweenNeighbours = fit?.labelScale < 1
        ? noteLabelFontSizePixels * (note.labelFontScale ?? 1) * fit.labelScale
        : Infinity;
    return {
        x: mapX(note.x, width),
        offset: fit?.labelOffset ?? 0,
        y: fit?.labelY ?? mapY(note.labelY, height),
        size: noteLabelFontSizePixels * getNameScale(note, fit),
        normalSize: noteLabelFontSizePixels,
        isSquashed: sizeBetweenNeighbours < readableNameSize,
        isTight: sizeBetweenNeighbours < comfortableNameSize,
        width: metrics.width / noteLabelFontSizePixels,
        inkTop: -metrics.ascent / noteLabelFontSizePixels,
        inkBottom: metrics.descent / noteLabelFontSizePixels,
    };
}

// What a name's size is of the normal one. LabelFontScale is the scene's, for a tall stack of names in a low gap.
function getNameScale(note, fit) {
    return (note.labelFontScale ?? 1) * (fit?.labelScale ?? 1) * (fit?.stackScale ?? 1);
}

function getNameFont(size) {
    return `${size}px system-ui, sans-serif`;
}

// Names that the fits leave over each other take turns in more rows (note-name-rows.js). columns holds the names of each
// moment and staff, from the top down.
function spreadNames(context, scene, columns, fits, getObstacles, barlines, width, height) {
    context.save();
    const laneBottoms = new Map();
    const lanes = Map.groupBy(columns, ([note]) => {
        if (!laneBottoms.has(note.labelY)) {
            laneBottoms.set(note.labelY, getNameLaneBottom(scene, note, height));
        }
        return laneBottoms.get(note.labelY);
    });
    for (const [bottom, laneColumns] of lanes) {
        const notes = new Map();
        const names = laneColumns
            .map(column => column.map(note => {
                const name = getPlacedName(context, note, fits.get(note), width, height);
                notes.set(name, note);
                return name;
            }))
            .sort(([first], [second]) => first.x - second.x);
        const firstRowY = Math.min(...names.map(([name]) => name.y));
        const spread = spreadCrowdedNames(names, {
            top: getNameLaneTop(scene, firstRowY, height),
            bottom,
            barlines,
            getObstacles,
        });
        for (const [name, place] of spread) {
            const note = notes.get(name);
            fits.set(note, place === null ? { ...fits.get(note), isLabelHidden: true } : {
                ...fits.get(note),
                labelScale: place.size / (noteLabelFontSizePixels * (note.labelFontScale ?? 1)),
                stackScale: undefined,
                labelY: place.y,
                labelOffset: place.offset,
            });
        }
    }
    context.restore();
}

// Where the room for the names under a staff ends: at the staff below, or else at the end of the canvas.
function getNameLaneBottom(scene, note, height) {
    const band = scene.bands?.find(({ y0, y1 }) => note.labelY >= y0 && note.labelY <= y1);
    const topY = band?.y1 ?? note.labelY;
    const staffLines = scene.lines.filter(line => line.kind === staffLineKind && line.y0 < topY);
    return Math.min(height, ...staffLines.map(line => mapY(line.y0, height))) - noteLabelMinimumGapPixels;
}

// Where the room for names in a row at `y` starts: at the staff they are under.
function getNameLaneTop(scene, y, height) {
    const staffLineYs = scene.lines.filter(line => line.kind === staffLineKind).map(line => mapY(line.y0, height));
    return Math.max(...staffLineYs.filter(lineY => lineY < y)) + noteLabelMinimumGapPixels;
}

// Fingerings that the fits leave over each other take turns in two rows (note-name-rows.js). They stand over their staff
// and names under it, so they go there upside down: their first row is nearest to the notes, and the second one goes over it,
// or under it where a chord symbol or another mark is in the way. Returns whether any of them changed.
function spreadFingerings(context, scene, fits, getObstacles, barlines, width, height) {
    const staffLineYs = scene.lines.filter(line => line.kind === staffLineKind).map(line => mapY(line.y0, height));
    const getStaffY = note => {
        const y = mapY(note.fingeringY, height);
        return note.isFingeringBelow
            ? Math.max(0, ...staffLineYs.filter(lineY => lineY < y))
            : Math.min(height, ...staffLineYs.filter(lineY => lineY > y));
    };
    const flip = box => ({ ...box, top: -box.bottom, bottom: -box.top });
    let hasChanged = false;
    for (const notes of Map.groupBy(scene.notes.filter(hasFingering), note => `${getStaffY(note)}:${!!note.isFingeringBelow}`).values()) {
        const staffY = getStaffY(notes[0]);
        const below = notes[0].isFingeringBelow;
        const direction = below ? 1 : -1;
        const orient = box => below ? box : flip(box);
        const fingerings = new Map(notes
            .map(note => [getPlacedFingering(context, note, fits.get(note), width, height, direction), note])
            .sort(([first], [second]) => first.x - second.x));
        // Digits belonging to a chord move together as a column, ordered from the staff outward.
        const columns = [...Map.groupBy(fingerings.keys(), fingering => {
            const note = fingerings.get(fingering);
            return note.fingering.length === 1 && Number.isFinite(note.scoreOnsetBeats) ? note.scoreOnsetBeats : fingering;
        }).values()].map(column => column.sort((first, second) => first.y - second.y));
        const firstRowY = Math.min(...[...fingerings.keys()].map(({ y }) => y));
        const outerStaffY = Math.min(height, ...staffLineYs.map(y => direction * y).filter(y => y > firstRowY));
        const spread = spreadCrowdedNames(columns, {
            top: noteLabelMinimumGapPixels + (direction * staffY),
            bottom: Math.min(below ? height : 0, outerStaffY) - noteLabelMinimumGapPixels,
            barlines: barlines.map(orient),
            getObstacles: () => [...getObstacles(), ...getMarkBoxes(scene, width, height)].map(orient),
            mostRows: 2,
        });
        hasChanged ||= spread.size > 0;
        for (const [fingering, place] of spread) {
            const note = fingerings.get(fingering);
            fits.set(note, place === null ? { ...fits.get(note), isFingeringHidden: true } : {
                ...fits.get(note),
                fingeringScale: place.size / fingeringFontSizePixels,
                fingeringOffset: place.offset,
                fingeringY: direction * place.y,
            });
        }
    }

    return hasChanged;
}

// A fingering as note-name-rows.js wants it, with rows extending away from the staff.
function getPlacedFingering(context, note, fit, width, height, direction) {
    const metrics = measureAnnotation(context, getFingeringFont(1), note.fingering, "middle");
    const size = fingeringFontSizePixels * (fit?.fingeringScale ?? 1);
    return {
        x: mapX(note.x, width),
        offset: fit?.fingeringOffset ?? 0,
        y: direction * mapY(note.fingeringY, height),
        size,
        normalSize: fingeringFontSizePixels,
        isSquashed: size < readableNameSize,
        isTight: size < comfortableNameSize,
        width: metrics.width / fingeringFontSizePixels,
        inkTop: -(direction === 1 ? metrics.ascent : metrics.descent) / fingeringFontSizePixels,
        inkBottom: (direction === 1 ? metrics.descent : metrics.ascent) / fingeringFontSizePixels,
    };
}

// The marks that only a fingering can run into: they stand over the notes of a staff, or beside them.
function getMarkBoxes(scene, width, height) {
    const staffSpace = getStaffSpace(scene, height);
    const boxes = [];
    const add = ({ x0, x1 }, top, bottom, overhang = 0) =>
        boxes.push({ left: mapX(x0, width) - overhang, right: mapX(x1, width) + overhang, top, bottom });
    for (const bracket of scene.endingBrackets ?? []) {
        const y = mapY(bracket.y, height);
        add(bracket, y, y + (staffSpace * endingBracketHookInStaffSpaces));
    }

    for (const bracket of scene.tupletBrackets ?? []) {
        const y = mapY(bracket.y, height);
        add(bracket, y - staffSpace, y + staffSpace, staffSpace * tupletBracketOverhangInStaffSpaces);
    }

    for (const line of scene.lines.filter(({ kind }) => kind === octaveShiftLineKind)) {
        const ys = [mapY(line.y0, height), mapY(line.y1, height)];
        add(line, Math.min(...ys), Math.max(...ys));
    }

    for (const { anchorX, chords } of scene.graceGroups ?? []) {
        const ys = chords.flatMap(({ heads, stemEndY }) => [stemEndY, ...heads.map(({ y }) => y)]).map(y => mapY(y, height));
        const x = mapX(anchorX, width);
        // About as wide as the notes are at full size.
        boxes.push({
            left: x - (staffSpace * 2 * chords.length),
            right: x,
            top: Math.min(...ys) - (staffSpace / 2),
            bottom: Math.max(...ys) + (staffSpace / 2),
        });
    }

    return boxes;
}

// The boxes of what a name or a fingering in a further row could run into: the notes with what belongs to them, and the marks
// and texts around them.
function getNotationBoxes(context, scene, barlines, width, height, accidentalPlaces) {
    const staffSpace = getStaffSpace(scene, height);
    const boxes = [...(accidentalPlaces ?? getAccidentalPlaces(scene, width, height, staffSpace)).values()].map(({ box }) => box);
    const add = (x0, x1, y0, y1, isThin = false) => boxes.push({
        left: Math.min(x0, x1), right: Math.max(x0, x1), top: Math.min(y0, y1), bottom: Math.max(y0, y1), isThin,
    });
    for (const note of scene.notes) {
        boxes.push(getHeadBox(note, width, height, staffSpace));
        if (note.hasStem) {
            const { x, startY, endY, goesUp } = getStem(note, width, height, staffSpace);
            const flagWidth = note.flagCount > 0 ? noteFlagWidthInStaffSpaces * staffSpace : 0;
            add(x, x + (goesUp ? flagWidth : 0), startY, endY);
        }
    }

    for (const beam of scene.beams ?? []) {
        const inwards = beam.stemDirection === stemDirectionUp ? 1 : -1;
        const depth = staffSpace * (beamThicknessInStaffSpaces + ((beam.count - 1) * beamSpacingInStaffSpaces));
        const [y0, y1] = [mapY(beam.y0, height), mapY(beam.y1, height)];
        add(mapX(beam.x0, width), mapX(beam.x1, width), y0, y0 + (inwards * depth));
        add(mapX(beam.x0, width), mapX(beam.x1, width), y1, y1 + (inwards * depth));
    }

    for (const glyph of scene.glyphs) {
        if (![clefGlyphKind, accidentalGlyphKind, keySignatureGlyphKind, timeSignatureGlyphKind].includes(glyph.kind)) {
            const x = mapX(glyph.x, width);
            const y = mapY(glyph.y, height);
            const halfHeight = (Number.isFinite(glyph.height) ? mapHeight(glyph.height, height) : staffSpace * 1.5) / 2;
            add(x - halfHeight, x + halfHeight, y - halfHeight, y + halfHeight);
        }
    }

    // An arc is highest in its middle.
    for (const arc of [...scene.slurs ?? [], ...scene.ties ?? []]) {
        const [x0, x1, y0, y1] = [mapX(arc.x0, width), mapX(arc.x1, width), mapY(arc.y0, height), mapY(arc.y1, height)];
        const outwards = (arc.curveDirection === stemDirectionUp ? -1 : 1) * staffSpace;
        const tipOffset = outwards * (arc.tipOffsetInStaffSpaces ?? slurTipOffsetInStaffSpaces);
        const rise = outwards * Math.max(
            arc.heightInStaffSpaces ?? 0,
            Math.min(slurMaximumHeightInStaffSpaces, Math.abs(x1 - x0) / staffSpace * slurHeightToLengthRatio));
        const getY = share => y0 + ((y1 - y0) * share) + tipOffset + (rise * 3 * share * (1 - share));
        const parts = 8;
        for (let part = 0; part < parts; part++) {
            const [from, to] = [part / parts, (part + 1) / parts];
            add(x0 + ((x1 - x0) * from), x0 + ((x1 - x0) * to), getY(from), getY(to), true);
        }
    }

    for (const lane of Map.groupBy(scene.directions ?? [], direction => direction.y).values()) {
        const y = mapY(lane[0].y, height);
        for (const { left, width: textWidth } of placeDirectionTexts(context, lane, barlines, y, width, staffSpace)) {
            add(left, left + textWidth, y - staffSpace, y + staffSpace);
        }

        for (const { x, endX } of lane.filter(direction => direction.kind === directionKinds.hairpin)) {
            add(mapX(x, width), mapX(endX, width), y - (staffSpace / 2), y + (staffSpace / 2));
        }
    }

    return boxes;
}

function hasFingering(note) {
    return typeof note.fingering === "string" && Number.isFinite(note.fingeringY);
}

function getFingeringBoxes(scene, fits, width, height) {
    return scene.notes.filter(note => hasFingering(note) && !fits.get(note)?.isFingeringHidden)
        .map(note => getFingeringBox(note, fits.get(note), width, height));
}

function getFingeringBox(note, fit, width, height) {
    const size = fingeringFontSizePixels * (fit?.fingeringScale ?? 1);
    const x = mapX(note.x, width) + (fit?.fingeringOffset ?? 0);
    const y = fit?.fingeringY ?? mapY(note.fingeringY, height);
    const halfWidth = size * note.fingering.length * fingeringDigitWidthInSizes / 2;
    return { left: x - halfWidth, right: x + halfWidth, top: y - (size / 2), bottom: y + (size / 2) };
}

// A key held over the score has no place of its own among the names: its name goes over the same one, or else under the ones
// that are there. Where that would run into a fingering, it goes over them.
function placeHeldNames(context, scene, heldNotes, scoreNotes, fits, width, height) {
    const placed = scoreNotes.filter(note => !fits.get(note)?.isLabelHidden)
        .map(note => ({ note, name: getPlacedName(context, note, fits.get(note), width, height) }));
    const fingerings = getFingeringBoxes(scene, fits, width, height);
    const names = () => placed.map(other => getNameBox(other.name));
    for (const note of heldNotes) {
        const name = getPlacedName(context, note, fits.get(note), width, height);
        const bottom = getNameLaneBottom(scene, note, height);
        const same = placed.find(other => other.note.label === note.label &&
            Math.abs(other.name.x - name.x) <= noteLabelSameMomentPixels && other.name.y >= name.y && other.name.y < bottom);
        if (same) {
            const { x, offset, y, size } = same.name;
            fits.set(note, {
                ...fits.get(note), labelScale: size / noteLabelFontSizePixels, labelY: y, labelOffset: x + offset - name.x,
            });
            continue;
        }

        const box = getNameBox(name);
        // A fingering's box is about that much larger than its digits.
        const fingeringTop = Math.min(...fingerings
            .filter(other => other.left < box.right && other.right > box.left && other.bottom > box.bottom)
            .map(other => other.top + noteNameFingeringGapPixels));
        const y = findFreeRow(name, names(), Math.min(bottom, fingeringTop)) ??
            findFreeRowAbove(name, names(), getNameLaneTop(scene, name.y, height)) ??
            findFreeRow(name, [...names(), ...fingerings], bottom);
        if (y === undefined) {
            fits.set(note, { ...fits.get(note), isLabelHidden: true });
            continue;
        }

        if (y !== name.y) {
            fits.set(note, { ...fits.get(note), labelY: y });
        }
        placed.push({ note, name: { ...name, y } });
    }
}

/**
 * The factor (at most 1) each note's label font is shrunk by so that it keeps noteLabelMinimumGapPixels clear of the
 * labels beside it, measured with the real font. Labels are compared only within one label row (same labelY, so a
 * chord's stacked names never compare with each other), in order of x. For each neighbouring pair the labels may use
 * the distance between their centres, less the gap, so both get the same factor: the widest factor that fits that pair.
 * A label takes the smaller factor of its two pairs, and none goes below noteLabelMinimumFitScale: the labels stay in
 * their strip and stay readable, a crowded run just gets smaller text. Only notes that have to shrink get an entry.
 */
export function getNoteLabelFitScales(context, notes, width) {
    return getTextFitScales(context, notes, width, {
        text: note => note.label,
        rowY: note => note.labelY,
        font: note => {
            const labelFontScale = Number.isFinite(note.labelFontScale) ? note.labelFontScale : 1;
            return `${noteLabelFontSizePixels * labelFontScale}px system-ui, sans-serif`;
        },
        sharesRow: (first, second) => first.labelY === second.labelY,
    });
}

/**
 * The same fit for fingerings. A lane follows each measure's notation, so neighbours across a barline can sit at slightly
 * different heights: fingerings share a row when a digit's height does not separate them, and the treble and bass lanes,
 * far apart, never do.
 */
export function getFingeringFitScales(context, notes, width, height) {
    return getTextFitScales(context, notes, width, {
        text: note => note.fingering,
        rowY: note => note.fingeringY,
        font: () => getFingeringFont(1),
        sharesRow: (first, second) =>
            Math.abs(mapY(first.fingeringY, height) - mapY(second.fingeringY, height)) < fingeringFontSizePixels,
    });
}

function getFingeringFont(scale) {
    return `600 ${fingeringFontSizePixels * scale}px system-ui, sans-serif`;
}

/** The size of a name or fingering drawn centred under its place. Free play asks for the same ones again with every key. */
function measureAnnotation(context, font, text, textBaseline = "top") {
    let known = annotationMetrics.get(context);
    if (known === undefined || known.size >= annotationMetricsLimit) {
        known = new Map();
        annotationMetrics.set(context, known);
    }

    const key = `${font} ${textBaseline} ${text}`;
    let metrics = known.get(key);
    if (metrics === undefined) {
        context.save();
        context.font = font;
        context.textAlign = "center";
        context.textBaseline = textBaseline;
        const { width, actualBoundingBoxAscent: ascent, actualBoundingBoxDescent: descent } = context.measureText(text);
        context.restore();
        metrics = { width, ascent, descent };
        known.set(key, metrics);
    }

    return metrics;
}

function getTextFitScales(context, notes, width, { text, rowY, font, sharesRow }) {
    const labelled = notes
        .filter(note => Number.isFinite(rowY(note)) && typeof text(note) === "string" && text(note).length > 0)
        .sort((first, second) => first.x - second.x);
    const scales = new Map();
    const textWidths = new Map(labelled.map(note => [note, measureAnnotation(context, font(note), text(note)).width]));
    for (let index = 0; index < labelled.length; index++) {
        const note = labelled[index];
        let next = index + 1;
        while (next < labelled.length && !sharesRow(note, labelled[next])) {
            next++;
        }
        const neighbour = labelled[next];
        if (neighbour === undefined) {
            continue;
        }

        const distance = mapX(neighbour.x, width) - mapX(note.x, width);
        const combinedHalfWidths = (textWidths.get(note) + textWidths.get(neighbour)) / 2;
        if (distance <= noteLabelSameMomentPixels || !(combinedHalfWidths > 0)) {
            continue;
        }

        const pairScale = (distance - noteLabelMinimumGapPixels) / combinedHalfWidths;
        if (pairScale < 1) {
            const fitted = Math.max(noteLabelMinimumFitScale, pairScale);
            for (const member of [note, neighbour]) {
                scales.set(member, Math.min(fitted, scales.get(member) ?? 1));
            }
        }
    }

    return scales;
}

function getAnnotationBarlines(scene, width, height) {
    const staffSpace = getStaffSpace(scene, height);
    return (scene.lines ?? [])
        .filter(line => isBarline(line) && line.x0 === line.x1)
        .map(line => ({
            ...getBarlineSpan(line, scene, width, staffSpace),
            x: mapX(line.x0, width),
            top: Math.min(mapY(line.y0, height), mapY(line.y1, height)),
            bottom: Math.max(mapY(line.y0, height), mapY(line.y1, height)),
        }));
}

function getAnnotationBarlineOffset(barline, x, top, bottom, halfWidth, isRightOfBarline) {
    const clearance = halfWidth + annotationBarlineGapPixels;
    if (bottom < barline.top || top > barline.bottom
        || x - clearance >= barline.right || x + clearance <= barline.left) {
        return 0;
    }

    return (isRightOfBarline ? barline.right + clearance : barline.left - clearance) - x;
}

// A fingering in the gap between the staves can cross a barline. Keep its ink just clear on the note's side.
function getFingeringBarlineOffsets(context, scene, fingeringScales, barlines, width, height) {
    const offsets = new Map();
    if (barlines.length === 0) {
        return offsets;
    }

    context.save();
    for (const note of scene.notes) {
        if (typeof note.fingering !== "string" || !Number.isFinite(note.fingeringY)) {
            continue;
        }

        const scale = fingeringScales.get(note) ?? 1;
        const halfHeight = fingeringFontSizePixels * scale / 2;
        context.font = getFingeringFont(scale);
        const halfWidth = context.measureText(note.fingering).width / 2;
        const x = mapX(note.x, width);
        const y = mapY(note.fingeringY, height);
        for (const barline of barlines) {
            const offset = getAnnotationBarlineOffset(
                barline, x, y - halfHeight, y + halfHeight, halfWidth, x >= (barline.left + barline.right) / 2);
            if (offset !== 0) {
                offsets.set(note, offset);
                break;
            }
        }
    }

    context.restore();
    return offsets;
}

// A chord's names move together within their staff's annotation band. A free-play note has no written onset: it moves alone.
function getNameBarlineOffsets(context, scene, labelScales, nameStacks, barlines, width, height) {
    const offsets = new Map();
    if (barlines.length === 0) {
        return offsets;
    }

    const stacks = new Map();
    for (const note of scene.notes) {
        const onset = scene.shouldClipNotesAtClefs ? note.x : note.scoreOnsetBeats;
        if (!Number.isFinite(onset) || !Number.isFinite(note.labelY) || !note.label) {
            continue;
        }

        const band = (scene.bands ?? []).findIndex(({ y0, y1 }) => note.labelY >= y0 && note.labelY <= y1);
        const key = `${onset}:${band}`;
        const stack = stacks.get(key) ?? [];
        const fit = nameStacks.get(note);
        const scale = (note.labelFontScale ?? 1) * (labelScales.get(note) ?? 1) * (fit?.scale ?? 1);
        const metrics = measureAnnotation(context, getNameFont(noteLabelFontSizePixels * scale), note.label);
        const y = fit?.y ?? mapY(note.labelY, height);
        stack.push({
            note,
            x: mapX(note.x, width),
            top: y - metrics.ascent,
            bottom: y + metrics.descent,
            halfWidth: metrics.width / 2,
        });
        stacks.set(key, stack);
    }

    for (const stack of stacks.values()) {
        const xs = stack.map(member => member.x);
        const centerX = (Math.min(...xs) + Math.max(...xs)) / 2;
        for (const barline of barlines) {
            const isRightOfBarline = centerX >= barline.x;
            const memberOffsets = stack.map(({ x, top, bottom, halfWidth }) =>
                getAnnotationBarlineOffset(barline, x, top, bottom, halfWidth, isRightOfBarline));
            const offset = isRightOfBarline ? Math.max(...memberOffsets) : Math.min(...memberOffsets);
            if (offset !== 0) {
                for (const { note } of stack) {
                    offsets.set(note, offset);
                }
                break;
            }
        }
    }
    return offsets;
}

/**
 * Keeps note names above a fingering. The fingering lane above the bass staff lies in the gap that the treble names hang into,
 * so a chord's lowest name can reach down to a fingering, and where the left hand's stems point up into the gap, the lane is
 * level with the names. Where one would run into a fingering of its column, the names of its measure go up together, as far
 * as it needs or as the notation over them lets them. If that is not enough, they close up toward their first row, spacing
 * and font together, by just enough to clear the fingering. Where they would get smaller than readableNameSize, only the
 * columns over a fingering do, each as high as it can go, and by no more than noteLabelMinimumFitScale. Ink is measured with
 * the real font, so this holds at every canvas size. Returns the new row and scale of each name that changes.
 */
function getNamesOverFingerings(context, scene, labelScales, fits, getObstacles, barlines, width, height) {
    const places = new Map();
    const fingerings = scene.notes.filter(note => hasFingering(note) && !fits.get(note)?.isFingeringHidden);
    const names = scene.notes.filter(note =>
        typeof note.label === "string" && note.label.length > 0 && Number.isFinite(note.labelY));
    if (fingerings.length === 0 || names.length === 0) {
        return places;
    }

    context.save();
    context.textBaseline = "top";
    const nameInks = names.map(note => {
        const labelFontScale = Number.isFinite(note.labelFontScale) ? note.labelFontScale : 1;
        context.font = getNameFont(noteLabelFontSizePixels * labelFontScale * (labelScales.get(note) ?? 1));
        const metrics = context.measureText(note.label);
        return {
            note,
            x: mapX(note.x, width),
            top: mapY(note.labelY, height),
            halfWidth: metrics.width / 2,
            inkTop: -metrics.actualBoundingBoxAscent,
            inkBottom: metrics.actualBoundingBoxDescent,
        };
    });
    context.textBaseline = "middle";
    const stacks = [];
    for (const fingering of fingerings) {
        context.font = getFingeringFont(fits.get(fingering)?.fingeringScale ?? 1);
        const metrics = context.measureText(fingering.fingering);
        const centerX = mapX(fingering.x, width) + (fits.get(fingering)?.fingeringOffset ?? 0);
        const centerY = fits.get(fingering)?.fingeringY ?? mapY(fingering.fingeringY, height);
        const inkBottom = centerY + metrics.actualBoundingBoxDescent;
        // The names of the staff below start far under it.
        const stack = nameInks.filter(name =>
            name.top < inkBottom && Math.abs(name.x - centerX) < name.halfWidth + (metrics.width / 2));
        const bottom = centerY - metrics.actualBoundingBoxAscent - noteNameFingeringGapPixels;
        const needed = Math.max(...stack.map(name => name.top + name.inkBottom)) - bottom;
        if (needed > 0) {
            stacks.push({ names: stack, bottom, needed });
        }
    }

    context.restore();
    if (stacks.length === 0) {
        return places;
    }

    const obstacles = getObstacles();
    const getRow = name => `${getNameLaneBottom(scene, name.note, height)}:${barlines.filter(({ x }) => x < name.x).length}`;
    const rooms = new Map();
    const getRoom = name => {
        if (!rooms.has(name)) {
            rooms.set(name, getRoomOverName(name, obstacles, getNameLaneTop(scene, name.top, height)));
        }

        return rooms.get(name);
    };
    const stacksByRow = Map.groupBy(stacks, stack => getRow(stack.names[0]));
    const namesByRow = Map.groupBy(nameInks, getRow);
    for (const [row, rowStacks] of stacksByRow) {
        const rowNames = namesByRow.get(row);
        const rise = Math.min(...rowNames.map(getRoom), Math.max(...rowStacks.map(({ needed }) => needed)));
        const place = (members, ownRise, scale) => {
            const firstTop = Math.min(...members.map(name => name.top));
            for (const name of members) {
                if (ownRise > 0 || scale < (places.get(name.note)?.scale ?? 1)) {
                    places.set(name.note, { y: firstTop - ownRise + ((name.top - firstTop) * scale), scale });
                }
            }
        };
        const shared = Math.min(...rowStacks.map(stack => getStackScale(stack, rise)));
        if (shared * noteLabelFontSizePixels >= readableNameSize) {
            place(rowNames, rise, shared);
            continue;
        }

        place(rowNames, rise, 1);
        for (const stack of rowStacks) {
            // Its own column may have more room than the rest of the measure.
            const ownRise = Math.max(rise, Math.min(stack.needed, ...stack.names.map(getRoom)));
            place(stack.names, ownRise, Math.max(noteLabelMinimumFitScale, getStackScale(stack, ownRise)));
        }
    }

    return places;
}

// What a stack that goes up by `rise` has to be of its size to end over its fingering.
function getStackScale({ names, bottom }, rise) {
    const firstTop = Math.min(...names.map(name => name.top));
    const stackHeight = Math.max(...names.map(name => name.top + name.inkBottom)) - firstTop;
    return Math.min(1, (bottom - firstTop + rise) / stackHeight);
}

// How far a name can go up before its ink meets the notation over it, or the staff. A stem that passes it from end to end
// would still pass it higher up.
function getRoomOverName({ x, top, halfWidth, inkTop, inkBottom }, obstacles, laneTop) {
    const limit = Math.max(laneTop, ...obstacles
        .filter(box => box.top < top + inkTop && box.bottom < top + inkBottom &&
            box.left < x + halfWidth + 1 && box.right + 1 > x - halfWidth)
        .map(box => box.bottom + 1));
    return Math.max(0, top + inkTop - limit);
}

function drawLine(context, line, width, height, staffSpace, palette = darkGrandStaffPalette) {
    if (line.kind === braceLineKind) {
        drawGrandStaffBrace(context, line, width, height, palette);
        return;
    }

    context.strokeStyle = line.kind === cursorLineKind
        ? palette.cursor
        : line.kind === beatLineKind
            ? palette.beatLine
            : line.kind === barlineKind
            ? palette.barline
            : line.kind === staffLineKind
                ? palette.staffLine
                : line.kind === glissandoLineKind
                    ? palette.glissando
                    : line.kind === octaveShiftLineKind ? palette.octaveShift : palette.ledgerLine;
    context.lineWidth = line.kind === cursorLineKind || line.kind === glissandoLineKind
        ? 2
        : line.kind === beatLineKind ? 1 : getRuledLineWidth(staffSpace);
    let x0 = mapX(line.x0, width);
    let x1 = mapX(line.x1, width);
    if (line.kind === ledgerLineKind) {
        const centerX = (x0 + x1) / 2;
        const halfWidth = staffSpace * ledgerLineWidthInStaffSpaces / 2;
        x0 = centerX - halfWidth;
        x1 = centerX + halfWidth;
    }
    if (line.kind === octaveShiftLineKind) {
        context.setLineDash([
            staffSpace * octaveShiftDashLengthInStaffSpaces,
            staffSpace * octaveShiftDashGapInStaffSpaces,
        ]);
    }
    let y0 = mapY(line.y0, height);
    let y1 = mapY(line.y1, height);
    if (line.kind === cursorLineKind) {
        [y0, y1] = [Math.min(y0, y1) - cursorOverhangPixels, Math.max(y0, y1) + cursorOverhangPixels];
    }
    context.beginPath();
    context.moveTo(x0, y0);
    context.lineTo(x1, y1);
    context.stroke();
    if (line.kind === octaveShiftLineKind) {
        context.setLineDash([]);
    }
}

function isRepeatSign(line) {
    return line.kind === repeatForwardLineKind || line.kind === repeatBackwardLineKind || line.kind === repeatBothLineKind;
}

function isBarline(line) {
    return line.kind === barlineKind || line.kind === finalBarlineKind || isRepeatSign(line);
}

// Where a barline starts and ends: one X for a plain one, from the thin line to the thick line's right edge for a final
// one, the outer edges of a repeat sign.
function getBarlineSpan(line, scene, width, staffSpace) {
    if (isRepeatSign(line)) {
        return getRepeatSignShape(line, scene, width, staffSpace);
    }

    if (line.kind === finalBarlineKind) {
        const thickWidth = staffSpace * finalBarlineThickLineInStaffSpaces;
        return { left: mapX(line.x0, width), right: getFinalBarlineThickX(line, width, staffSpace) + (thickWidth / 2) };
    }

    const x = mapX(line.x0, width);
    return { left: x, right: x };
}

/**
 * The X of everything in a repeat sign, in pixels. It is centred on its boundary, except that the one that opens a row
 * starts at the opening barline, so it stays off the time signature, and that none reaches past the end of the staff.
 */
function getRepeatSignShape(line, scene, width, staffSpace) {
    const heavyWidth = staffSpace * repeatHeavyLineInStaffSpaces;
    const thinWidth = Math.max(staffSpace * repeatThinLineInStaffSpaces, thinnestLinePixels);
    const gap = staffSpace * repeatLineGapInStaffSpaces;
    const thinToDot = staffSpace * repeatThinLineToDotInStaffSpaces;
    const dotRadius = Math.max(staffSpace * dotRadiusInStaffSpaces, dotMinimumRadiusPixels);
    const sideWidth = gap + thinWidth + thinToDot + dotRadius;
    const hasLeftSide = line.kind !== repeatForwardLineKind;
    const hasRightSide = line.kind !== repeatBackwardLineKind;
    const signWidth = (hasLeftSide ? sideWidth : 0) + heavyWidth + (hasRightSide ? sideWidth : 0);
    const x = mapX(line.x0, width);
    const staffRight = mapX(Math.max(...scene.lines.filter(item => item.kind === staffLineKind).map(item => item.x1)), width);
    // The opening barline is at scoreCursorX0, give or take what a float loses.
    const opensRow = line.x0 < scoreCursorX0 + 1e-6;
    const left = Math.min(opensRow ? x : x - (signWidth / 2), staffRight - signWidth);
    const right = left + signWidth;
    const heavyLeft = left + (hasLeftSide ? sideWidth : 0);
    const heavyRight = heavyLeft + heavyWidth;
    return {
        left,
        right,
        heavyX: (heavyLeft + heavyRight) / 2,
        heavyWidth,
        thinXs: [
            ...(hasLeftSide ? [heavyLeft - gap - (thinWidth / 2)] : []),
            ...(hasRightSide ? [heavyRight + gap + (thinWidth / 2)] : []),
        ],
        thinWidth,
        dotXs: [...(hasLeftSide ? [left + dotRadius] : []), ...(hasRightSide ? [right - dotRadius] : [])],
        dotRadius,
    };
}

// Where a final barline's thick line is centred, in pixels: after the thin line on the scene's X.
function getFinalBarlineThickX(line, width, staffSpace) {
    const thickWidth = staffSpace * finalBarlineThickLineInStaffSpaces;
    return mapX(line.x0, width) + (getRuledLineWidth(staffSpace) / 2) + (staffSpace * finalBarlineGapInStaffSpaces) + (thickWidth / 2);
}

/**
 * A final barline's thick line. Its gap is in staff spaces, so the scene cannot end the staff there: a staff that ends at the
 * final barline (a score that fills its row) runs on from the thin line's right edge to the thick line's.
 */
function drawFinalBarline(context, line, scene, width, height, staffSpace, palette) {
    const thickWidth = staffSpace * finalBarlineThickLineInStaffSpaces;
    const thickX = getFinalBarlineThickX(line, width, staffSpace);
    const right = thickX + (thickWidth / 2);
    const thinRight = mapX(line.x0, width) + (getRuledLineWidth(staffSpace) / 2);
    context.strokeStyle = palette.staffLine;
    context.lineWidth = getRuledLineWidth(staffSpace);
    for (const staffLine of scene.lines) {
        if (staffLine.kind === staffLineKind && staffLine.x1 >= line.x0 - 1e-6 && mapX(staffLine.x1, width) < right) {
            const y = mapY(staffLine.y0, height);
            context.beginPath();
            context.moveTo(Math.max(thinRight, mapX(staffLine.x1, width)), y);
            context.lineTo(right, y);
            context.stroke();
        }
    }

    context.strokeStyle = palette.barline;
    context.lineWidth = thickWidth;
    context.beginPath();
    context.moveTo(thickX, mapY(line.y0, height));
    context.lineTo(thickX, mapY(line.y1, height));
    context.stroke();
}

function drawRepeatSign(context, line, scene, width, height, staffSpace, palette) {
    const sign = getRepeatSignShape(line, scene, width, staffSpace);
    const drawVerticalLine = (x, lineWidth) => {
        context.lineWidth = lineWidth;
        context.beginPath();
        context.moveTo(x, mapY(line.y0, height));
        context.lineTo(x, mapY(line.y1, height));
        context.stroke();
    };
    context.strokeStyle = palette.barline;
    drawVerticalLine(sign.heavyX, sign.heavyWidth);
    for (const x of sign.thinXs) {
        drawVerticalLine(x, sign.thinWidth);
    }

    // The dots stand in the two spaces next to each staff's middle line, wherever the window's fit has put the staves.
    const staffLineYs = scene.lines
        .filter(item => item.kind === staffLineKind)
        .map(item => mapY(item.y0, height));
    context.fillStyle = palette.glyph;
    for (let first = 0; first < staffLineYs.length; first += staffLineCount) {
        for (const space of [first + 1, first + 2]) {
            const y = (staffLineYs[space] + staffLineYs[space + 1]) / 2;
            for (const x of sign.dotXs) {
                context.beginPath();
                context.arc(x, y, sign.dotRadius, 0, Math.PI * 2);
                context.fill();
            }
        }
    }
}

/**
 * One row's part of an ending's bracket. At a repeat sign its ends stand in, so that two brackets that meet there stay
 * apart: one that ends at the sign's repeat stops at its thin line, and the next one starts at its right edge. A sign that
 * only opens a section belongs to what follows it, and both stop at its left edge.
 */
function drawEndingBracket(context, bracket, scene, width, height, staffSpace, palette) {
    const getSignAt = x => {
        const line = scene.lines.find(item => isRepeatSign(item) && item.x0 === x);
        return line && { kind: line.kind, ...getRepeatSignShape(line, scene, width, staffSpace) };
    };
    const startSign = getSignAt(bracket.x0);
    const endSign = getSignAt(bracket.x1);
    const x0 = !startSign
        ? mapX(bracket.x0, width)
        : startSign.kind === repeatForwardLineKind ? startSign.left : startSign.right;
    const x1 = !endSign
        ? mapX(bracket.x1, width)
        : endSign.kind === repeatForwardLineKind ? endSign.left : endSign.thinXs[0];
    const y = mapY(bracket.y, height);
    const lineWidth = getRuledLineWidth(staffSpace);
    context.strokeStyle = palette.endingBracket;
    context.lineWidth = lineWidth;
    context.beginPath();
    context.moveTo(x0, y);
    context.lineTo(x1, y);
    for (const hookX of [...(bracket.hasLeftHook ? [x0] : []), ...(bracket.hasRightHook ? [x1] : [])]) {
        context.moveTo(hookX, y - (lineWidth / 2));
        context.lineTo(hookX, y + (staffSpace * endingBracketHookInStaffSpaces));
    }
    context.stroke();

    if (!bracket.label) {
        return;
    }

    const getFont = fontSize => `${fontSize}px ${textFontFamily}`;
    const measurementFontSize = 100;
    context.font = getFont(measurementFontSize);
    context.textAlign = "left";
    context.textBaseline = "alphabetic";
    const digitHeight = context.measureText("1").actualBoundingBoxAscent;
    const labelX = x0 + (staffSpace * endingLabelInsetInStaffSpaces);
    const fontSize = measurementFontSize * staffSpace * endingLabelHeightInStaffSpaces / digitHeight;
    // A label with several numbers gives way in a narrow measure: it never reaches past its bracket.
    const labelWidth = context.measureText(bracket.label).width * fontSize / measurementFontSize;
    const room = x1 - lineWidth - labelX;
    context.font = getFont(fontSize * Math.max(endingLabelMinimumFitScale, Math.min(1, room / labelWidth)));
    context.fillStyle = palette.endingLabel;
    context.fillText(
        bracket.label,
        labelX,
        y + (staffSpace * (endingLabelGapInStaffSpaces + endingLabelHeightInStaffSpaces)));
}

function drawTupletBracket(context, bracket, width, height, staffSpace, palette) {
    const overhang = staffSpace * tupletBracketOverhangInStaffSpaces;
    const x0 = mapX(bracket.x0, width) - overhang;
    const x1 = mapX(bracket.x1, width) + overhang;
    const y = mapY(bracket.y, height);
    const middleX = (x0 + x1) / 2;
    context.font = getTupletNumeralFont(staffSpace);
    context.textAlign = "center";
    context.textBaseline = "middle";
    context.fillStyle = palette.glyph;
    context.fillText(bracket.text, middleX, y);

    const halfGap = (context.measureText(bracket.text).width / 2) + tupletBracketNumeralGapPixels;
    context.strokeStyle = palette.endingBracket;
    context.lineWidth = getRuledLineWidth(staffSpace);
    context.beginPath();
    for (const [endX, gapX] of [[x0, middleX - halfGap], [x1, middleX + halfGap]]) {
        context.moveTo(endX, y + (staffSpace * tupletBracketHookInStaffSpaces));
        context.lineTo(endX, y);
        // Two heads can stand closer than the numeral is wide: then only the hooks are left.
        if ((gapX - endX) * (middleX - endX) > 0) {
            context.moveTo(Math.min(endX, gapX), y);
            context.lineTo(Math.max(endX, gapX), y);
        }
    }
    context.stroke();
}

/**
 * The parts of a direction's text: signs with an outline (a pedal mark, a segno, a coda), which stand in the middle of the
 * lane, the engraved letters of a dynamic, and runs of text, each with how far its baseline is under the middle.
 */
function getDirectionTextParts(context, { kind, text }, staffSpace) {
    const isDynamics = kind === directionKinds.dynamics;
    const style = isDynamics ? "italic bold " : kind === directionKinds.expression ? "italic " : "bold ";
    const runs = text.split(isDynamics ? dynamicLettersPattern : directionSignPattern).filter(run => run !== "");
    const signScale = sign => staffSpace * Math.min(1, directionSignMaximumHeightInStaffSpaces / (sign.bottom - sign.top));
    const baseline = staffSpace * directionFontSizeInStaffSpaces * 0.3;
    return runs.map(run => {
        if (isDynamics && dynamicLettersPattern.test(run)) {
            const letters = [...run].map(letter => dynamicLetters[letter]);
            return { letters, width: getDynamicWidth(letters) * staffSpace, baseline };
        }

        const sign = grandStaffMarks[run];
        if (sign) {
            return { sign, scale: signScale(sign), width: sign.width * signScale(sign) };
        }

        if (kind !== directionKinds.pedal) {
            context.font = `${style}${staffSpace * directionFontSizeInStaffSpaces}px ${textFontFamily}`;
            return {
                text: run,
                font: context.font,
                width: context.measureText(run).width,
                baseline,
            };
        }

        // The parentheses of a held pedal are as tall as its sign.
        const measurementFontSize = 100;
        const getFont = fontSize => `${fontSize}px ${textFontFamily}`;
        context.font = getFont(measurementFontSize);
        const measured = context.measureText(run);
        const { top, bottom } = runs.map(other => grandStaffMarks[other]).find(Boolean);
        context.font = getFont(measurementFontSize * staffSpace * (bottom - top) /
            (measured.actualBoundingBoxAscent + measured.actualBoundingBoxDescent));
        const ink = context.measureText(run);
        return {
            text: run,
            font: context.font,
            width: ink.width,
            baseline: (ink.actualBoundingBoxAscent - ink.actualBoundingBoxDescent) / 2,
        };
    });
}

// From the first letter's ink to the last one's, in staff spaces.
function getDynamicWidth(letters) {
    const last = letters.at(-1);
    return letters.slice(0, -1).reduce((width, letter) => width + letter.advance, 0) - letters[0].left + last.left + last.width;
}

function drawDynamicLetters(context, letters, left, baselineY, staffSpace) {
    let place = left - (letters[0].left * staffSpace);
    for (const letter of letters) {
        drawSigns(context, { outlines: [letter] }, place + (letter.left * staffSpace), baselineY, staffSpace);
        place += letter.advance * staffSpace;
    }
}

/**
 * Where the texts of one lane go, left to right: each at its onset, or up to its barline for a jump, which moves back into
 * its measure to stand well clear of what the next one starts with. They are pushed on just far enough to clear the one
 * before, and back again where that would run past the end of the staff. A dynamic also stands clear of a barline beside its
 * onset.
 */
function placeDirectionTexts(context, lane, barlines, y, width, staffSpace) {
    const getGapAfter = ({ direction }) =>
        staffSpace * (direction.endsAtX ? directionMeasureGapInStaffSpaces : directionGapInStaffSpaces);
    context.textBaseline = "alphabetic";
    const texts = lane
        .filter(direction => direction.kind !== directionKinds.hairpin)
        .map(direction => {
            const parts = getDirectionTextParts(context, direction, staffSpace);
            const textWidth = parts.reduce((width, part) => width + part.width, 0);
            const isDynamics = direction.kind === directionKinds.dynamics;
            const isCentered = isDynamics || direction.kind === directionKinds.pedal;
            const x = mapX(direction.x, width);
            const barlineOffset = isDynamics
                ? barlines
                    .map(barline => getAnnotationBarlineOffset(barline, x, y, y, textWidth / 2, x >= barline.x))
                    .find(offset => offset !== 0) ?? 0
                : 0;
            return {
                direction,
                parts,
                width: textWidth,
                left: direction.endsAtX
                    ? x - textWidth
                    : x + barlineOffset - (isCentered ? textWidth / 2 : staffSpace * directionTextOutdentInStaffSpaces),
            };
        })
        // At one onset the dynamic keeps its place, and the words follow it ("p dolce"). A sign on a barline follows the words
        // that end there.
        .sort((first, second) => (first.direction.x - second.direction.x) ||
            Boolean(second.direction.endsAtX) - Boolean(first.direction.endsAtX) ||
            (second.direction.kind === directionKinds.dynamics) - (first.direction.kind === directionKinds.dynamics));
    const moveBack = isMovable => {
        let nextLeft = Infinity;
        for (const text of texts.toReversed()) {
            if (isMovable(text)) {
                const limit = Math.min(mapX(scoreCursorX1, width), nextLeft - getGapAfter(text));
                text.left = Math.min(text.left, limit - text.width);
            }

            nextLeft = text.left;
        }
    };
    moveBack(({ direction }) => direction.endsAtX);
    for (const [index, text] of texts.entries()) {
        const previous = texts[index - 1];
        if (previous) {
            const start = previous.left + previous.width;
            // A jump stands as clear of what comes before it as its barline leaves room for.
            const roomBefore = text.direction.endsAtX ? mapX(text.direction.x, width) - text.width - start : 0;
            const gap = Math.max(getGapAfter(previous), Math.min(roomBefore, staffSpace * directionMeasureGapInStaffSpaces));
            text.left = Math.max(text.left, start + gap);
        }
    }

    moveBack(() => true);
    return texts;
}

function drawDirections(context, scene, width, height, staffSpace, palette) {
    const barlines = getAnnotationBarlines(scene, width, height);
    for (const lane of Map.groupBy(scene.directions, direction => direction.y).values()) {
        const y = mapY(lane[0].y, height);
        const texts = placeDirectionTexts(context, lane, barlines, y, width, staffSpace);
        context.fillStyle = palette.glyph;
        context.strokeStyle = palette.glyph;
        context.lineWidth = getRuledLineWidth(staffSpace);
        context.textAlign = "left";
        for (const { direction, parts, left, width: textWidth } of texts) {
            let partLeft = left;
            for (const part of parts) {
                if (part.letters) {
                    drawDynamicLetters(context, part.letters, partLeft, y + part.baseline, staffSpace);
                } else if (part.sign) {
                    drawMark(context, part.sign, partLeft + (part.width / 2), y, part.scale);
                } else {
                    context.font = part.font;
                    context.fillText(part.text, partLeft, y + part.baseline);
                }

                partLeft += part.width;
            }

            if (direction.kind === directionKinds.boxedText) {
                drawDirectionBox(context, left, y, textWidth, staffSpace);
            }
        }

        for (const hairpin of lane.filter(direction => direction.kind === directionKinds.hairpin)) {
            drawHairpin(context, hairpin, texts, y, width, staffSpace);
        }
    }
}

function drawDirectionBox(context, left, y, textWidth, staffSpace) {
    const padding = staffSpace * directionBoxPaddingInStaffSpaces;
    const x0 = left - padding;
    const x1 = left + textWidth + padding;
    const halfHeight = staffSpace * directionFontSizeInStaffSpaces / 2;
    context.beginPath();
    for (const [fromX, fromY, toX, toY] of [
        [x0, y - halfHeight, x1, y - halfHeight],
        [x1, y - halfHeight, x1, y + halfHeight],
        [x1, y + halfHeight, x0, y + halfHeight],
        [x0, y + halfHeight, x0, y - halfHeight],
    ]) {
        context.moveTo(fromX, fromY);
        context.lineTo(toX, toY);
    }
    context.stroke();
}

// A hairpin gives way to the texts at its ends, usually the dynamics it leads from and to.
function drawHairpin(context, hairpin, texts, y, width, staffSpace) {
    const gap = staffSpace * directionGapInStaffSpaces;
    let x0 = mapX(hairpin.x, width) + (gap / 2);
    let x1 = mapX(hairpin.endX, width) - (gap / 2);
    for (const { left, width: textWidth } of texts) {
        const right = left + textWidth;
        if (right + gap <= x0 || left - gap >= x1) {
            continue;
        }

        if (left + right < x0 + x1) {
            x0 = right + gap;
        } else {
            x1 = left - gap;
        }
    }

    x1 = Math.max(x1, x0 + staffSpace);
    const halfOpening = staffSpace * hairpinOpeningInStaffSpaces / 2;
    context.beginPath();
    for (const side of [-1, 1]) {
        context.moveTo(x0, y + (side * halfOpening * hairpin.startOpening));
        context.lineTo(x1, y + (side * halfOpening * hairpin.endOpening));
    }
    context.stroke();
}

function drawGrandStaffBrace(context, line, width, height, palette = darkGrandStaffPalette) {
    const x = mapX(line.x0, width);
    const y0 = mapY(line.y0, height);
    const y1 = mapY(line.y1, height);
    const top = Math.min(y0, y1);
    const braceHeight = Math.max(y0, y1) - top;
    const left = x - grandStaffBraceGapPixels - (braceHeight * grandStaffBraceAspect);
    context.save();
    context.fillStyle = palette.staffLine;
    context.beginPath();
    for (let i = 0; i < grandStaffBraceOutline.length; i += 2) {
        const pointX = left + (grandStaffBraceOutline[i] * braceHeight);
        const pointY = top + (grandStaffBraceOutline[i + 1] * braceHeight);
        if (i === 0) {
            context.moveTo(pointX, pointY);
        } else {
            context.lineTo(pointX, pointY);
        }
    }
    context.closePath();
    context.fill();
    context.restore();
}

// The outlines of a sign or of a row of them (a 12, or the two sharps some scores print for a double sharp), with how far
// they reach in staff spaces; undefined for a text that is not made of them.
function getSigns(text) {
    const outlines = [...text].map(character => grandStaffSigns[character]);
    return outlines.includes(undefined)
        ? undefined
        : {
            outlines,
            width: outlines.reduce((width, sign) => width + sign.width, signGapInStaffSpaces * (outlines.length - 1)),
            top: Math.min(...outlines.map(sign => sign.top)),
            bottom: Math.max(...outlines.map(sign => sign.bottom)),
        };
}

// Fills signs in the current color, their ink starting at left and the line or space they belong to at y.
function drawSigns(context, { outlines }, left, y, staffSpace, emboldenInStaffSpaces = 0) {
    for (const { width, contours } of outlines) {
        context.beginPath();
        for (const contour of contours) {
            context.moveTo(left + (contour[0] * staffSpace), y + (contour[1] * staffSpace));
            for (let index = 2; index < contour.length; index += 2) {
                context.lineTo(left + (contour[index] * staffSpace), y + (contour[index + 1] * staffSpace));
            }
            context.closePath();
        }
        context.fill();
        if (emboldenInStaffSpaces > 0) {
            context.strokeStyle = context.fillStyle;
            context.lineWidth = emboldenInStaffSpaces * staffSpace;
            context.lineJoin = "round";
            context.stroke();
        }
        left += (width + signGapInStaffSpaces) * staffSpace;
    }
}

// Where the signs of the key signatures and the meter after an opening one are drawn: their middle in pixels, and their
// size. The scene gives their order and the room of a change inside the row. It cannot know how much of the
// narrow opening area this canvas leaves beside the clef, so an opening signature gets what there is up to the barline.
function getSignaturePlaces(scene, clefRight, width, staffSpace) {
    const { glyphs } = scene;
    const places = new Map();
    // What a change inside the row can stand after, by where the scene has it.
    const rightEdges = scene.lines.filter(isBarline).map(line => ({
        sceneX: line.x0,
        x: getBarlineSpan(line, scene, width, staffSpace).right + (isRepeatSign(line) ? 0 : getRuledLineWidth(staffSpace) / 2),
    }));
    const getRightEdgeBefore = sceneX => Math.max(...rightEdges.filter(edge => edge.sceneX < sceneX).map(edge => edge.x));
    const changeGap = signatureChangeMinimumGapInStaffSpaces * staffSpace;
    const barlineX = mapX(scoreCursorX0, width);
    const signatures = new Map();
    for (const glyph of glyphs) {
        if (glyph.kind === keySignatureGlyphKind) {
            signatures.set(glyph.signatureX, [...signatures.get(glyph.signatureX) ?? [], glyph]);
        }
    }

    for (const [signatureX, signs] of signatures) {
        const columns = [...new Set(signs.map(sign => sign.x))].sort((first, second) => first - second);
        const signWidth = Math.max(...signs.map(sign => getSigns(sign.text).width)) * staffSpace;
        const keyWidth = signWidth * (1 + (keySignatureSpacingInSignWidths * (columns.length - 1)));
        const isOpening = mapX(signatureX, width) < barlineX && Number.isFinite(clefRight);
        const meter = isOpening
            ? glyphs.filter(glyph => glyph.kind === timeSignatureGlyphKind && mapX(glyph.x, width) < barlineX)
            : [];
        let left = mapX(signatureX, width) - (signWidth / 2);
        let room = mapX(columns.at(-1), width) + (signWidth / 2) - left;
        let gapAfter = 0;
        let meterWidth = 0;
        let squeeze = 1;
        if (isOpening) {
            const gaps = openingSignatureGapsInStaffSpaces.map(gap => gap * staffSpace);
            const gapsWidth = gaps.reduce((sum, gap) => sum + gap, 0);
            const keyMinimumWidth = signWidth * keySignatureMinimumScale *
                (1 + (keySignatureMinimumSpacingInSignWidths * (columns.length - 1)));
            meterWidth = Math.max(0, ...meter.map(glyph => getSigns(glyph.text).width * staffSpace));
            squeeze = Math.max(0, Math.min(
                1,
                (barlineX - clefRight - (gapsWidth * openingSignatureMinimumGapShare)) / (keyMinimumWidth + meterWidth)));
            meterWidth *= squeeze;
            room = barlineX - clefRight - meterWidth;
            const gapShare = Math.max(openingSignatureMinimumGapShare, Math.min(1, (room - keyWidth) / gapsWidth));
            room -= gapsWidth * gapShare;
            left = clefRight + (gaps[0] * gapShare);
            gapAfter = gaps[1] * gapShare;
        } else {
            left = Math.max(left, getRightEdgeBefore(signatureX) + changeGap);
        }

        const scale = Math.max(keySignatureMinimumScale * squeeze, Math.min(1, room / keyWidth));
        const spacing = Math.min(
            signWidth * scale * keySignatureSpacingInSignWidths,
            (room - (signWidth * scale)) / Math.max(1, columns.length - 1));
        const firstX = left + (signWidth * scale / 2);
        for (const sign of signs) {
            places.set(sign, { x: firstX + (columns.indexOf(sign.x) * spacing), scale });
        }

        const right = firstX + ((columns.length - 1) * spacing) + (signWidth * scale / 2);
        rightEdges.push({ sceneX: columns.at(-1), x: right });
        for (const glyph of meter) {
            places.set(glyph, { x: right + gapAfter + (meterWidth / 2), scale: squeeze });
        }
    }

    const meterChanges = glyphs.filter(glyph => glyph.kind === timeSignatureGlyphKind && Number.isFinite(glyph.roomEndX));
    for (const roomEndX of new Set(meterChanges.map(glyph => glyph.roomEndX))) {
        const meter = meterChanges.filter(glyph => glyph.roomEndX === roomEndX);
        const roomEnd = mapX(roomEndX, width);
        const roomStart = getRightEdgeBefore(roomEndX);
        const meterWidth = Math.max(...meter.map(glyph => getSigns(glyph.text).width)) * staffSpace;
        const scale = Math.max(meterChangeMinimumScale, Math.min(
            1,
            (roomEnd - roomStart - (2 * changeGap)) / meterWidth));
        meter.forEach(glyph => places.set(glyph, { x: (roomStart + roomEnd) / 2, scale }));
    }

    return places;
}

// A glyph without a height of its own, such as an octave shift's or a tuplet's numeral.
// Numerals beside the staff are bold italics. A tuplet's digits are 1.15 staff spaces tall in the book (p. 21), which has no
// octave lines: theirs are as tall as the digits of a meter, as engraved ones are.
function getTupletNumeralFont(staffSpace) {
    return `italic bold ${staffSpace * tupletNumeralFontSizeInStaffSpaces}px ${textFontFamily}`;
}

const octaveShiftNumeralFont = `italic bold 18px ${textFontFamily}`;

// Where the notes' accidentals are drawn: their middle in pixels, their size, and the box of their ink.
function getAccidentalPlaces(scene, width, height, staffSpace, signaturePlaces = new Map()) {
    const places = new Map();
    const accidentals = scene.glyphs
        .filter(glyph => glyph.kind === accidentalGlyphKind && Number.isFinite(glyph.anchorX))
        .map(glyph => ({ glyph, signs: getSigns(glyph.text), y: mapY(glyph.y, height) }));
    if (accidentals.length === 0) {
        return places;
    }

    const obstacles = getAccidentalObstacles(scene, signaturePlaces, width, height, staffSpace)
        .sort((a, b) => a.sceneX - b.sceneX);
    const maximumOverhang = obstacles.reduce((maximum, obstacle) =>
        Math.max(maximum, obstacle.right - mapX(obstacle.sceneX, width)), 0);
    for (const columns of getAccidentalGroups(accidentals, staffSpace)) {
        const { anchorX } = columns[0].glyph;
        const headX = mapX(anchorX, width);
        // Even at their full size, signs can only reach a small distance to the left of their head.
        // More distant obstacles cannot affect the gap or scale search.
        const fullOffsets = getAccidentalOffsets(columns, accidentalGapInStaffSpaces, 1, staffSpace);
        const reach = Math.max(...columns.map(({ signs }, index) =>
            fullOffsets[index] + signs.width + accidentalGapInStaffSpaces)) * staffSpace;
        let start = 0;
        let end = obstacles.length;
        while (start < end) {
            const middle = Math.floor((start + end) / 2);
            if (obstacles[middle].sceneX < anchorX) {
                start = middle + 1;
            } else {
                end = middle;
            }
        }
        const obstaclesBefore = [];
        for (let index = start - 1; index >= 0; index--) {
            const obstacle = obstacles[index];
            if (mapX(obstacle.sceneX, width) + maximumOverhang < headX - reach) {
                break;
            }
            obstaclesBefore.push(obstacle);
        }
        const rooms = columns.map(({ signs, y }) => (headX - Math.max(...obstaclesBefore
            .filter(({ top, bottom }) => bottom > y + (signs.top * staffSpace) && top < y + (signs.bottom * staffSpace))
            .map(({ right }) => right))) / staffSpace);
        const fits = (gap, scale) => getAccidentalOffsets(columns, gap, scale, staffSpace)
            .every((offset, index) => offset + (columns[index].signs.width * scale) + gap <= rooms[index]);
        const gap = getLargest(
            accidentalMinimumGapInStaffSpaces, accidentalGapInStaffSpaces, value => fits(value, 1));
        const scale = gap > accidentalMinimumGapInStaffSpaces
            ? 1
            : getLargest(accidentalMinimumScale, 1, value => fits(gap, value));
        getAccidentalOffsets(columns, gap, scale, staffSpace).forEach((offset, index) => {
            const { glyph, signs, y } = columns[index];
            const right = headX - (offset * staffSpace);
            const signWidth = signs.width * scale * staffSpace;
            places.set(glyph, {
                x: right - (signWidth / 2),
                scale,
                box: {
                    left: right - signWidth,
                    right,
                    top: y + (signs.top * scale * staffSpace),
                    bottom: y + (signs.bottom * scale * staffSpace),
                },
            });
        });
    }

    return places;
}

// The accidentals of each moment that are close enough in height to push each other aside, from the first column to the last.
function getAccidentalGroups(accidentals, staffSpace) {
    const result = [];
    // Signs with different anchors cannot share a group. Only compare signs at the same onset.
    for (const signs of Map.groupBy(accidentals, accidental => accidental.glyph.anchorX).values()) {
        const groups = [];
        for (const accidental of signs) {
            const near = groups.filter(group => group.some(other => needOwnColumns(other, accidental, staffSpace)));
            near.forEach(group => groups.splice(groups.indexOf(group), 1));
            groups.push([...near.flat(), accidental]);
        }

        result.push(...groups.map(group => group.sort((first, second) => second.glyph.x - first.glyph.x)));
    }

    return result;
}

function needOwnColumns(first, second, staffSpace) {
    return Math.abs(first.y - second.y) < accidentalColumnReachInStaffSpaces * staffSpace;
}

// How far left of the leftmost head's middle each accidental ends, in staff spaces.
function getAccidentalOffsets(columns, gap, scale, staffSpace) {
    const offsets = [];
    for (const accidental of columns) {
        offsets.push(Math.max((noteHeadWidthInStaffSpaces / 2) + gap, ...offsets.map((offset, index) =>
            columns[index].glyph.x > accidental.glyph.x && needOwnColumns(columns[index], accidental, staffSpace)
                ? offset + (columns[index].signs.width * scale) + gap
                : 0)));
    }

    return offsets;
}

// The largest value that fits, or the smallest one when none does. What fits at one value fits at every smaller one.
function getLargest(smallest, largest, fits) {
    if (fits(largest)) {
        return largest;
    }

    for (let step = 0; step < 12; step++) {
        const middle = (smallest + largest) / 2;
        if (fits(middle)) {
            smallest = middle;
        } else {
            largest = middle;
        }
    }

    return smallest;
}

// What an accidental must stay off where it is before it in the scene: the barlines, rests and signatures of the row, and its
// notes' heads, stems, flags and dots.
function getAccidentalObstacles(scene, signaturePlaces, width, height, staffSpace) {
    const obstacles = getBarlineAndRestBoxes(scene, width, height, staffSpace);
    for (const [glyph, { x, scale }] of signaturePlaces) {
        const signs = getSigns(glyph.text);
        const y = mapY(glyph.y, height);
        obstacles.push({
            sceneX: glyph.x,
            right: x + (signs.width * scale * staffSpace / 2),
            top: y + (signs.top * scale * staffSpace),
            bottom: y + (signs.bottom * scale * staffSpace),
        });
    }

    for (const note of scene.notes) {
        const head = getNoteHead(note);
        const sceneX = note.x;
        obstacles.push({ sceneX, ...getHeadBox(note, width, height, staffSpace) });
        if (note.hasStem) {
            const { x, endY, goesUp, width: stemWidth } = getStem(note, width, height, staffSpace);
            const y = mapY(note.y, height);
            obstacles.push({ sceneX, right: x + (stemWidth / 2), top: Math.min(y, endY), bottom: Math.max(y, endY) });
            if (note.flagCount > 0) {
                const flagEndY = endY + ((goesUp ? 1 : -1) * noteFlagLengthInStaffSpaces * staffSpace);
                obstacles.push({
                    sceneX,
                    right: x + (stemWidth / 2) + (noteFlagWidthInStaffSpaces * staffSpace),
                    top: Math.min(endY, flagEndY),
                    bottom: Math.max(endY, flagEndY),
                });
            }
        }

        if (note.hasDot) {
            // The dot gives way first: it moves towards its head, so it needs no more than itself and some air before it.
            const radius = getDotRadius(staffSpace);
            const y = getDotY(note, height, staffSpace);
            obstacles.push({
                sceneX,
                right: mapX(note.dotAnchorX ?? note.x, width) + (2 * radius) +
                    (staffSpace * (head.offsetX + head.radiusX + dotAirBeforeLimitInStaffSpaces)),
                top: y - radius,
                bottom: y + radius,
            });
        }
    }

    return obstacles;
}

// Where the accidentals start that a dot gives way to, for the notes whose dots have one. A chord's dots, which have the same
// limit in the scene, have the same one here too, and stay one column.
function getDotLimits(scene, width, height) {
    const limits = new Map();
    const dottedNotes = scene.notes.filter(note => note.hasDot && Number.isFinite(note.dotLimitX));
    if (dottedNotes.length === 0) {
        return limits;
    }

    const staffSpace = getStaffSpace(scene, height);
    const places = [...getAccidentalPlaces(scene, width, height, staffSpace)];
    for (const note of dottedNotes) {
        const lefts = places.filter(([glyph]) => glyph.x === note.dotLimitX).map(([, { box }]) => box.left);
        if (lefts.length > 0) {
            limits.set(note, Math.min(...lefts));
        }
    }

    return limits;
}

// Draws a glyph of signGlyphKinds from its outline at its engraved size, and returns the right edge of its ink.
function drawSignGlyph(context, glyph, signs, width, height, staffSpace, place) {
    const y = mapY(glyph.y, height);
    const x = place?.x ?? mapX(glyph.x, width);
    if (glyph.kind === accidentalMarkGlyphKind) {
        // Over a note it belongs to no line: its ink is centred on its place in the stack of marks, no taller than that.
        const scale = Math.min(staffSpace, mapHeight(glyph.height, height) / (signs.bottom - signs.top));
        drawSigns(context, signs, x - (signs.width * scale / 2), y - ((signs.top + signs.bottom) * scale / 2), scale);
        return;
    }

    const scale = staffSpace * (place?.scale ?? 1);
    const left = glyph.kind === clefGlyphKind ? x - (clefLeftReachInStaffSpaces * staffSpace)
        : x - (signs.width * scale / 2);
    drawSigns(context, signs, left, y, scale, glyph.kind === keySignatureGlyphKind ? keySignatureEmboldenInStaffSpaces : 0);
    return left + (signs.width * scale);
}

function drawGlyph(
    context, glyph, width, height, palette = darkGrandStaffPalette, staffSpace = defaultStaffSpace, signaturePlace = undefined) {
    if (glyph.kind === accidentalGlyphKind) {
        context.fillStyle = Number.isInteger(glyph.verdict)
            ? palette.verdictColors[glyph.verdict]
            : glyph.isActive ? palette.activeNote : palette.note;
    } else {
        context.fillStyle = glyph.kind === clefGlyphKind ? palette.clefGlyph : palette.glyph;
    }

    const signs = signGlyphKinds.has(glyph.kind) ? getSigns(glyph.text) : undefined;
    if (signs) {
        return drawSignGlyph(context, glyph, signs, width, height, staffSpace, signaturePlace);
    }

    const x = mapX(glyph.x, width);
    const y = mapY(glyph.y, height);
    const mark = grandStaffMarks[glyph.text];
    if (glyph.kind === restGlyphKind) {
        const left = x - (mark.width * staffSpace / 2);
        drawSigns(context, { outlines: [mark] }, left, y, staffSpace);
        const dotRadius = getDotRadius(staffSpace);
        for (let index = 0; index < (glyph.dots ?? 0); index++) {
            context.beginPath();
            context.arc(
                left + ((mark.width + 0.35 + (index * 0.65)) * staffSpace) + dotRadius,
                y - (staffSpace * 0.5),
                dotRadius,
                0,
                Math.PI * 2);
            context.fill();
        }

        return;
    }

    if (mark) {
        drawMark(context, mark, x, y, staffSpace);
        return;
    }

    context.font = glyph.kind === octaveShiftNumeralGlyphKind ? octaveShiftNumeralFont : getTupletNumeralFont(staffSpace);
    context.textAlign = "center";
    context.textBaseline = "middle";
    context.fillText(glyph.text, x, y);
}

// A sign that belongs to no line or space: its ink is centred on its place.
function drawMark(context, mark, x, y, scale) {
    drawSigns(context, { outlines: [mark] }, x - (mark.width * scale / 2), y - ((mark.top + mark.bottom) * scale / 2), scale);
}

function drawNote(
    context,
    note,
    width,
    height,
    staffSpace,
    colorOverride,
    textFit = {},
    palette = darkGrandStaffPalette) {
    drawNoteBody(context, note, width, height, staffSpace, colorOverride, textFit, palette);
    drawNoteHead(context, note, width, height, staffSpace, colorOverride, palette);
}

function getNoteColor(note, colorOverride, palette) {
    return colorOverride ?? (Number.isInteger(note.verdict)
        ? palette.verdictColors[note.verdict]
        : note.isActive ? palette.activeNote : palette.note);
}

// Everything of a note but its head: the duration trail, stem, flags, dot, name and fingering. The grand staff draws the
// beams between this and drawNoteHead so a head stays above them.
function drawNoteBody(
    context,
    note,
    width,
    height,
    staffSpace,
    colorOverride,
    textFit = {},
    palette = darkGrandStaffPalette) {
    const labelFitScale = (textFit.labelScale ?? 1) * (textFit.stackScale ?? 1);
    const x = mapX(note.x, width);
    const y = mapY(note.y, height);
    const head = getNoteHead(note);
    const noteHeadReach = staffSpace * (head.offsetX + head.radiusX);
    const noteColor = getNoteColor(note, colorOverride, palette);
    context.strokeStyle = noteColor;
    context.fillStyle = context.strokeStyle;
    context.lineWidth = durationTrailWidth;
    if (Number.isFinite(note.durationEndX)) {
        const durationEndX = mapX(note.durationEndX, width);
        if (durationEndX > x) {
            context.beginPath();
            context.moveTo(x, y);
            context.lineTo(durationEndX, y);
            context.stroke();
        }
    }

    let stemEndY = y;
    let stemX = x;
    const stemGoesUp = note.stemDirection === stemDirectionUp;
    if (note.hasStem) {
        const stem = getStem(note, width, height, staffSpace);
        ({ x: stemX, endY: stemEndY } = stem);
        context.lineWidth = stem.width;
        context.beginPath();
        context.moveTo(stemX, stem.startY);
        context.lineTo(stemX, stemEndY);
        context.stroke();
    }

    drawNoteFlags(context, stemX, stemEndY, stemGoesUp, note.flagCount, staffSpace);
    if (note.tremolo) {
        const middleX = note.hasStem ? stemX : x + (staffSpace * head.offsetX);
        drawTremolo(context, note.tremolo.marks, middleX, mapY(note.tremolo.y, height), staffSpace);
    }

    if (note.hasDot) {
        let dotRadius = getDotRadius(staffSpace);
        const headEdgeX = (Number.isFinite(note.dotAnchorX) ? mapX(note.dotAnchorX, width) : x) + noteHeadReach;
        let dotX = headEdgeX + (staffSpace * dotClearanceInStaffSpaces) + dotRadius;
        if (Number.isFinite(note.dotLimitX)) {
            const limitX = textFit.dotLimit ?? mapX(note.dotLimitX, width) - (staffSpace * (head.radiusX - head.offsetX));
            const gap = limitX - headEdgeX;
            dotX = Math.min(dotX, Math.max(
                headEdgeX + (gap / 2),
                limitX - (staffSpace * dotAirBeforeLimitInStaffSpaces) - dotRadius));
            dotRadius = Math.min(dotRadius, Math.max(dotNarrowestRadiusPixels, gap / 2));
        }
        const dotY = getDotY(note, height, staffSpace);
        context.beginPath();
        context.arc(dotX, dotY, dotRadius, 0, Math.PI * 2);
        context.fill();
    }

    if (Number.isFinite(note.labelY) && !textFit.isLabelHidden) {
        // Shrinks in lockstep with GrandStaffSceneBuilder's compressed row spacing for a severely crowded
        // label stack (e.g. a 3-note chord) — 1 (full 16px) for the overwhelmingly common, uncompressed case.
        const labelFontScale = Number.isFinite(note.labelFontScale) ? note.labelFontScale : 1;
        // labelFitScale shrinks it further when a neighbouring label in the same row would touch this one.
        context.font = `${noteLabelFontSizePixels * labelFontScale * labelFitScale}px system-ui, sans-serif`;
        context.textAlign = "center";
        context.textBaseline = "top";
        context.fillText(note.label, x + (textFit.labelOffset ?? 0), textFit.labelY ?? mapY(note.labelY, height));
    }

    if (hasFingering(note) && !textFit.isFingeringHidden) {
        context.fillStyle = palette.fingering;
        context.font = getFingeringFont(textFit.fingeringScale ?? 1);
        context.textAlign = "center";
        context.textBaseline = "middle";
        context.fillText(
            note.fingering, x + (textFit.fingeringOffset ?? 0), textFit.fingeringY ?? mapY(note.fingeringY, height));
    }
}

function setThinnestLine(pixelRatio) {
    thinnestLinePixels = Math.max(1, 1 / pixelRatio);
}

function getRuledLineWidth(staffSpace) {
    return Math.max(thinnestLinePixels, staffSpace * ruledLineInStaffSpaces);
}

// Closer than this, two X of a scene are one place whose sums were rounded differently.
const sameSceneX = 1e-6;

// How far a tilted head reaches to either side of its centre, in staff spaces.
function getHeadReach(head) {
    return Math.hypot(head.radiusX * Math.cos(head.rotation), head.radiusY * Math.sin(head.rotation));
}

// A note's stem, in pixels. Its outer side is flush with its head's, whatever the canvas makes of its width, and it starts at
// the height where the tilted head reaches that far.
function getStem(note, width, height, staffSpace) {
    const goesUp = note.stemDirection === stemDirectionUp;
    const side = goesUp ? 1 : -1;
    const head = getNoteHead(note);
    const reach = getHeadReach(head);
    const stemWidth = getRuledLineWidth(staffSpace);
    const widestY = (head.radiusX ** 2 - head.radiusY ** 2) * Math.sin(head.rotation) * Math.cos(head.rotation) / reach;
    return {
        goesUp,
        x: mapX(note.x, width) + (side * ((staffSpace * reach) - (stemWidth / 2))),
        width: stemWidth,
        startY: mapY(note.y, height) + (side * staffSpace * widestY),
        endY: Number.isFinite(note.stemEndY)
            ? mapY(note.stemEndY, height)
            : mapY(note.y, height) + ((goesUp ? -1 : 1) * staffSpace * stemLengthInStaffSpaces),
    };
}

function getDotRadius(staffSpace) {
    return Math.max(dotMinimumRadiusPixels, staffSpace * dotRadiusInStaffSpaces);
}

function getDotY(note, height, staffSpace) {
    return mapY(note.y, height) - ((note.dotOffsetInHalfSpaces ?? 0) * staffSpace / 2);
}

function getNoteHead(note) {
    return note.isFilled ? filledNoteHead : note.isWhole ? wholeNoteHead : halfNoteHead;
}

function drawNoteHead(context, note, width, height, staffSpace, colorOverride, palette = darkGrandStaffPalette) {
    context.strokeStyle = getNoteColor(note, colorOverride, palette);
    context.fillStyle = context.strokeStyle;
    const head = getNoteHead(note);
    const x = mapX(note.x, width) + (staffSpace * head.offsetX);
    const y = mapY(note.y, height);
    const radiusX = staffSpace * head.radiusX;
    // A playback or selection color draws over the grade, so its mark goes with it.
    const verdict = colorOverride === undefined && Number.isInteger(note.verdict) ? note.verdict : undefined;
    const isMissed = verdict === missedVerdict;
    context.beginPath();
    context.ellipse(
        x,
        y,
        radiusX,
        staffSpace * head.radiusY,
        head.rotation,
        0,
        Math.PI * 2);
    if (isMissed) {
        context.lineWidth = Math.max(missedHeadMinimumLineWidthPixels, staffSpace * missedHeadLineWidthInStaffSpaces);
        context.setLineDash(missedHeadDashInStaffSpaces.map((length, index) =>
            Math.max(missedHeadMinimumDashPixels[index], staffSpace * length)));
        context.stroke();
        context.setLineDash([]);
    } else if (note.isFilled) {
        context.fill();
    } else {
        const { radiusX: openingRadiusX, radiusY: openingRadiusY, rotation } = head.opening;
        const openingLength = Math.min(
            staffSpace * openingRadiusX,
            (staffSpace * head.openingRoom) - thinnestLinePixels);
        // Starts the opening on its own oval: an ellipse is otherwise joined to the one before it by a line.
        context.moveTo(x + (openingLength * Math.cos(rotation)), y + (openingLength * Math.sin(rotation)));
        context.ellipse(x, y, openingLength, staffSpace * openingRadiusY, rotation, 0, Math.PI * 2);
        context.fill("evenodd");
    }

    if (verdict !== undefined) {
        drawGradeMark(context, getGradeMark(verdict, getGradeMarkStartX(note, x, radiusX, staffSpace), y, staffSpace));
    }
}

// Where a grade mark may start: right of the head, or of its dot when it has one.
function getGradeMarkStartX(note, x, radiusX, staffSpace) {
    if (!note.hasDot) {
        return x + radiusX;
    }

    const dotRadius = Math.max(dotMinimumRadiusPixels, staffSpace * dotRadiusInStaffSpaces);
    return x + radiusX + (staffSpace * dotClearanceInStaffSpaces) + (2 * dotRadius);
}

/**
 * The mark of a grade (a Verdict ordinal) for a head whose ink ends at headRightX, centered on y, in pixels: line segments
 * as [x0, y0, x1, y1] and, for a wedge, a filled polygon of [x, y] points.
 */
export function getGradeMark(verdict, headRightX, y, staffSpace) {
    const kind = verdictMarks[verdict] ?? "none";
    const size = Math.max(gradeMarkMinimumHeightPixels, staffSpace * gradeMarkHeightInStaffSpaces);
    const left = headRightX + Math.max(gradeMarkMinimumGapPixels, staffSpace * gradeMarkGapInStaffSpaces);
    const lineWidth = Math.max(gradeMarkMinimumLineWidthPixels, staffSpace * gradeMarkLineWidthInStaffSpaces);
    const half = size / 2;
    const segments = [];
    let polygon = [];
    switch (kind) {
        case "check":
            segments.push([left, y, left + size * 0.35, y + half], [left + size * 0.35, y + half, left + size, y - half]);
            break;
        case "cross":
            segments.push([left, y - half, left + size, y + half], [left, y + half, left + size, y - half]);
            break;
        case "plus":
            segments.push([left, y, left + size, y], [left + half, y - half, left + half, y + half]);
            break;
        case "earlyWedge": {
            const right = left + (size * gradeMarkWedgeWidthInHeights);
            polygon = [[left, y], [right, y - half], [right, y + half]];
            break;
        }
        case "lateWedge": {
            const right = left + (size * gradeMarkWedgeWidthInHeights);
            polygon = [[left, y - half], [right, y], [left, y + half]];
            break;
        }
        case "shortEndTick":
        case "longEndTick": {
            const tickX = left + (size * (kind === "longEndTick" ? gradeMarkLongLineInHeights : gradeMarkShortLineInHeights));
            segments.push([left, y, tickX, y], [tickX, y - half, tickX, y + half]);
            break;
        }
        default:
            break;
    }

    return { kind, lineWidth, segments, polygon };
}

// Draws a grade mark in the color the head was just drawn in.
function drawGradeMark(context, mark) {
    if (mark.segments.length > 0) {
        context.save();
        context.lineWidth = mark.lineWidth;
        context.lineCap = "round";
        context.beginPath();
        for (const [x0, y0, x1, y1] of mark.segments) {
            context.moveTo(x0, y0);
            context.lineTo(x1, y1);
        }
        context.stroke();
        context.restore();
    }

    if (mark.polygon.length > 0) {
        context.beginPath();
        const [[firstX, firstY], ...rest] = mark.polygon;
        context.moveTo(firstX, firstY);
        for (const [x, y] of rest) {
            context.lineTo(x, y);
        }
        context.closePath();
        context.fill();
    }
}

// A note's flags, filled from the traced outline right of its stem whichever way the stem points, as engraved: an up stem's
// hang from its top, a down stem's are mirrored and rise from its bottom. The last one ends where an eighth's flag ends,
// clear of the head.
function drawNoteFlags(context, stemX, stemEndY, stemGoesUp, flagCount, staffSpace) {
    // The stem was just stroked with the current line width, so this is its right edge.
    const flagLeftX = stemX + (context.lineWidth / 2);
    const directionY = stemGoesUp ? 1 : -1;
    const spacing = flagCount > 1
        ? Math.min(
            flagSpacingInStaffSpaces,
            (noteFlagLengthInStaffSpaces - flagShortestLengthInStaffSpaces) / (flagCount - 1))
        : 0;
    const lengthScale = (noteFlagLengthInStaffSpaces - ((flagCount - 1) * spacing)) / noteFlagLengthInStaffSpaces;
    const scaleY = staffSpace * lengthScale * directionY;
    for (let flagIndex = 0; flagIndex < flagCount; flagIndex++) {
        const flagStartY = stemEndY + (flagIndex * staffSpace * spacing * directionY);
        context.beginPath();
        // Closing the outline through the stem's centre line leaves no seam between the stem and its flag.
        context.moveTo(stemX, flagStartY);
        for (let index = 0; index < noteFlagOutline.length; index += 2) {
            context.lineTo(
                flagLeftX + (noteFlagOutline[index] * staffSpace),
                flagStartY + (noteFlagOutline[index + 1] * scaleY));
        }
        context.lineTo(stemX, flagStartY + (noteFlagOutline[noteFlagOutline.length - 1] * scaleY));
        context.closePath();
        context.fill();
    }
}

// The strokes that repeat a note, one over the other around their middle.
function drawTremolo(context, marks, x, y, staffSpace) {
    const halfWidth = tremoloStrokeWidthInStaffSpaces * staffSpace / 2;
    const halfRise = tremoloStrokeRiseInStaffSpaces * staffSpace / 2;
    const thickness = beamThicknessInStaffSpaces * staffSpace;
    for (let index = 0; index < marks; index++) {
        const topY = y - (thickness / 2) + ((index - ((marks - 1) / 2)) * tremoloStrokeSpacingInStaffSpaces * staffSpace);
        fillStroke(context, x - halfWidth, topY + halfRise, x + halfWidth, topY - halfRise, thickness);
    }
}

// A slanted stroke with vertical ends, from the line between two points as far down as it is thick.
function fillStroke(context, x0, y0, x1, y1, thickness) {
    context.beginPath();
    context.moveTo(x0, y0);
    context.lineTo(x1, y1);
    context.lineTo(x1, y1 + thickness);
    context.lineTo(x0, y0 + thickness);
    context.closePath();
    context.fill();
}

// Where the strokes between two whole notes may start and end: past the first one's head, and before the second one's head and
// accidentals.
function getRoomBetweenHeads(beam, accidentalPlaces, width, staffSpace) {
    const accidentalLefts = [...accidentalPlaces]
        .filter(([glyph]) => Math.abs(glyph.anchorX - beam.x1) < sameSceneX)
        .map(([, { box }]) => box.left);
    return {
        startX: mapX(beam.x0, width) + (staffSpace * (wholeNoteHead.offsetX + wholeNoteHead.radiusX)),
        endX: Math.min(
            mapX(beam.x1, width) + (staffSpace * (wholeNoteHead.offsetX - wholeNoteHead.radiusX)), ...accidentalLefts),
    };
}

function drawBeam(context, beam, accidentalPlaces, width, height, staffSpace, palette = darkGrandStaffPalette) {
    const stemGoesUp = beam.stemDirection === stemDirectionUp;
    // Only quarter-headed notes have beams.
    const headReach = staffSpace * getHeadReach(filledNoteHead);
    const stemWidth = getRuledLineWidth(staffSpace);
    const stemXOffset = (stemGoesUp ? 1 : -1) * (headReach - (stemWidth / 2));
    const inwards = stemGoesUp ? 1 : -1;
    const stemX = mapX(beam.x0, width) + stemXOffset;
    const roomEndX = mapX(beam.x1, width) + stemXOffset;
    const stemEndY = mapY(beam.y0, height);
    const slope = roomEndX === stemX ? 0 : (mapY(beam.y1, height) - stemEndY) / (roomEndX - stemX);
    const direction = roomEndX < stemX ? -1 : 1;
    // From the far side of its first stem to that of its last.
    let x0 = stemX - (direction * stemWidth / 2);
    const length = Math.abs(roomEndX - stemX) + stemWidth;
    let x1 = x0 + (direction * (beam.isHook ? Math.min(length, staffSpace * beamHookLengthInStaffSpaces) : length));
    if (beam.tremoloSpan > tremoloSpans.none) {
        const isBetweenHeads = beam.tremoloSpan === tremoloSpans.betweenHeads;
        const room = isBetweenHeads ? getRoomBetweenHeads(beam, accidentalPlaces, width, staffSpace) : { startX: x0, endX: x1 };
        const gap = Math.min(
            staffSpace * (isBetweenHeads ? tremoloHeadGapInStaffSpaces : tremoloStemGapInStaffSpaces),
            Math.max(0, room.endX - room.startX) * (1 - tremoloMinimumShareOfRoom) / 2);
        x0 = room.startX + gap;
        x1 = room.endX - gap;
    }
    const thickness = inwards * staffSpace * beamThicknessInStaffSpaces;
    context.fillStyle = palette.beam;
    const beamLevel = Number.isInteger(beam.level) && beam.level > 0 ? beam.level : 0;
    for (let beamIndex = 0; beamIndex < beam.count; beamIndex++) {
        const y = stemEndY + ((beamLevel + beamIndex) * staffSpace * beamSpacingInStaffSpaces * inwards);
        const y0 = y + (slope * (x0 - stemX));
        const y1 = y + (slope * (x1 - stemX));
        fillStroke(context, x0, y0, x1, y1, thickness);
    }
}

function drawTie(context, tie, width, height, staffSpace, palette = darkGrandStaffPalette) {
    const noteCenterX0 = mapX(tie.x0, width);
    const noteCenterX1 = mapX(tie.x1, width);
    const horizontalDirection = noteCenterX1 >= noteCenterX0 ? 1 : -1;
    const requestedStartInset = staffSpace * tie.startInsetInStaffSpaces;
    const requestedEndInset = staffSpace * tie.endInsetInStaffSpaces;
    const centerSpan = Math.abs(noteCenterX1 - noteCenterX0);
    const minimumVisibleLength = Math.min(
        centerSpan,
        staffSpace * tieMinimumVisibleLengthInStaffSpaces);
    const availableInset = Math.max(0, centerSpan - minimumVisibleLength);
    const requestedInset = requestedStartInset + requestedEndInset;
    const insetScale = requestedInset > 0
        ? Math.min(1, availableInset / requestedInset)
        : 0;
    const x0 = noteCenterX0 + (horizontalDirection * requestedStartInset * insetScale);
    const x1 = noteCenterX1 - (horizontalDirection * requestedEndInset * insetScale);
    const curveDirection = tie.curveDirection === stemDirectionUp ? -1 : 1;
    const tipOffset = curveDirection * staffSpace * tie.tipOffsetInStaffSpaces;
    const y0 = mapY(tie.y0, height) + tipOffset;
    const y1 = mapY(tie.y1, height) + tipOffset;
    const lengthInStaffSpaces = Math.hypot(x1 - x0, y1 - y0) / staffSpace;
    const heightInStaffSpaces = Math.min(
        tieMaximumHeightInStaffSpaces,
        Math.max(tieMinimumHeightInStaffSpaces, lengthInStaffSpaces * tieHeightToLengthRatio));
    context.fillStyle = tie.isActive ? palette.activeTie : palette.tie;
    fillTaperedArc(
        context,
        { x0, y0, x1, y1 },
        curveDirection * staffSpace * heightInStaffSpaces * 4 / 3,
        Math.max(staffSpace * tieCenterThicknessInStaffSpaces, tieMinimumCenterThicknessPixels));
}

// An arc between two points, thick in the middle and pointed at both ends. The control height's sign says which way it bends.
function fillTaperedArc(context, { x0, y0, x1, y1 }, controlHeight, centerThickness) {
    const controlX1 = x0 + ((x1 - x0) / 3);
    const controlX2 = x0 + ((x1 - x0) * 2 / 3);
    const centerControlY1 = y0 + ((y1 - y0) / 3) + controlHeight;
    const centerControlY2 = y0 + ((y1 - y0) * 2 / 3) + controlHeight;
    const thicknessControlOffset = Math.sign(controlHeight) * centerThickness * 2 / 3;
    context.beginPath();
    context.moveTo(x0, y0);
    context.bezierCurveTo(
        controlX1,
        centerControlY1 + thicknessControlOffset,
        controlX2,
        centerControlY2 + thicknessControlOffset,
        x1,
        y1);
    context.bezierCurveTo(
        controlX2,
        centerControlY2 - thicknessControlOffset,
        controlX1,
        centerControlY1 - thicknessControlOffset,
        x0,
        y0);
    context.closePath();
    context.fill();
}

// Where grace notes stand: side by side, up against their main note's head and accidentals or their barline, and off what is
// before them. In a tight spot their gaps close first, and then they shrink.
function getGracePlaces(scene, accidentalPlaces, signaturePlaces, width, height, staffSpace) {
    if (!scene.graceGroups?.length) {
        return [];
    }

    const obstacles = getAccidentalObstacles(scene, signaturePlaces, width, height, staffSpace);
    return scene.graceGroups.map(group => {
        const shapes = group.chords.map((chord, index) => getGraceChordShape(
            chord, chord.isBeamedToNext || group.chords[index - 1]?.isBeamedToNext === true, height, staffSpace));
        const top = Math.min(...shapes.map(shape => shape.top));
        const bottom = Math.max(...shapes.map(shape => shape.bottom));
        const isLevel = box => box.bottom > top && box.top < bottom;
        const anchorX = mapX(group.anchorX, width);
        const headReach = staffSpace * getHeadReach(filledNoteHead);
        const right = group.isBeforeBarline ? anchorX : Math.min(
            anchorX - headReach,
            ...[...accidentalPlaces]
                .filter(([glyph, { box }]) => Math.abs(glyph.anchorX - group.anchorX) < sameSceneX && isLevel(box))
                .map(([, { box }]) => box.left));
        const left = Math.max(...obstacles
            .filter(obstacle => obstacle.sceneX < group.anchorX - sameSceneX && isLevel(obstacle))
            .map(obstacle => obstacle.right));
        const gaps = shapes.map((shape, index) => staffSpace * (index < shapes.length - 1 ? graceNoteGapInStaffSpaces
            : shape.hasFlagsOnTheRight ? graceNoteGapAfterFlagInStaffSpaces
            : graceNoteGapToMainNoteInStaffSpaces));
        const minimumGap = staffSpace * graceNoteMinimumGapInStaffSpaces;
        const room = right - left - (staffSpace * graceNoteGapBeforeInStaffSpaces);
        const inkWidth = shapes.reduce((sum, shape) => sum + shape.left + shape.right, 0);
        const gapWidth = gaps.reduce((sum, gap) => sum + gap, 0);
        const minimumGapWidth = minimumGap * gaps.length;
        const share = Math.max(0, Math.min(1, (room - inkWidth - minimumGapWidth) / (gapWidth - minimumGapWidth)));
        const scale = Math.max(graceNoteMinimumShare, Math.min(1, room / (inkWidth + minimumGapWidth)));
        const xs = [];
        let x = right;
        for (let index = shapes.length - 1; index >= 0; index--) {
            const gap = minimumGap + (share * (gaps[index] - minimumGap));
            x -= scale * (gap + shapes[index].right);
            xs[index] = x;
            x -= scale * shapes[index].left;
        }

        return { group, shapes, xs, scale };
    });
}

// How far a grace chord reaches to both sides of its heads' column, and up and down on the canvas.
function getGraceChordShape(chord, isBeamed, height, staffSpace) {
    const size = staffSpace * graceNoteScale;
    const reach = size * getHeadReach(filledNoteHead);
    const secondReach = chord.heads.some(head => head.isDisplaced) ? 2 * reach : 0;
    const stemGoesUp = chord.stemDirection === stemDirectionUp;
    const hasFlagsOnTheRight = stemGoesUp && chord.strokeCount > 0 && !isBeamed;
    const headYs = chord.heads.map(head => mapY(head.y, height));
    const accidentals = getGraceAccidentals(chord, headYs, size, staffSpace);
    const headsLeft = reach + (stemGoesUp ? 0 : secondReach);
    const stemEndY = mapY(chord.stemEndY, height);
    return {
        isBeamed,
        hasFlagsOnTheRight,
        accidentals: accidentals.map(accidental => ({ ...accidental, right: accidental.right + headsLeft })),
        left: headsLeft + Math.max(0, ...accidentals.map(({ right, signs }) => right + (signs.width * size))),
        right: reach + (hasFlagsOnTheRight ? Math.max(noteFlagWidthInStaffSpaces * size, secondReach) : stemGoesUp ? secondReach : 0),
        top: Math.min(stemEndY, ...headYs) - size,
        bottom: Math.max(stemEndY, ...headYs) + size,
    };
}

// The signs of a grace chord from the top down, each in the first column where none is over it, and how far left of the
// heads each one ends.
function getGraceAccidentals(chord, headYs, size, staffSpace) {
    const gap = staffSpace * graceNoteAccidentalGapInStaffSpaces;
    const columns = [];
    return chord.heads
        .map((head, index) => ({ signs: head.accidental ? getSigns(head.accidental) : undefined, y: headYs[index] }))
        .filter(({ signs }) => signs)
        .sort((first, second) => first.y - second.y)
        .map(({ signs, y }) => {
            const free = columns.findIndex(column => y - column.y >= accidentalColumnReachInStaffSpaces * size);
            const index = free < 0 ? columns.length : free;
            const right = index === 0 ? gap : columns[index - 1].left + gap;
            columns[index] = { y, left: Math.max(columns[index]?.left ?? 0, right + (signs.width * size)) };
            return { signs, y, right };
        });
}

function drawGraceGroup(context, { group, shapes, xs, scale }, height, staffSpace, palette) {
    const size = staffSpace * graceNoteScale * scale;
    const lineWidth = getRuledLineWidth(size);
    const reach = size * getHeadReach(filledNoteHead);
    const stems = group.chords.map((chord, index) => ({
        x: xs[index] + ((chord.stemDirection === stemDirectionUp ? 1 : -1) * (reach - (lineWidth / 2))),
        endY: mapY(chord.stemEndY, height),
    }));
    for (let first = 0, last; first < group.chords.length; first = last + 1) {
        last = first;
        while (group.chords[last].isBeamedToNext && last < group.chords.length - 1) {
            last++;
        }

        drawGraceBeams(context, group.chords, stems, first, last, size, lineWidth, palette);
    }

    group.chords.forEach((chord, index) =>
        drawGraceChord(context, chord, stems[index], shapes[index], xs[index], height, size, scale, palette));
}

// The beams between the first and the last chord of a beam. The stems between them end on it wherever they stand.
function drawGraceBeams(context, chords, stems, first, last, size, lineWidth, palette) {
    if (first === last) {
        return;
    }

    const start = stems[first];
    const slope = (stems[last].endY - start.endY) / (stems[last].x - start.x);
    const inwards = chords[first].stemDirection === stemDirectionUp ? 1 : -1;
    for (let index = first; index <= last; index++) {
        stems[index].endY = start.endY + (slope * (stems[index].x - start.x));
    }

    context.fillStyle = palette.beam;
    const levels = Math.max(...chords.slice(first, last + 1).map(chord => chord.strokeCount));
    for (let level = 0; level < levels; level++) {
        const offset = level * size * beamSpacingInStaffSpaces * inwards;
        for (let from = first; from <= last; from++) {
            if (chords[from].strokeCount <= level) {
                continue;
            }

            let to = from;
            while (to < last && chords[to + 1].strokeCount > level) {
                to++;
            }

            // One chord with more beams than its neighbours has a hook towards the one it is next to.
            const hook = to > from ? 0 : size * beamHookLengthInStaffSpaces * (from < last ? 1 : -1);
            const x0 = stems[from].x + (Math.min(0, hook) - (lineWidth / 2));
            const x1 = stems[to].x + (Math.max(0, hook) + (lineWidth / 2));
            fillStroke(
                context,
                x0,
                start.endY + offset + (slope * (x0 - start.x)),
                x1,
                start.endY + offset + (slope * (x1 - start.x)),
                inwards * size * beamThicknessInStaffSpaces);
            from = to;
        }
    }
}

function drawGraceChord(context, chord, stem, shape, x, height, size, scale, palette) {
    const stemGoesUp = chord.stemDirection === stemDirectionUp;
    const reach = size * getHeadReach(filledNoteHead);
    context.lineWidth = getRuledLineWidth(size);
    context.strokeStyle = palette.ledgerLine;
    for (const ledgerLineY of chord.ledgerLineYs) {
        const halfWidth = size * ledgerLineWidthInStaffSpaces / 2;
        drawStraightLine(context, x - halfWidth, mapY(ledgerLineY, height), x + halfWidth, mapY(ledgerLineY, height));
    }

    context.strokeStyle = palette.note;
    context.fillStyle = palette.note;
    drawStraightLine(context, stem.x, mapY(chord.heads[0].y, height), stem.x, stem.endY);
    if (chord.hasSlash) {
        const slash = shape.isBeamed ? graceNoteBeamSlash : graceNoteSlash;
        const [startY, endY] = [slash.y0, slash.y1].map(y => stem.endY + ((stemGoesUp ? 1 : -1) * y * size / graceNoteScale));
        drawStraightLine(
            context, stem.x + (slash.x0 * size / graceNoteScale), startY, stem.x + (slash.x1 * size / graceNoteScale), endY);
    }

    if (!shape.isBeamed) {
        drawNoteFlags(context, stem.x, stem.endY, stemGoesUp, chord.strokeCount, size);
    }

    for (const head of chord.heads) {
        const headX = x + (head.isDisplaced ? (stemGoesUp ? 1 : -1) * ((2 * reach) - context.lineWidth) : 0);
        context.beginPath();
        context.ellipse(
            headX,
            mapY(head.y, height),
            size * filledNoteHead.radiusX,
            size * filledNoteHead.radiusY,
            filledNoteHead.rotation,
            0,
            Math.PI * 2);
        context.fill();
    }

    for (const { signs, y, right } of shape.accidentals) {
        drawSigns(context, signs, x - (right * scale) - (signs.width * size), y, size);
    }
}

function drawStraightLine(context, x0, y0, x1, y1) {
    context.beginPath();
    context.moveTo(x0, y0);
    context.lineTo(x1, y1);
    context.stroke();
}

// Where a slur ends on a grace note, or else on a main note. The slur between the two ends beside the main note's head, on the
// grace note's side of its stem.
function getSlurTip(slur, sceneX, sceneY, grace, otherGrace, gracePlaces, width, height, staffSpace) {
    const curveDirection = slur.curveDirection === stemDirectionUp ? -1 : 1;
    const y = mapY(sceneY, height);
    if (grace) {
        const { group, xs } = gracePlaces[grace.group];
        const isAtStem = slur.curveDirection === group.chords[grace.chord].stemDirection;
        const offset = isAtStem ? slurTipOffsetFromGraceStemInStaffSpaces : slurTipOffsetFromGraceNoteInStaffSpaces;
        return { x: xs[grace.chord], y: y + (curveDirection * staffSpace * offset) };
    }

    const x = mapX(sceneX, width);
    if (otherGrace?.isAtItsMainNote) {
        const { x: besideHead, y: offset } = graceSlurTipBesideHeadInStaffSpaces;
        const side = otherGrace === slur.startGrace ? -1 : 1;
        return {
            x: x + (side * staffSpace * (getHeadReach(filledNoteHead) + besideHead)),
            y: y + (curveDirection * staffSpace * offset),
        };
    }

    return { x, y: y + (curveDirection * staffSpace * slurTipOffsetInStaffSpaces) };
}

// A slur looks like a tie, but it arcs over a whole phrase, so it rises more, and its tips stand over the middle of the heads.
function drawSlur(context, slur, gracePlaces, width, height, staffSpace, palette = darkGrandStaffPalette) {
    const curveDirection = slur.curveDirection === stemDirectionUp ? -1 : 1;
    const { startGrace, stopGrace } = slur;
    let { x: x0, y: y0 } = getSlurTip(
        slur, slur.x0, slur.y0, startGrace, stopGrace, gracePlaces, width, height, staffSpace);
    let { x: x1, y: y1 } = getSlurTip(
        slur, slur.x1, slur.y1, stopGrace, startGrace, gracePlaces, width, height, staffSpace);
    if ((startGrace ?? stopGrace)?.isAtItsMainNote) {
        const largestRise = Math.abs(x1 - x0) * graceSlurMaximumSlope;
        const rise = Math.max(-largestRise, Math.min(largestRise, y1 - y0));
        if (startGrace) {
            y1 = y0 + rise;
        } else {
            y0 = y1 - rise;
        }
    }

    const lengthInStaffSpaces = Math.hypot(x1 - x0, y1 - y0) / staffSpace;
    // The scene asks for more where the notes under it need it (GrandStaffSlurPlacement).
    const heightInStaffSpaces = Math.max(
        slur.heightInStaffSpaces ?? 0,
        slurMinimumHeightInStaffSpaces,
        Math.min(slurMaximumHeightInStaffSpaces, lengthInStaffSpaces * slurHeightToLengthRatio));
    context.fillStyle = palette.slur;
    fillTaperedArc(
        context,
        { x0, y0, x1, y1 },
        curveDirection * staffSpace * heightInStaffSpaces,
        Math.max(1, staffSpace * slurCenterThicknessInStaffSpaces));
}

// A vertical arpeggio mark to the left of a chord: a wavy line (quadratic-curve zigzag) for
// GrandStaffArpeggioMark.IsNonArpeggiate false, or a straight bracket for true — no existing
// primitive to adapt (ties/beams/slurs are all horizontal-ish; this is the first vertical mark).
// It stands before the accidentals of its chord.
function drawArpeggioMark(context, mark, accidentalPlaces, width, height, staffSpace, palette = darkGrandStaffPalette) {
    const yTop = mapY(Math.max(mark.y0, mark.y1), height);
    const yBottom = mapY(Math.min(mark.y0, mark.y1), height);
    const x = Math.min(mapX(mark.x, width), ...[...accidentalPlaces]
        .filter(([glyph, { box }]) => glyph.anchorX > mark.x && box.bottom >= yTop && box.top <= yBottom)
        .map(([, { box }]) => box.left - (staffSpace * arpeggioMarkAccidentalGapInStaffSpaces)));
    context.strokeStyle = palette.arpeggio;
    context.lineWidth = Math.max(1, staffSpace * arpeggioMarkStrokeWidthInStaffSpaces);
    if (mark.isNonArpeggiate) {
        drawArpeggioBracket(context, x, yTop, yBottom, staffSpace);
    } else {
        drawArpeggioWave(context, x, yTop, yBottom, staffSpace);
    }
}

function drawArpeggioBracket(context, x, yTop, yBottom, staffSpace) {
    const tickWidth = staffSpace * arpeggioMarkBracketTickWidthInStaffSpaces;
    context.beginPath();
    context.moveTo(x + tickWidth, yTop);
    context.lineTo(x, yTop);
    context.lineTo(x, yBottom);
    context.lineTo(x + tickWidth, yBottom);
    context.stroke();
}

function drawArpeggioWave(context, x, yTop, yBottom, staffSpace) {
    const amplitude = staffSpace * arpeggioMarkWaveAmplitudeInStaffSpaces;
    const segmentHeight = staffSpace * arpeggioMarkWaveSegmentHeightInStaffSpaces;
    const totalHeight = Math.max(1, yBottom - yTop);
    const segmentCount = Math.max(1, Math.round(totalHeight / segmentHeight));
    const actualSegmentHeight = totalHeight / segmentCount;
    context.beginPath();
    context.moveTo(x, yTop);
    for (let segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++) {
        const segmentStartY = yTop + (segmentIndex * actualSegmentHeight);
        const segmentEndY = segmentStartY + actualSegmentHeight;
        const controlX = x + (segmentIndex % 2 === 0 ? amplitude : -amplitude);
        const controlY = segmentStartY + (actualSegmentHeight / 2);
        context.quadraticCurveTo(controlX, controlY, x, segmentEndY);
    }
    context.stroke();
}

function mapX(value, width) {
    return canvasPadding + ((value + 1) / 2) * Math.max(0, width - (canvasPadding * 2));
}

function mapY(value, height) {
    return height - canvasPadding - ((value + 1) / 2) * Math.max(0, height - (canvasPadding * 2));
}

function mapHeight(value, height) {
    return (value / 2) * Math.max(0, height - (canvasPadding * 2));
}
