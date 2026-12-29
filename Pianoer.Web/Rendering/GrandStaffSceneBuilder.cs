using System.Globalization;
using System.Text;
using Pianoer.Rendering;
using Pianoer.Music;
using Pianoer.Practice;
// One stem of a beam: a single note, or all the notes of a chord (which share it), as BuildChordGroups groups them. Its
// first note carries its beams: MusicXML writes a chord's beams there only, Audiveris repeats them on the other notes.
using BeamStem = System.Collections.Generic.IReadOnlyList<(
    Pianoer.Music.ScoreNote Note,
    Pianoer.Rendering.ScoreNoteLayout Layout)>;

namespace Pianoer.Web.Rendering;

internal static class GrandStaffSceneBuilder
{
    private const double StaffX0 = -0.92;
    private const double StaffX1 = 0.96;
    // The opening area left of GrandStaffLayout.ScoreX0, measured on the 240 px score canvas (451 px per scene-X unit):
    // the clef's ink starts 8 px after the staff, a key signature's first accidental 5 px after the clef's ink, and a time
    // signature after a key 13.5 px past the last accidental's centre (its 3.5 px half, 5 px of air, its own 5 px half).
    // canvas.js spaces a key signature and the time signature after it in staff spaces, between the clef and the opening
    // barline (getSignaturePlaces); these positions give it their order and keep them left of ScoreX0.
    private const double ClefX = -0.885;
    private const double KeySignatureX0 = -0.845;
    private const double KeySignatureXSpacing = 0.025;
    private const double TimeSignatureGapAfterKeySignature = 0.03;
    // The room of a meter change inside a row. A phone's canvas has the fewest pixels for it, 3 px per 0.01: a digit is 12 px
    // wide and a 12 is 21 px, and this leaves 2 px of air or more on both sides. In a dense row the air shrinks to the smaller
    // padding before the digits take more than half the measure. A key change before a meter has air of its own.
    private const double TimeChangeDigitWidth = 0.027;
    private const double TimeChangePadding = 0.03;
    private const double TimeChangeMinimumPadding = 0.013;
    private const double TimeChangePaddingAfterKeyChange = 0.015;
    private const double TimeChangeMaxMeasureFractionAfterKeyChange = 1.0 / 3;
    // A key change inside the system: its first glyph sits this far right of the barline, and the notes start this much
    // after its last one. A change is capped at this fraction of its measure's width (glyph spacing shrinks to fit), so a
    // seven-accidental change with naturals cannot leave a measure no room for its notes, and so is everything that changes
    // at one barline.
    private const double KeyChangeLeftMargin = 0.016;
    private const double KeyChangeRightGap = 0.02;
    private const double KeyChangeMaxMeasureFraction = 0.45;
    private const double SignatureChangeMaxMeasureFraction = 2.0 / 3;
    private const double TimeSignatureX = GrandStaffLayout.ScoreX0 - 0.03;
    // A score's time signature after no key signature. Its opening barline is at ScoreX0, 0.05 after it.
    private const double ScoreTimeSignatureX = TimeSignatureX - 0.02;
    // The furthest right a time signature after a key signature may stand: its 5 px half width and 4 px of air before the
    // opening barline. Up to three accidentals fit at KeySignatureXSpacing; more are drawn closer together to stay left of it.
    private const double OpeningTimeSignatureMaxX = GrandStaffLayout.ScoreX0 - 0.02;
    private const double MeasureEdgeNoteClearance = 0.02;
    // Extra room after the barline for a measure whose first onset prints an accidental: the glyph's centre sits 0.024 left of
    // its notehead (GrandStaffAccidentalPlacement) and a sharp is 7.2 px wide, so with only MeasureEdgeNoteClearance it was
    // drawn on top of the barline. On a phone's canvas (302 px per scene-X unit) the head, a sharp hardly smaller than
    // elsewhere and a pixel of air on both sides of it need 14 px, which is this much and MeasureEdgeNoteClearance.
    private const double LeadingAccidentalClearance = 0.027;
    // The least a note that prints an accidental may sit right of the one before it on its staff, in scene-X units: its stem
    // stands half a notehead (4.5 px) right of its centre, and this note's accidental ink starts 0.024 (see above) plus a
    // sharp's half width (3.6 px) left of its notehead, so with 1 px of air the two need 19.7 px between them. Measured
    // on a real 916 x 240 canvas (440 px per scene-X unit), the same way as the offsets above.
    private const double MinimumGapBeforeAccidentalNote = 0.045;
    // The least a note may sit right of a dotted one on its staff whose dot it could meet (see GetHeadOnsets), in scene-X
    // units: their two half heads (9 px), the smallest dot that is drawn (2 px) and 1 px of air. Measured on a real 916 x 240
    // canvas (440 px per scene-X unit), like the one above. Rows of six measures or fewer leave more than this by themselves.
    private const double MinimumGapAfterDottedNote = 0.027;
    // What a note draws right of its own centre: half its head, and past that its dot, or the flag of an up stem (6.6 px: the
    // stem 0.51 staff space right of the centre, its 1 px half width, and the flag's 0.83 staff space). Measured on a real
    // 928 x 240 canvas (446 px per scene-X unit).
    private const double NoteheadHalfWidth = 0.0101;
    private const double DotReachPastNotehead = 0.0157;
    private const double FlagReachPastNotehead = 0.0148;
    // The least a note may sit from one on its staff that is, or has beside it, a displaced head, and from a drawn rest.
    private const double MinimumGapBesideSecond = (2 * NoteheadHalfWidth) + ChordNoteheadDisplacement;
    private const double MinimumGapBesideRest = (2 * NoteheadHalfWidth) + 0.001;
    // A measure's time axis ends at a repeat sign's edge, so a first head keeps from it only the 2 px it stands right of its
    // own beat on the canvas above. In a row of twelve a sign at a measure's start and one at its end would take more of it
    // than these shares; their neighbours then stand closer to them instead of on top of each other. The start gets more of
    // it, because a new signature there leaves little area and still has to clear the sign.
    private const double RepeatSignMaxStartFraction = 1.0 / 2;
    private const double RepeatSignMaxEndFraction = 1.0 / 3;
    // Extra room right of the opening barline for a row whose first note finishes a tie from the previous row, so the
    // half tie that arrives from the barline has room to be seen: beside the heads of a chord it stops 6 px short of the
    // notehead centre, so with only MeasureEdgeNoteClearance (8.8 px) it was about 2.8 px long. 0.02 more (8.8 px) makes it
    // about 11.6 px, and one over or under a single notehead about 16 px. Measured on a real 916 x 240 canvas, 440 px per
    // scene-X unit.
    private const double ArrivingTieClearance = 0.02;
    private const double LedgerLineHalfWidth = 0.065;
    // Slightly less than one measured notehead width in scene-X units (empirically measured from
    // a rendered screenshot: pixel width of a notehead / measured scene-X-to-pixel scale, both
    // from the same canvas) — a full notehead width only makes the two noteheads' edges just
    // touch the shared stem from either side, which still reads as a visible gap between them;
    // this slightly tighter value makes their ink overlap, the standard engraving look for a
    // chord a 2nd apart. Do NOT derive this from a Y-axis quantity like
    // GrandStaffLayout.DiatonicStep or "one staff space": canvas.js maps scene-X and scene-Y to
    // pixels using independent scale factors (the canvas is wide and short, not square), so a
    // Y-sized quantity reused as an X quantity here previously rendered roughly 5-6x too wide.
    // Re-tune only by measuring a real render again, not by recomputing from Y or from a formula. It is what the spacing
    // reckons with: canvas.js draws the head as far aside as SecondDistanceInStaffSpaces says (see GrandStaffHeadShift).
    private const double ChordNoteheadDisplacement = 0.016;
    // The same for half notes, whose heads are a little wider.
    private const double HalfNoteheadDisplacement = 0.0165;
    // The same where the left head of the 2nd is a whole note's, which reaches further right. As engraved it would be 1.45
    // staff spaces, or 0.025 on the canvas the value above was measured on, but on a 1800 px wide one that leaves a gap.
    private const double WholeNoteheadDisplacement = 0.02;
    // How far apart the heads of a 2nd stand on the staff, less the stem between them: a quarter's or half note's touches the
    // stem from the other side, as wide as canvas.js draws it, and whole notes overlap a little, as in the music-theory book.
    private const double SecondDistanceInStaffSpaces = 1.15;
    private const double HalfNoteSecondDistanceInStaffSpaces = 1.32;
    private const double WholeNoteSecondDistanceInStaffSpaces = 1.54;
    // How much of the gap to the neighbouring stem a partial secondary beam may take. Its length is canvas.js's
    // beamHookLengthInStaffSpaces (scene X and staff spaces do not scale alike on a responsive canvas), but sixteenths in
    // a row of five measures are closer than that, and a hook that reaches the next stem reads as that note's beam too.
    private const double BeamHookMaximumGapFraction = 0.5;
    // How far apart canvas.js draws the beams of one group (drawBeam).
    private const double BeamSpacingInStaffSpaces = 0.75;
    // An octave leap is 3.5 staff spaces; a beam that followed it all the way would be far steeper than an engraved one.
    private const double MaximumBeamRiseInStaffSpaces = 1;
    // Minimum visual gap a displaced chord notehead must keep from its nearest same-staff
    // neighbor — see the clamp in ApplyChordLayout.
    internal const double MinimumOnsetClearance = ChordNoteheadDisplacement * 0.15;
    // An accidental over a note, among the marks: canvas.js draws none of them taller than this.
    private const double AccidentalMarkHeightInStaffSpaces = 2.6;
    // How far over its clearance from the staff or stem (GrandStaffLayout.GetPointGlyphY) the lowest mark's ink starts.
    private const double LowestMarkInsetInStaffSpaces = 0.6;
    // The air (in staff spaces) between a mark over a note and what is under it.
    private const double MarkGapInStaffSpaces = 0.2;

    private const int RestStaffLineIndex = 2;
    // How far left of the leftmost chord notehead an arpeggio mark sits — tuned the same way as
    // an accidental's offset, but a little wider since the mark itself has visual width (a
    // wavy line or bracket, not a thin single glyph).
    private const double ArpeggioMarkHorizontalOffset = 0.03;
    private const string RightHandFingeringPrefix = "R";
    private const string LeftHandFingeringPrefix = "L";
    // Vertical clearance (in staff spaces, same axis as the beam's own Y) between a beamed
    // tuplet's numeral and the beam itself — mirrors GrandStaffLayout.FermataClearanceInStaffSpaces'
    // role of pushing a glyph just outside the notation it annotates.
    private const double TupletGlyphClearanceInStaffSpaces = 0.6;
    // A tuplet numeral is canvas.js's fixed 18 px digit, about 13 px tall: 0.9 of a staff space at the 240 px minimum
    // score canvas, where a staff space is 7.5 px.
    private const double TupletNumeralHalfHeightInStaffSpaces = 0.9;
    // A slur's tip is a staff space off a head, and this far off a stem, a dot or a mark that stands outside the head: as far as
    // canvas.js puts it from a grace note's stem.
    private const double SlurTipOffsetFromStemInStaffSpaces = 0.4;
    private const double OctaveShiftClearanceInStaffSpaces = 2.25;
    private const double OctaveShiftNoteClearanceInStaffSpaces = 0.5;
    private const double OctaveShiftPeakRiseInStaffSpaces = 0.75;
    private const double OctaveShiftNumeralHalfHeightInStaffSpaces = 0.75;
    // An ending's bracket, as in the engraved reference score: its line is this far above the treble staff and its hooks
    // (drawn by canvas.js, the label between them) hang down this far. Notation or fingering that reaches higher than the
    // hooks' ends lifts it, by just enough to leave this much air.
    private const double EndingBracketHeightInStaffSpaces = 4.2;
    private const double EndingBracketHookInStaffSpaces = 1.8;
    private const double EndingBracketClearanceInStaffSpaces = 0.25;
    // A 15 px fingering digit's ink reaches 5 px either side of its row, 6 here: 0.8 of a staff space at the 240 px minimum
    // score canvas. A character of it is about 8.3 px wide, half of that 0.0093 scene-X units on a 928 px canvas.
    private const double FingeringInkReachInStaffSpaces = 0.8;
    // A compact column of individual digits: about 12 px apart on the smallest score canvas.
    private const double SimpleFingeringRowSeparation = GrandStaffLayout.FingeringRowClearance * 1.25;
    private const double FingeringCharacterHalfWidth = 0.0093;
    private const double MaximumNotationLiftInStaffSpaces = 3;
    private const double BeatComparisonTolerance = 1e-9;
    private const int TimeSignatureHeightInStaffSpaces = 2;
    private static readonly NoteValue[] supportedLiveNoteValues =
    [
        new(1),
        new(2),
        new(4),
        new(8),
        new(16),
        new(1, 1),
        new(2, 1),
        new(4, 1),
        new(8, 1),
        new(16, 1),
    ];
    private static readonly int[] trebleSharpOffsets = [8, 5, 9, 6, 3, 7, 4];
    private static readonly int[] bassSharpOffsets = [6, 3, 7, 4, 8, 5, 9];
    private static readonly int[] trebleFlatOffsets = [4, 7, 3, 6, 2, 5, 1];
    private static readonly int[] bassFlatOffsets = [2, 5, 1, 4, 0, 3, -1];
    private static readonly NoteLetter[] sharpKeyLetters =
        [NoteLetter.F, NoteLetter.C, NoteLetter.G, NoteLetter.D, NoteLetter.A, NoteLetter.E, NoteLetter.B];
    private static readonly NoteLetter[] flatKeyLetters =
        [NoteLetter.B, NoteLetter.E, NoteLetter.A, NoteLetter.D, NoteLetter.G, NoteLetter.C, NoteLetter.F];
    private static readonly Staff[] signatureStaves = [Staff.Treble, Staff.Bass];

    internal static int ClampFirstVisibleMeasure(Score score, int requestedMeasure)
    {
        int lastMeasure = Math.Max(0, score.Measures.Count - 1);
        return Math.Clamp(requestedMeasure, 0, lastMeasure);
    }

    internal static GrandStaffScene BuildScore(
        Score score,
        int firstVisibleMeasure,
        double? cursorBeats = null,
        IReadOnlyDictionary<ScoreNote, Verdict>? verdicts = null,
        IReadOnlyList<PerformedNote>? performedNotes = null,
        double? performedNoteBeats = null,
        bool showNoteLabels = true,
        bool showFingerings = true,
        IReadOnlySet<ScoreNote>? expectedNotes = null,
        int visibleMeasureCount = GrandStaffLayout.DefaultVisibleMeasureCount,
        bool drawRests = false,
        bool drawTies = false,
        IReadOnlyDictionary<ScoreNote, ReviewMark>? reviewMarks = null,
        bool showLengthBars = false,
        bool simpleNoteLabels = false,
        bool simpleFingerings = false) =>
        ComposeScore(
            BuildStaticScoreParts(
                score,
                firstVisibleMeasure,
                verdicts,
                showNoteLabels,
                showFingerings,
                expectedNotes,
                visibleMeasureCount,
                drawRests,
                drawTies,
                reviewMarks,
                showLengthBars,
                simpleNoteLabels,
                simpleFingerings),
            score,
            firstVisibleMeasure,
            cursorBeats,
            performedNotes,
            performedNoteBeats,
            showNoteLabels,
            visibleMeasureCount,
            drawTies,
            simpleNoteLabels);

    /// <summary>
    /// Builds everything about a score's grand-staff rendering that does NOT depend on the
    /// playback cursor position: staff/barlines, ledger and beam geometry, notation glyphs, and
    /// note markers (including verdict coloring and the currently expected notes). Callers that
    /// re-render every tick only because
    /// the cursor moved (e.g. practice mode) can cache this result and skip straight to
    /// <see cref="ComposeScore"/> when the score, visible measure window, and verdicts are
    /// unchanged from the previous call — see <c>GrandStaffSceneCache</c>.
    /// </summary>
    internal static GrandStaffStaticScoreParts BuildStaticScoreParts(
        Score score,
        int firstVisibleMeasure,
        IReadOnlyDictionary<ScoreNote, Verdict>? verdicts = null,
        bool showNoteLabels = true,
        bool showFingerings = true,
        IReadOnlySet<ScoreNote>? expectedNotes = null,
        int visibleMeasureCount = GrandStaffLayout.DefaultVisibleMeasureCount,
        bool drawRests = false,
        bool drawTies = false,
        IReadOnlyDictionary<ScoreNote, ReviewMark>? reviewMarks = null,
        bool showLengthBars = false,
        bool simpleNoteLabels = false,
        bool simpleFingerings = false) =>
        BuildStaticScoreParts(
            score,
            firstVisibleMeasure,
            verdicts,
            showNoteLabels,
            showFingerings,
            expectedNotes,
            visibleMeasureCount,
            drawRests,
            drawTies,
            reviewMarks,
            showLengthBars,
            simpleNoteLabels,
            simpleFingerings,
            nameRowLift: null);

    /// <param name="nameRowLift">
    /// How far the treble staff goes over <see cref="GetTrebleLift"/> to keep its note names clear of the bass fingering
    /// (<see cref="GetNameRowLift"/>), or null to measure that from this window and lay it out again when it needs some.
    /// </param>
    private static GrandStaffStaticScoreParts BuildStaticScoreParts(
        Score score,
        int firstVisibleMeasure,
        IReadOnlyDictionary<ScoreNote, Verdict>? verdicts,
        bool showNoteLabels,
        bool showFingerings,
        IReadOnlySet<ScoreNote>? expectedNotes,
        int visibleMeasureCount,
        bool drawRests,
        bool drawTies,
        IReadOnlyDictionary<ScoreNote, ReviewMark>? reviewMarks,
        bool showLengthBars,
        bool simpleNoteLabels,
        bool simpleFingerings,
        NameRowLift? nameRowLift)
    {
        int clampedMeasure = ClampFirstVisibleMeasure(score, firstVisibleMeasure);
        var visibleNotes = new List<(ScoreNote Note, ScoreNoteLayout Layout)>();
        var visibleNoteAddresses = new List<ScoreNoteAddress>();
        // Pitch-based staff reassignment below exists for two genuinely ambiguous cases: (1) grand-staff
        // (dual-hand) content, where e.g. a left-hand passage written high enough visually belongs with the
        // right hand, and (2) an octave-shifted note (SoundingOctavesAboveNotated != 0), whose *notated*
        // pitch can legitimately land on a different staff than its sounding pitch's authored Staff — that's
        // how the octave-shift bracket feature decides which staff to draw it on. Neither case applies to a
        // single-staff score's ordinary (non-shifted) notes: there, an authored Staff.Treble note must stay
        // on the treble staff no matter how low its pitch is — ledger lines below the staff are ordinary
        // treble notation, not "actually bass" — and symmetrically for a bass-only score. Scanning the whole
        // score (not just the visible window) keeps this decision stable as the visible measure range changes.
        bool scoreUsesBothStaves = UsesBothStaves(score);
        // GetScoreNoteLayout below culls any note whose MeasureIndex falls outside
        // [clampedMeasure, clampedMeasure + visibleMeasureCount), so only that range can ever
        // contribute a note — bound the loop to it instead of scanning the whole score, which
        // otherwise makes every measure-window advance cost O(notes in the entire piece).
        int lastMeasureIndexExclusive = Math.Min(
            score.Measures.Count,
            clampedMeasure + visibleMeasureCount);
        bool reserveArrivingTieRoom = drawTies && HasArrivingTie(score, clampedMeasure);
        ScoreTimingIndex timing = ScoreTimingIndex.Create(score);
        IReadOnlyList<int> keyFifthsByMeasure = timing.KeyFifthsByMeasure;
        var notationMeasureLayouts = new Dictionary<int, ScoreNotationMeasureLayout>();
        var signatureChanges = new Dictionary<int, SignatureChange>();
        var graceNotes = new List<PlacedGraceNotes>();
        for (int measureIndex = clampedMeasure; measureIndex < lastMeasureIndexExclusive; measureIndex++)
        {
            ScoreMeasure measure = score.Measures[measureIndex];
            Staff[] notationStaves = GetScoreNotationStaves(score, measure, scoreUsesBothStaves);
            var measureNotes = new List<(ScoreNote Note, ScoreNoteLayout Layout)>(measure.Notes.Count);
            for (int noteIndex = 0; noteIndex < measure.Notes.Count; noteIndex++)
            {
                ScoreNote note = measure.Notes[noteIndex];
                ScoreNote notationNote = note with { Staff = notationStaves[noteIndex] };
                if (GrandStaffLayout.GetScoreNoteLayout(
                        notationNote,
                        score.TimeSignature,
                        clampedMeasure,
                        visibleMeasureCount) is not { } layout)
                {
                    continue;
                }

                measureNotes.Add((note, layout));
                visibleNoteAddresses.Add(new ScoreNoteAddress(measureIndex, noteIndex));
            }

            PlacedGraceNotes[] measureGraceNotes =
            [
                .. ScoreGraceSequence.Find(measure).Select(sequence =>
                {
                    int mainNoteIndex = Enumerable.Range(0, measure.Notes.Count)
                        .FirstOrDefault(index => sequence.IsBefore(measure.Notes[index]), -1);
                    return new PlacedGraceNotes(
                        measureIndex, sequence, mainNoteIndex < 0 ? sequence.Staff : notationStaves[mainNoteIndex]);
                }),
            ];
            graceNotes.AddRange(measureGraceNotes);

            // A window's first measure has its key and meter in the opening signatures.
            if (measureIndex > clampedMeasure)
            {
                double measureWidth =
                    GrandStaffLayout.MapScoreOnsetToX(score, measureIndex + 1, beatOffset: 0, clampedMeasure, visibleMeasureCount) -
                    GrandStaffLayout.MapScoreOnsetToX(score, measureIndex, beatOffset: 0, clampedMeasure, visibleMeasureCount);
                signatureChanges.Add(
                    measureIndex,
                    CreateSignatureChange(measure, keyFifthsByMeasure[measureIndex - 1], measureWidth));
            }

            ScoreNotationMeasureLayout measureLayout = CreateNotationMeasureLayout(
                score,
                measureIndex,
                keyFifthsByMeasure[measureIndex],
                signatureChanges.TryGetValue(measureIndex, out var signatureChange) ? signatureChange.Width : 0,
                clampedMeasure,
                reserveArrivingTieRoom && measureIndex == clampedMeasure,
                measureNotes,
                measureGraceNotes,
                drawRests,
                visibleMeasureCount);
            notationMeasureLayouts.Add(measureIndex, measureLayout);
            visibleNotes.AddRange(measureNotes.Select(item =>
                (item.Note, item.Layout with { X = measureLayout.GetHeadX(item.Note.BeatOffset) })));
        }

        ScoreDirectionMark[] directionMarks =
        [
            .. ScoreDirectionMark.Find(score).Where(mark =>
                GrandStaffDirectionBuilder.IsVisible(mark, clampedMeasure, lastMeasureIndexExclusive)),
        ];
        // The lane of dynamics and hairpins between the staves stands right under the treble notation, over the note names,
        // and the treble staff makes room for it.
        double betweenStavesLaneHeight = directionMarks.Any(mark => mark.Lane == ScoreDirectionLane.BetweenStaves)
            ? GetDirectionLaneHeight(ScoreDirectionLane.BetweenStaves)
            : 0;
        double trebleLift = GetTrebleLift(visibleNotes, keyFifthsByMeasure) + betweenStavesLaneHeight +
            (nameRowLift?.OffNotation ?? 0) + (nameRowLift?.ForStack ?? 0);
        var glyphs = CreateClefGlyphs(trebleLift);
        AddScoreSignatures(glyphs, score, timing, clampedMeasure, trebleLift);
        foreach (var (measureIndex, change) in signatureChanges)
        {
            if (score.Measures[measureIndex] is { TimeSignature: { } timeSignature, TimeSymbol: var timeSymbol })
            {
                double roomEndX = notationMeasureLayouts[measureIndex].StartX;
                AddTimeSignatureGlyphs(glyphs, timeSignature, timeSymbol, roomEndX - (change.MeterWidth / 2), trebleLift, roomEndX);
            }
        }

        AddKeyChangeGlyphs(glyphs, signatureChanges, notationMeasureLayouts, trebleLift);
        // Score pitch determines notation placement for unanchored bass-hand notes. A bass-register
        // note or isolated grand-staff chord anchors the explicit bass staff assignment. The source
        // hand still controls R/L fingerings independently of notation placement.
        var beamOverrides = new Dictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)>();
        var primaryBeams = new Dictionary<ScoreNote, GrandStaffBeam>();
        IReadOnlyList<StemmedBeam> stemmedBeams = BuildBeams(visibleNotes, beamOverrides, primaryBeams, trebleLift);
        var chordOverrides = new Dictionary<ScoreNote, ChordNoteOverride>();
        ApplyChordLayout(visibleNotes, chordOverrides, beamOverrides, trebleLift);
        List<GrandStaffBeam> beams = MoveBeamsToTheirStems(stemmedBeams, chordOverrides);
        beams.AddRange(BuildWholeNoteTremolos(visibleNotes, chordOverrides, trebleLift));
        Dictionary<ScoreNote, GrandStaffTremolo> tremolos =
            PlaceTremolos(visibleNotes, beamOverrides, chordOverrides, trebleLift);
        List<StaffInk> extraInk = drawRests
            ? AddRestGlyphs(
                glyphs,
                score,
                visibleNotes,
                beamOverrides,
                chordOverrides,
                notationMeasureLayouts,
                clampedMeasure,
                lastMeasureIndexExclusive,
                trebleLift)
            : [];
        extraInk.AddRange(GetWholeNoteTremoloInk(visibleNotes, tremolos));
        GrandStaffGraceGroup[] graceGroups =
        [
            .. graceNotes.Select(item => BuildGraceGroup(
                score,
                item,
                visibleNotes,
                beamOverrides,
                chordOverrides,
                notationMeasureLayouts[item.MeasureIndex],
                keyFifthsByMeasure[item.MeasureIndex],
                trebleLift)),
        ];
        extraInk.AddRange(graceNotes.Zip(graceGroups).SelectMany(item => item.Second.Chords, (item, chord) =>
        {
            Staff staff = item.First.DrawnStaff;
            var (top, bottom) = GrandStaffGraceNoteBuilder.GetInk(chord, GrandStaffLayout.GetRenderedStaffSpace(staff));
            return new StaffInk(item.First.MeasureIndex, staff, top, bottom);
        }));
        IReadOnlyList<GrandStaffTupletBracket> tupletBrackets = AddTuplets(
            score,
            visibleNotes,
            beamOverrides,
            primaryBeams,
            notationMeasureLayouts,
            keyFifthsByMeasure,
            drawRests,
            glyphs,
            extraInk,
            trebleLift);
        Dictionary<ScoreNote, AccidentalPlace> accidentalPlaces =
            PlaceAccidentals(visibleNotes, chordOverrides, keyFifthsByMeasure);
        Dictionary<ScoreNote, DotPlacement> dots = PlaceDots(
            score,
            visibleNotes,
            chordOverrides,
            accidentalPlaces,
            notationMeasureLayouts,
            drawRests);
        IReadOnlyList<float> barlineXs = GrandStaffLayout.GetScoreBarlineXs(score, clampedMeasure, visibleMeasureCount);
        // A row with a pickup or the last measures ends before its canvas does.
        double rowEndX = barlineXs.Count == 0 ? GrandStaffLayout.ScoreX1 : Math.Min(barlineXs[^1], GrandStaffLayout.ScoreX1);
        IReadOnlyList<ScoreTie> ties = drawTies
            ? BuildScoreTies(score, visibleNotes, beamOverrides, chordOverrides, rowEndX, trebleLift)
            : [];
        IReadOnlyDictionary<ScoreNote, MarkedChord> markedChords = GetMarkedChords(visibleNotes, keyFifthsByMeasure, trebleLift);
        IReadOnlyList<ScoreSlurArc> slurs = BuildScoreSlurs(
            score,
            visibleNotes,
            visibleNoteAddresses,
            chordOverrides,
            graceNotes,
            graceGroups,
            GetNotationInk(
                visibleNotes,
                beamOverrides,
                chordOverrides,
                markedChords,
                accidentalPlaces,
                graceNotes,
                graceGroups,
                glyphs,
                tupletBrackets,
                ties,
                keyFifthsByMeasure,
                trebleLift),
            scoreUsesBothStaves,
            clampedMeasure,
            lastMeasureIndexExclusive,
            rowEndX,
            trebleLift);
        int?[] labelRowIndexes = GrandStaffLayout.GetLabelRowIndexes(visibleNotes, namesRepeatsOnce: simpleNoteLabels);
        string?[] fingeringLabels = BuildFingeringLabels(visibleNotes, showFingerings, simpleFingerings, score.TimeSignature);
        int[] fingeringRows = new int[visibleNotes.Count];
        if (showFingerings && simpleFingerings)
        {
            var chords = Enumerable.Range(0, visibleNotes.Count)
                .Where(index => fingeringLabels[index] is not null)
                .GroupBy(index => (visibleNotes[index].Note.MeasureIndex, visibleNotes[index].Note.BeatOffset,
                    visibleNotes[index].Layout.Position.Staff, visibleNotes[index].Note.Staff));
            foreach (var chord in chords)
            {
                // Stack the lowest pitch nearest the staff above a chord, and the highest nearest below it.
                int row = 0;
                foreach (int index in chord.OrderBy(index => visibleNotes[index].Note.Staff == Staff.Treble
                    ? visibleNotes[index].Note.Pitch.MidiNumber : -visibleNotes[index].Note.Pitch.MidiNumber))
                {
                    fingeringRows[index] = row++;
                }
            }
        }

        double trebleNotationBottomY = IncludeDownwardOctaveShiftInNotationBottom(
            Staff.Treble,
            visibleNotes,
            IncludeDownwardTiesAndSlursInNotationBottom(
                Staff.Treble,
                ties,
                slurs,
                IncludeInkInNotationBottom(
                    Staff.Treble,
                    extraInk,
                    GrandStaffLayout.GetNotationBottomY(Staff.Treble, visibleNotes, beamOverrides, trebleLift))),
            trebleLift);
        double betweenStavesLaneY = trebleNotationBottomY - (betweenStavesLaneHeight / 2);
        trebleNotationBottomY -= betweenStavesLaneHeight;
        double bassNotationBottomY = IncludeDownwardOctaveShiftInNotationBottom(
            Staff.Bass,
            visibleNotes,
            IncludeDownwardTiesAndSlursInNotationBottom(
                Staff.Bass,
                ties,
                slurs,
                IncludeInkInNotationBottom(
                    Staff.Bass,
                    extraInk,
                    GrandStaffLayout.GetNotationBottomY(Staff.Bass, visibleNotes, beamOverrides))),
            trebleLift);
        Dictionary<(Staff Staff, int MeasureIndex), double> simpleBottomYs = [];
        if (showFingerings && simpleFingerings)
        {
            foreach (var measure in visibleNotes.GroupBy(item => (item.Layout.Position.Staff, item.Note.MeasureIndex)))
            {
                Staff staff = measure.Key.Staff;
                int measureIndex = measure.Key.MeasureIndex;
                double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(staff);
                var measureNotes = measure.ToArray();
                double bottom = IncludeDownwardOctaveShiftInNotationBottom(staff, measureNotes,
                    IncludeInkInNotationBottom(staff, extraInk.Where(ink => ink.MeasureIndex == measureIndex).ToArray(),
                        GrandStaffLayout.GetNotationBottomY(staff, measureNotes, beamOverrides, trebleLift)), trebleLift);
                foreach (var item in measureNotes)
                {
                    if (GetNoteAccidentalGlyph(item.Note, keyFifthsByMeasure[measureIndex]) is { } accidental)
                    {
                        double noteY = GrandStaffLayout.SeparateStaffY(item.Layout.Position.Y, staff, trebleLift);
                        bottom = Math.Min(bottom, noteY - (GetAccidentalInk(accidental).Below * staffSpace));
                    }
                }

                bottom = ties.Where(item => item.Staff == staff && item.Tie.CurveDirection == StemDirection.Down &&
                        item.FirstMeasure <= measureIndex && item.LastMeasure >= measureIndex)
                    .Select(item => Math.Min(item.Tie.Y0, item.Tie.Y1) - (GrandStaffTiePlacement.GetReachInStaffSpaces(item.Tie) * staffSpace))
                    .Concat(slurs.Where(item => item.Staff == staff && item.Slur.CurveDirection == StemDirection.Down &&
                            item.FirstMeasure <= measureIndex && item.LastMeasure >= measureIndex)
                        .Select(item => GrandStaffSlurPlacement.GetOuterY(item.Slur, staffSpace)))
                    .Append(bottom).Min();
                simpleBottomYs[measure.Key] = staff == Staff.Treble && betweenStavesLaneHeight > 0
                    ? Math.Min(bottom, trebleNotationBottomY) : bottom;
            }
        }

        double GetBelowFingeringY(int index) =>
            simpleBottomYs[(visibleNotes[index].Layout.Position.Staff, visibleNotes[index].Note.MeasureIndex)] -
            GrandStaffLayout.FingeringRowClearance - (fingeringRows[index] * SimpleFingeringRowSeparation);

        double GetBelowFingeringSpace(Staff staff, double notationBottomY) => simpleFingerings
            ? Enumerable.Range(0, visibleNotes.Count)
                .Where(index => fingeringLabels[index] is not null && visibleNotes[index].Note.Staff == Staff.Bass &&
                    visibleNotes[index].Layout.Position.Staff == staff)
                .Select(index => notationBottomY - GetBelowFingeringY(index) + GrandStaffLayout.FingeringRowClearance)
                .Append(0).Max()
            : 0;
        double trebleFingeringSpace = GetBelowFingeringSpace(Staff.Treble, trebleNotationBottomY);
        // Guards the treble staff's note-name rows from running into the bass staff below when several simultaneous
        // notes stack their names — see GetAnnotationRows's floorY parameter doc comment. Margin reuses
        // LabelRowSeparation (not the smaller AnnotationNotationGap/AnnotationBandPadding) because it's the constant
        // already calibrated to keep a rendered text row legible at the minimum canvas height (see its own doc
        // comment) — the smaller gap constants proved too thin to actually engage the clamp for realistic content. The
        // treble lift is room kept over the bass staff for its 8va line, so the floor rises with it, except for the parts
        // that the lane between the staves and a tall stack of names take.
        double trebleAnnotationFloorY = GrandStaffLayout.SeparateStaffY(GrandStaffLayout.BassLineYs[^1], Staff.Bass)
            + GrandStaffLayout.LabelRowSeparation + trebleLift - betweenStavesLaneHeight -
            (nameRowLift?.ForStack ?? 0);
        int trebleLabelRowCount =
            showNoteLabels ? GrandStaffLayout.GetLabelRowCount(Staff.Treble, visibleNotes, labelRowIndexes) : 0;
        AnnotationRows trebleAnnotationRows = GrandStaffLayout.GetAnnotationRows(
            trebleNotationBottomY - trebleFingeringSpace,
            trebleLabelRowCount,
            trebleAnnotationFloorY);
        double bassFingeringSpace = GetBelowFingeringSpace(Staff.Bass, bassNotationBottomY);
        AnnotationRows bassAnnotationRows = GrandStaffLayout.GetAnnotationRows(
            bassNotationBottomY - bassFingeringSpace,
            showNoteLabels ? GrandStaffLayout.GetLabelRowCount(Staff.Bass, visibleNotes, labelRowIndexes) : 0);

        ScoreEndingBracket[] endingBrackets =
        [
            .. ScoreEndingBracket.Find(score).Where(bracket =>
                bracket.FirstMeasure < lastMeasureIndexExclusive && bracket.LastMeasure >= clampedMeasure),
        ];
        // The upper fingering lane starts above everything that staff draws upward in the measure.
        bool hasMarksAboveStaves = directionMarks.Any(mark =>
            mark.Lane is ScoreDirectionLane.AboveStaves or ScoreDirectionLane.ChordSymbols);
        Dictionary<int, double> trebleNotationTopYByMeasure = showFingerings || endingBrackets.Length > 0 || hasMarksAboveStaves
            ? GetNotationTopYByMeasure(Staff.Treble, visibleNotes, beamOverrides, keyFifthsByMeasure, ties, slurs, extraInk, trebleLift)
            : [];
        Dictionary<int, double> bassNotationTopYByMeasure = showFingerings
            ? GetNotationTopYByMeasure(Staff.Bass, visibleNotes, beamOverrides, keyFifthsByMeasure, ties, slurs, extraInk, trebleLift)
            : [];
        double GetFingeringLaneY(Staff staff, int measureIndex) =>
            (staff == Staff.Treble ? trebleNotationTopYByMeasure : bassNotationTopYByMeasure)[measureIndex] +
                GrandStaffLayout.FingeringRowClearance;
        double GetFingeringY(int index)
        {
            var (note, layout) = visibleNotes[index];
            Staff staff = layout.Position.Staff;
            double rowOffset = fingeringRows[index] * SimpleFingeringRowSeparation;
            if (simpleFingerings && note.Staff == Staff.Bass)
            {
                return GetBelowFingeringY(index);
            }

            return GetFingeringLaneY(staff, note.MeasureIndex) + rowOffset;
        }
        // Everything on the treble staff moves with its lift, so its lowest row of text (the names, or else the lane between
        // the staves) stands the lift over where it would without one, and one more layout at the right lift is enough.
        double? lowestTrebleRowY = trebleAnnotationRows.LabelY ??
            (betweenStavesLaneHeight > 0 ? trebleNotationBottomY + GrandStaffLayout.LabelRowSeparation : null);
        Dictionary<int, int> trebleRowCountByMeasure = directionMarks
            .Where(mark => mark.Lane == ScoreDirectionLane.BetweenStaves)
            .SelectMany(mark => Enumerable.Range(
                mark.Start.MeasureIndex,
                (mark.End ?? mark.Start).MeasureIndex - mark.Start.MeasureIndex + 1))
            .Select(measureIndex => (MeasureIndex: measureIndex, RowCount: 1))
            .Concat(visibleNotes
                .Zip(labelRowIndexes)
                .Where(item => showNoteLabels && item.Second is not null && item.First.Layout.Position.Staff == Staff.Treble)
                .Select(item => (item.First.Note.MeasureIndex, RowCount: item.Second!.Value + 1)))
            .GroupBy(row => row.MeasureIndex)
            .ToDictionary(rows => rows.Key, rows => rows.Max(row => row.RowCount));
        if (nameRowLift is null)
        {
            // Cross-staff writing can put a left-hand stack under the treble staff or right-hand digits above the bass.
            // Reserve their ink in the gap even when note names are hidden.
            double simpleGapLift = 0;
            if (showFingerings && simpleFingerings)
            {
                double bassStaffTop = GrandStaffLayout.SeparateStaffY(GrandStaffLayout.BassLineYs[^1], Staff.Bass);
                double[] bassRightFingerings = Enumerable.Range(0, visibleNotes.Count)
                    .Where(index => fingeringLabels[index] is not null && visibleNotes[index].Note.Staff == Staff.Treble &&
                        visibleNotes[index].Layout.Position.Staff == Staff.Bass)
                    .Select(GetFingeringY).ToArray();
                if (trebleFingeringSpace > 0 || bassRightFingerings.Length > 0)
                {
                    double bassInkTop = bassRightFingerings.Select(y => y + GrandStaffLayout.FingeringRowClearance)
                        .Concat(bassNotationTopYByMeasure.Values).Append(bassStaffTop).Max();
                    double trebleInkBottom = trebleAnnotationRows.BandY0 ?? (trebleNotationBottomY - trebleFingeringSpace);
                    simpleGapLift = Math.Max(0, bassInkTop + GrandStaffLayout.FingeringRowClearance - trebleInkBottom);
                }
            }

            double nameLift = lowestTrebleRowY is { } trebleRowY
                ? GetNameRowLift(
                    trebleRowY - trebleLift + betweenStavesLaneHeight,
                    Math.Max(
                        trebleAnnotationRows.EffectiveLabelRowSeparation,
                        GrandStaffLayout.MinimumLabelScale * GrandStaffLayout.LabelRowSeparation),
                    trebleRowCountByMeasure,
                    visibleNotes,
                    simpleFingerings ? fingeringLabels.Select((label, index) =>
                        visibleNotes[index].Note.Staff == Staff.Bass ? null : label).ToArray() : fingeringLabels,
                    GetNotationTopYByMeasure(
                        Staff.Bass,
                        visibleNotes,
                        beamOverrides,
                        keyFifthsByMeasure,
                        ties,
                        slurs,
                        extraInk,
                        trebleLift,
                        includeOctaveShiftGuides: false))
                : 0;
            var neededLift = new NameRowLift(
                Math.Max(simpleGapLift, nameLift),
                GetNameStackLift(trebleAnnotationRows, trebleLabelRowCount, trebleAnnotationFloorY));
            if (neededLift != default)
            {
                return BuildStaticScoreParts(
                    score,
                    firstVisibleMeasure,
                    verdicts,
                    showNoteLabels,
                    showFingerings,
                    expectedNotes,
                    visibleMeasureCount,
                    drawRests,
                    drawTies,
                    reviewMarks,
                    showLengthBars,
                    simpleNoteLabels,
                    simpleFingerings,
                    neededLift);
            }
        }

        // A simultaneous label stack this compressed (e.g. a 3-note chord) no longer has room for full-size,
        // legibly separated rows, and here the label font itself shrinks by the same ratio the row spacing
        // compressed by. Row spacing and font size shrinking together preserves the row-gap-to-text-height
        // ratio a normal (uncompressed) row already has, so rows stay just as visually separated — smaller, but
        // not more cramped relative to their own size. Mild compression (e.g. two simultaneous notes) leaves
        // both alone, same full-size rendering as before this fix.
        bool isTrebleLabelStackSevere = IsLabelStackSevere(trebleAnnotationRows);
        bool isBassLabelStackSevere = IsLabelStackSevere(bassAnnotationRows);

        var lines = CreateStaffLines(trebleLift);
        var renderedNotes = new List<GrandStaffNote>();
        // A review mark is drawn once around the heads that share it: the notes of one prompt on one staff (a chord, or
        // one hand of a hands-together prompt). Numbering them here keeps the canvas from having to guess staves.
        var reviewMarkGroups = new Dictionary<(Staff Staff, double OnsetBeats), int>();

        var (barlineY0, barlineY1) = GetCursorLineYBounds(trebleLift);
        for (int boundary = 0; boundary < barlineXs.Count; boundary++)
        {
            double barlineX = barlineXs[boundary];
            if (GrandStaffBarlineSigns.GetRepeatSign(
                score, clampedMeasure + boundary, clampedMeasure, lastMeasureIndexExclusive) is { } repeatSign)
            {
                lines.Add(new GrandStaffLine(barlineX, barlineY0, barlineX, barlineY1, repeatSign));
                continue;
            }

            lines.Add(new GrandStaffLine(barlineX, barlineY0, barlineX, barlineY1, GrandStaffLineKind.Barline));
            bool isEndingBarline = boundary == barlineXs.Count - 1 && lastMeasureIndexExclusive == score.Measures.Count;
            if (isEndingBarline)
            {
                // The thin line ends the last measure, as any barline does, and the final barline is marked at the same X.
                // canvas.js draws its thick line after the thin one, outside the measure's time, in staff spaces (scene X
                // and staff spaces do not scale alike), and runs a staff that ends there on to it.
                lines.Add(new GrandStaffLine(barlineX, barlineY0, barlineX, barlineY1, GrandStaffLineKind.FinalBarline));
            }
        }

        foreach (var (measureIndex, layout) in notationMeasureLayouts)
        {
            // A repeat sign stops the axis short of its barline, so a line there marks where the measure's time starts or
            // ends. canvas.js leaves it out where it would stand against the sign.
            bool hasSignAtStart = GrandStaffBarlineSigns.GetRepeatSign(
                score, measureIndex, clampedMeasure, lastMeasureIndexExclusive) is not null;
            bool hasSignAtEnd = GrandStaffBarlineSigns.GetRepeatSign(
                score, measureIndex + 1, clampedMeasure, lastMeasureIndexExclusive) is not null;
            var beats = new List<double>();
            if (hasSignAtStart)
            {
                beats.Add(0);
            }

            // The measure's written beats, which are not the opening meter's when the meter has changed (an eighth in 3/8).
            double beatLength = MusicalTime.GetBeats(timing.MetersByMeasure[measureIndex].BeatNoteValue, score.TimeSignature);
            for (int beat = 1; beat * beatLength < layout.LengthInBeats - BeatComparisonTolerance; beat++)
            {
                beats.Add(beat * beatLength);
            }

            if (hasSignAtEnd)
            {
                beats.Add(layout.LengthInBeats);
            }

            foreach (double beat in beats)
            {
                double x = layout.GetTimeX(beat);
                lines.Add(new GrandStaffLine(x, barlineY0, x, barlineY1, GrandStaffLineKind.Beat));
            }
        }

        var noteAccidentalGlyphIndexes = new int?[visibleNotes.Count];
        for (int visibleNoteIndex = 0; visibleNoteIndex < visibleNotes.Count; visibleNoteIndex++)
        {
            var (note, layout) = visibleNotes[visibleNoteIndex];
            bool suppressChordStem = false;
            if (chordOverrides.TryGetValue(note, out var chordOverride))
            {
                layout = layout with { X = layout.X + (float)chordOverride.XOffset };
                suppressChordStem = chordOverride.SuppressStem;
            }

            Verdict? verdict = verdicts is not null && verdicts.TryGetValue(note, out var visibleVerdict)
                ? visibleVerdict
                : null;
            AnnotationRows annotationRows = layout.Position.Staff == Staff.Treble
                ? trebleAnnotationRows
                : bassAnnotationRows;
            double noteY = GrandStaffLayout.SeparateStaffY(layout.Position.Y, layout.Position.Staff, trebleLift);
            bool isBeamed = beamOverrides.TryGetValue(note, out var beamOverride);
            double scoreOnsetBeats = timing.GetMeasureStartBeats(note.MeasureIndex) + note.BeatOffset;
            double scoreEndBeats = scoreOnsetBeats + MusicalTime.GetBeats(note.NoteValue, score.TimeSignature);
            ReviewMark? reviewMark = reviewMarks is not null && reviewMarks.TryGetValue(note, out var visibleMark)
                ? visibleMark
                : null;
            int? reviewMarkGroup = null;
            if (reviewMark is not null)
            {
                var groupKey = (layout.Position.Staff, scoreOnsetBeats);
                if (!reviewMarkGroups.TryGetValue(groupKey, out int group))
                {
                    group = reviewMarkGroups.Count;
                    reviewMarkGroups[groupKey] = group;
                }

                reviewMarkGroup = group;
            }

            bool isSevereLabelCrowding = layout.Position.Staff == Staff.Treble
                ? isTrebleLabelStackSevere
                : isBassLabelStackSevere;
            bool hasStem = !suppressChordStem && layout.HasStem;
            StemDirection stemDirection = GetDrawnStemDirection(note, layout, beamOverrides, chordOverrides);
            double? renderedStemEndY = isBeamed
                ? beamOverride.StemEndY
                : layout.HasStem ? GetStemEndY(note, layout, stemDirection, trebleLift) : null;
            renderedNotes.Add(new GrandStaffNote(
                GetNoteLabel(note.Pitch, simpleNoteLabels),
                layout.X,
                noteY,
                DurationSeconds: 0,
                IsActive: expectedNotes?.Contains(note) == true,
                IsFilled: layout.HeadStyle == NoteHeadStyle.Filled,
                HasStem: hasStem,
                stemDirection,
                layout.HasDot,
                FlagCount: GetDrawnFlagCount(note, layout, beamOverrides, chordOverrides),
                verdict,
                StemEndY: renderedStemEndY,
                LabelY: showNoteLabels && labelRowIndexes[visibleNoteIndex] is { } labelRowIndex && annotationRows.LabelY is { } labelY
                    ? labelY - (labelRowIndex * annotationRows.EffectiveLabelRowSeparation)
                    : null,
                // Shrinks the label font in lockstep with the compressed row spacing above (see the comment
                // where isTrebleLabelStackSevere/isBassLabelStackSevere are computed) — 1.0 (full size, the
                // overwhelmingly common case) whenever this staff's labels aren't severely compressed.
                LabelFontScale: isSevereLabelCrowding
                    ? annotationRows.EffectiveLabelRowSeparation / GrandStaffLayout.LabelRowSeparation
                    : 1.0,
                ScoreOnsetBeats: scoreOnsetBeats,
                ScoreEndBeats: scoreEndBeats,
                // Detailed labels share a row; simple labels preserve each note's digit.
                Fingering: fingeringLabels[visibleNoteIndex],
                FingeringY: fingeringLabels[visibleNoteIndex] is null
                    ? null
                    : GetFingeringY(visibleNoteIndex),
                Address: visibleNoteAddresses[visibleNoteIndex],
                ReviewMark: reviewMark,
                ReviewMarkGroup: reviewMarkGroup,
                DotAnchorX: layout.HasDot ? dots[note].AnchorX : null,
                DotOffsetInHalfSpaces: layout.HasDot ? dots[note].OffsetInHalfSpaces : 0,
                DotLimitX: layout.HasDot ? dots[note].LimitX : null,
                IsWhole: IsWholeNote(layout),
                Tremolo: tremolos.GetValueOrDefault(note),
                IsFingeringBelow: fingeringLabels[visibleNoteIndex] is not null && simpleFingerings && note.Staff == Staff.Bass));
            lines.AddRange(layout.Position.LedgerLineYs.Select(
                y => new GrandStaffLine(
                    layout.X - LedgerLineHalfWidth,
                    GrandStaffLayout.SeparateStaffY(y, layout.Position.Staff, trebleLift),
                    layout.X + LedgerLineHalfWidth,
                    GrandStaffLayout.SeparateStaffY(y, layout.Position.Staff, trebleLift),
                    GrandStaffLineKind.Ledger,
                    IsWholeNoteLedger: IsWholeNote(layout))));
            string? accidentalGlyph = GetNoteAccidentalGlyph(note, keyFifthsByMeasure[note.MeasureIndex]);
            if (accidentalGlyph is not null)
            {
                noteAccidentalGlyphIndexes[visibleNoteIndex] = glyphs.Count;
                AccidentalPlace place = accidentalPlaces[note];
                glyphs.Add(new GrandStaffGlyph(
                    accidentalGlyph,
                    place.X,
                    noteY,
                    GrandStaffGlyphKind.Accidental,
                    GetAccidentalHeight(accidentalGlyph, layout.Position.Staff),
                    IsActive: expectedNotes?.Contains(note) == true,
                    Verdict: verdict,
                    NoteX: layout.X,
                    AnchorX: place.AnchorX));
            }

            // Staccato belongs near the notehead; other marks stack above the staff and stem, and a fermata over them.
            MarkStack marks = PlaceMarksAbove(
                note,
                noteY,
                layout,
                renderedStemEndY,
                stemDirection,
                markedChords.GetValueOrDefault(note),
                trebleLift);
            if (note.Fermata is { } fermata)
            {
                glyphs.Add(new GrandStaffGlyph(
                    fermata == ScoreFermata.Upright ? "𝄐" : "𝄑",
                    layout.X,
                    marks.FermataY ?? GrandStaffLayout.GetFermataY(fermata, noteY, layout, renderedStemEndY, trebleLift),
                    GrandStaffGlyphKind.Fermata,
                    GrandStaffLayout.FermataHeightInStaffSpaces
                        * GrandStaffLayout.GetRenderedStaffSpace(layout.Position.Staff)));
            }

            double renderedStaffSpace = GrandStaffLayout.GetRenderedStaffSpace(layout.Position.Staff);
            int stackedMarkCount = 0;
            foreach (var articulation in GetSetFlags(note.Articulation))
            {
                bool isStaccato = articulation == ScoreArticulation.Staccato;
                glyphs.Add(new GrandStaffGlyph(
                    GetArticulationGlyph(articulation),
                    layout.X,
                    isStaccato
                        ? GrandStaffLayout.GetStaccatoY(
                            markedChords[note].GetStaccatoHeadY(stemDirection, renderedStaffSpace), layout.Position.Staff, stemDirection, trebleLift)
                        : marks.Ys[stackedMarkCount++],
                    GrandStaffGlyphKind.Articulation,
                    GetMarkHeight(GetArticulationGlyph(articulation)) * renderedStaffSpace));
            }

            foreach (var ornament in GetSetFlags(note.Ornament))
            {
                glyphs.Add(new GrandStaffGlyph(
                    GetOrnamentGlyph(ornament),
                    layout.X,
                    marks.Ys[stackedMarkCount++],
                    GrandStaffGlyphKind.Ornament,
                    GetMarkHeight(GetOrnamentGlyph(ornament)) * renderedStaffSpace));
            }

            if (note.AccidentalMark is { } accidentalMark)
            {
                glyphs.Add(new GrandStaffGlyph(
                    GetAccidentalGlyph(accidentalMark),
                    layout.X,
                    marks.Ys[stackedMarkCount],
                    GrandStaffGlyphKind.AccidentalMark,
                    AccidentalMarkHeightInStaffSpaces * renderedStaffSpace));
            }
        }

        IReadOnlyList<GrandStaffBand> bands = BuildAnnotationBands(
            trebleAnnotationRows,
            bassAnnotationRows);
        IReadOnlyList<GrandStaffArpeggioMark> arpeggioMarks = BuildArpeggioMarks(visibleNotes, renderedNotes);
        lines.AddRange(BuildGlissandoLines(visibleNotes, renderedNotes));
        var octaveShifts = new List<GrandStaffOctaveShift>();
        AddOctaveShiftMarks(visibleNotes, renderedNotes, keyFifthsByMeasure, trebleLift, lines, glyphs, octaveShifts);
        IReadOnlyList<GrandStaffEndingBracket> endingBracketParts = endingBrackets.Length == 0
            ? []
            : BuildEndingBrackets(
                endingBrackets,
                clampedMeasure,
                lastMeasureIndexExclusive,
                barlineXs,
                trebleNotationTopYByMeasure,
                renderedNotes,
                trebleLift);
        IReadOnlyList<GrandStaffDirection> directions = GrandStaffDirectionBuilder.Build(
            directionMarks,
            GetDirectionLaneY,
            notationMeasureLayouts,
            clampedMeasure,
            lastMeasureIndexExclusive,
            rowEndX);
        // A window that reaches past what its canvas shows (a C7 over the treble staff) is moved, or just far enough
        // shrunk, to fit; every other window comes back exactly as laid out.
        return GrandStaffVerticalFit.Apply(new GrandStaffStaticScoreParts(
            lines,
            glyphs,
            renderedNotes,
            noteAccidentalGlyphIndexes,
            beams,
            bands,
            trebleAnnotationRows.LabelY,
            bassAnnotationRows.LabelY,
            [.. slurs.Select(slur => slur.Slur)],
            arpeggioMarks,
            [.. ties.Select(tie => tie.Tie)],
            endingBracketParts,
            timing,
            notationMeasureLayouts,
            GrandStaffVerticalFit.Identity)
        {
            LengthBars = showLengthBars && notationMeasureLayouts.Count > 0
                ? BuildScoreLengthBars()
                : [],
            HeadShifts = GetHeadShifts(visibleNotes, chordOverrides, barlineXs),
            OctaveShifts = octaveShifts,
            TupletBrackets = tupletBrackets,
            GraceGroups = graceGroups,
            Directions = directions,
            TrebleLift = trebleLift,
        });

        double GetDirectionLaneHeight(ScoreDirectionLane lane) =>
            GrandStaffDirectionBuilder.GetLaneHeightInStaffSpaces(directionMarks, lane) *
                GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble);

        // One height for the whole row, over or under everything else in it.
        double GetDirectionLaneY(ScoreDirectionLane lane)
        {
            double outward = GetDirectionLaneHeight(lane) / 2;
            switch (lane)
            {
                case ScoreDirectionLane.BetweenStaves:
                    return betweenStavesLaneY;
                case ScoreDirectionLane.AboveStaves or ScoreDirectionLane.ChordSymbols:
                    double topY = trebleNotationTopYByMeasure.Values
                        .Append(GrandStaffLayout.SeparateStaffY(GrandStaffLayout.TrebleLineYs[^1], Staff.Treble, trebleLift))
                        .Concat(endingBracketParts.Select(bracket => bracket.Y))
                        .Concat(renderedNotes
                            .Where((_, index) => visibleNotes[index].Layout.Position.Staff == Staff.Treble)
                            .Select(note => note.FingeringY + (FingeringInkReachInStaffSpaces *
                                GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble)))
                            .OfType<double>())
                        .Max();
                    bool isOverChordSymbols = lane == ScoreDirectionLane.AboveStaves &&
                        directionMarks.Any(mark => mark.Lane == ScoreDirectionLane.ChordSymbols);
                    return topY + outward + (isOverChordSymbols ? GetDirectionLaneHeight(ScoreDirectionLane.ChordSymbols) : 0);
                default:
                    bool isUnderDynamics = lane == ScoreDirectionLane.Pedal &&
                        directionMarks.Any(mark => mark.Lane == ScoreDirectionLane.BelowStaves);
                    return (bassAnnotationRows.BandY0 ?? (bassNotationBottomY - bassFingeringSpace)) - outward -
                        (isUnderDynamics ? GetDirectionLaneHeight(ScoreDirectionLane.BelowStaves) : 0);
            }
        }

        IReadOnlyList<GrandStaffLengthBar> BuildScoreLengthBars()
        {
            var noteYs = new Dictionary<ScoreNote, double>(ReferenceEqualityComparer.Instance);
            for (int index = 0; index < visibleNotes.Count; index++)
            {
                noteYs.TryAdd(visibleNotes[index].Note, renderedNotes[index].Y);
            }

            double GetNoteY(ScoreNote note)
            {
                if (noteYs.TryGetValue(note, out double y))
                {
                    return y;
                }

                // A plain press may still sound when the row starts. Recover the staff of its head from its own measure.
                ScoreMeasure source = score.Measures[note.MeasureIndex];
                Staff[] staves = GetScoreNotationStaves(score, source, scoreUsesBothStaves);
                for (int index = 0; index < source.Notes.Count; index++)
                {
                    ScoreNote sourceNote = source.Notes[index];
                    Staff staff = staves[index];
                    var position = GrandStaffLayout.GetPosition(GrandStaffLayout.GetNotatedPitch(sourceNote), staff);
                    noteYs.TryAdd(sourceNote, GrandStaffLayout.SeparateStaffY(position.Y, staff, trebleLift));
                }

                return noteYs[note];
            }

            return GrandStaffLengthBars.Build(
                score, timing, notationMeasureLayouts, clampedMeasure, lastMeasureIndexExclusive, GetNoteY);
        }
    }

    /// <summary>The grace notes before one moment of a measure, and the staff they are drawn on: their main note's.</summary>
    private readonly record struct PlacedGraceNotes(int MeasureIndex, ScoreGraceSequence Sequence, Staff DrawnStaff);

    private static GrandStaffGraceGroup BuildGraceGroup(
        Score score,
        PlacedGraceNotes graceNotes,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        IReadOnlyDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides,
        ScoreNotationMeasureLayout measureLayout,
        int keyFifths,
        double trebleLift)
    {
        var (measureIndex, sequence, staff) = graceNotes;
        var moment = visibleNotes
            .Where(item =>
                item.Note.MeasureIndex == measureIndex &&
                item.Note.BeatOffset == sequence.BeatOffset &&
                item.Layout.Position.Staff == staff)
            .ToArray();
        bool isBeforeBarline = moment.Length == 0 && sequence.BeatOffset >= measureLayout.LengthInBeats - BeatComparisonTolerance;
        var ownVoice = visibleNotes
            .Where(item =>
                item.Note.MeasureIndex == measureIndex &&
                item.Note.Staff == sequence.Staff &&
                item.Note.Voice == sequence.Voice &&
                (isBeforeBarline || sequence.IsBefore(item.Note)))
            .ToArray();
        return new GrandStaffGraceGroup(
            isBeforeBarline ? measureLayout.EndX
                : moment.Length > 0 ? moment.Min(item => GetHeadX(item, chordOverrides))
                : measureLayout.GetHeadX(sequence.BeatOffset),
            isBeforeBarline,
            GrandStaffGraceNoteBuilder.BuildChords(
                score.Measures[measureIndex],
                sequence,
                staff,
                voiceDirection: sequence.Voice is null || ownVoice.Length == 0
                    ? null
                    : GetDrawnStemDirection(ownVoice[^1].Note, ownVoice[^1].Layout, beamOverrides, chordOverrides),
                keyFifths,
                trebleLift));
    }

    private static bool UsesBothStaves(Score score) =>
        score.Measures.Any(measure => measure.Notes.Any(note => note.Staff == Staff.Treble)) &&
        score.Measures.Any(measure => measure.Notes.Any(note => note.Staff == Staff.Bass));

    /// <summary>The staff the head of <paramref name="note"/>, a note of <paramref name="score"/>, is drawn on.</summary>
    internal static Staff GetNotationStaff(Score score, ScoreNote note)
    {
        ScoreMeasure measure = score.Measures[note.MeasureIndex];
        Staff[] staves = GetScoreNotationStaves(score, measure, UsesBothStaves(score));
        for (int index = 0; index < measure.Notes.Count; index++)
        {
            if (ReferenceEquals(measure.Notes[index], note))
            {
                return staves[index];
            }
        }

        return GrandStaffLayout.GetLivePosition(GrandStaffLayout.GetNotatedPitch(note)).Staff;
    }

    // Where a score keeps its written staves, a held key stands on the written note it plays: the nearest one in time, because
    // both hands can have the same key at different times. Any other key stands where its pitch alone puts it.
    private static StaffPlacement GetHeldKeyPosition(Score score, ScoreTimingIndex timing, Pitch key, double beats)
    {
        ScoreNote? writtenNote = score.KeepsWrittenStaves
            ? score.Measures
                .SelectMany(measure => measure.Notes)
                .Where(note => note.Pitch.MidiNumber == key.MidiNumber)
                .MinBy(note => Math.Abs(timing.GetMeasureStartBeats(note.MeasureIndex) + note.BeatOffset - beats))
            : null;
        return writtenNote is null
            ? GrandStaffLayout.GetLivePosition(key)
            : GrandStaffLayout.GetPosition(GrandStaffLayout.GetNotatedPitch(writtenNote), writtenNote.Staff);
    }

    private static Staff[] GetScoreNotationStaves(Score score, ScoreMeasure measure, bool scoreUsesBothStaves)
    {
        if (score.KeepsWrittenStaves)
        {
            return [.. measure.Notes.Select(note => note.Staff)];
        }

        HashSet<int> trebleChordNotes = GetTrebleChordNotesCrossingMiddleC(measure);
        bool hasBassRegisterNote = measure.Notes.Any(candidate =>
            candidate.Staff == Staff.Bass &&
            GrandStaffLayout.GetLivePosition(GrandStaffLayout.GetNotatedPitch(candidate)).Staff == Staff.Bass);
        bool isGrandStaffChordOnlyMeasure = measure.Notes.Count > 1 &&
            measure.Notes.Any(candidate => candidate.Staff == Staff.Treble) &&
            measure.Notes.Any(candidate => candidate.Staff == Staff.Bass) &&
            measure.Notes.Skip(1).All(candidate => candidate.BeatOffset == measure.Notes[0].BeatOffset);

        return
        [
            .. measure.Notes.Select((note, index) => trebleChordNotes.Contains(index)
                ? Staff.Treble
                : !scoreUsesBothStaves && note.SoundingOctavesAboveNotated == 0
                    ? note.Staff
                    : note.Staff == Staff.Bass && (hasBassRegisterNote || isGrandStaffChordOnlyMeasure)
                        ? Staff.Bass
                        : GrandStaffLayout.GetLivePosition(GrandStaffLayout.GetNotatedPitch(note)).Staff),
        ];
    }

    // Keep a written treble chord together when its lower notes cross middle C: splitting the chord by pitch would
    // join its beam to a note on the bass staff. Unrelated simultaneous voices keep their usual pitch-based routing.
    private static HashSet<int> GetTrebleChordNotesCrossingMiddleC(ScoreMeasure measure)
    {
        var result = new HashSet<int>();
        for (int start = 0; start < measure.Notes.Count;)
        {
            ScoreNote first = measure.Notes[start];
            int end = start + 1;
            while (end < measure.Notes.Count && measure.Notes[end].IsChordContinuation &&
                measure.Notes[end].Staff == first.Staff && measure.Notes[end].BeatOffset == first.BeatOffset)
            {
                end++;
            }

            if (first.Staff == Staff.Treble && end - start > 1)
            {
                bool hasBassPitch = false;
                bool hasTreblePitch = false;
                for (int index = start; index < end; index++)
                {
                    Staff pitchStaff = GrandStaffLayout.GetLivePosition(
                        GrandStaffLayout.GetNotatedPitch(measure.Notes[index])).Staff;
                    hasBassPitch |= pitchStaff == Staff.Bass;
                    hasTreblePitch |= pitchStaff == Staff.Treble;
                }

                if (hasBassPitch && hasTreblePitch)
                {
                    for (int index = start; index < end; index++)
                    {
                        result.Add(index);
                    }
                }
            }

            start = end;
        }

        return result;
    }

    /// <param name="Ys">The stacked marks' centres from the note outwards: articulations, ornaments, the accidental mark.</param>
    /// <param name="FermataY">The centre of an upright fermata, outside all of them.</param>
    /// <param name="TopY">The top of the outermost one, or null for a note without any.</param>
    private readonly record struct MarkStack(IReadOnlyList<double> Ys, double? FermataY, double? TopY);

    /// <param name="TopInkY">The top of its highest head or printed accidental.</param>
    /// <param name="OtherHeadYs">The heads of the staff's other voices at its moment, from the lowest one up.</param>
    private readonly record struct MarkedChord(
        double TopInkY,
        double TopHeadY,
        double BottomHeadY,
        IReadOnlyList<double> OtherHeadYs)
    {
        /// <summary>
        /// The head that a staccato dot stands beside: the dot is on the side of the heads, so outside the one farthest from
        /// the stem's end, and outside another voice's head that stands where it would be.
        /// </summary>
        internal double GetStaccatoHeadY(StemDirection stemDirection, double staffSpace)
        {
            // A dot is at most 1.5 staff spaces from its head, and 0.5 more still touches the next one.
            const double dotReachInStaffSpaces = 2.1;
            int sign = stemDirection == StemDirection.Down ? 1 : -1;
            double headY = sign > 0 ? TopHeadY : BottomHeadY;
            foreach (double otherY in OtherHeadYs.OrderBy(otherY => sign * otherY))
            {
                double distance = sign * (otherY - headY);
                if (distance > 0 && distance < dotReachInStaffSpaces * staffSpace)
                {
                    headY = otherY;
                }
            }

            return headY;
        }
    }

    /// <summary>
    /// The extent of the chord (or single note) of each note that has a mark: MusicXML puts a chord's marks on its first note,
    /// usually the lowest one.
    /// </summary>
    private static Dictionary<ScoreNote, MarkedChord> GetMarkedChords(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> notes,
        IReadOnlyList<int> keyFifthsByMeasure,
        double trebleLift)
    {
        var markedChords = new Dictionary<ScoreNote, MarkedChord>();
        foreach (var chord in BuildChordGroups(notes).Where(chord => chord.Any(item =>
            item.Note.Articulation is not null || item.Note.Ornament is not null || item.Note.AccidentalMark is not null ||
            item.Note.Fermata is not null)))
        {
            var (firstNote, firstLayout) = chord[0];
            Staff staff = firstLayout.Position.Staff;
            var extent = new MarkedChord(
                GetHighestHeadInkY(staff, chord, keyFifthsByMeasure, trebleLift),
                GrandStaffLayout.SeparateStaffY(chord.Max(item => item.Layout.Position.Y), staff, trebleLift),
                GrandStaffLayout.SeparateStaffY(chord.Min(item => item.Layout.Position.Y), staff, trebleLift),
                [
                    .. notes
                        .Where(item => item.Note.MeasureIndex == firstNote.MeasureIndex &&
                            item.Note.BeatOffset == firstNote.BeatOffset &&
                            item.Layout.Position.Staff == staff)
                        .Except(chord)
                        .Select(item => GrandStaffLayout.SeparateStaffY(item.Layout.Position.Y, staff, trebleLift))
                        .Order(),
                ]);
            foreach (var (note, _) in chord)
            {
                markedChords[note] = extent;
            }
        }

        return markedChords;
    }

    /// <summary>
    /// Where the marks over a note stand (a staccato dot is not one of them): outside its staff, stem and beam, clear of its
    /// chord's heads and accidentals and of its staccato dot, and each clear of the one under it and of another voice's heads.
    /// </summary>
    private static MarkStack PlaceMarksAbove(
        ScoreNote note,
        double noteY,
        ScoreNoteLayout layout,
        double? stemEndY,
        StemDirection stemDirection,
        MarkedChord chord,
        double trebleLift)
    {
        double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(layout.Position.Staff);
        List<double> heights =
        [
            .. GetSetFlags(note.Articulation).Where(mark => mark != ScoreArticulation.Staccato)
                .Select(mark => GetMarkHeight(GetArticulationGlyph(mark))),
            .. GetSetFlags(note.Ornament).Select(mark => GetMarkHeight(GetOrnamentGlyph(mark))),
        ];
        if (note.AccidentalMark is not null)
        {
            heights.Add(AccidentalMarkHeightInStaffSpaces);
        }

        bool hasUprightFermata = note.Fermata == ScoreFermata.Upright;
        if (heights.Count == 0 && !hasUprightFermata)
        {
            return new MarkStack([], FermataY: null, TopY: null);
        }

        double topY = chord.TopInkY;
        if (stemDirection == StemDirection.Down && note.Articulation?.HasFlag(ScoreArticulation.Staccato) == true)
        {
            double dotY = GrandStaffLayout.GetStaccatoY(
                chord.GetStaccatoHeadY(stemDirection, staffSpace), layout.Position.Staff, stemDirection, trebleLift);
            topY = Math.Max(topY, dotY + (GrandStaffLayout.StaccatoHeightInStaffSpaces * staffSpace / 2));
        }

        var ys = new List<double>(heights.Count);
        double PlaceNext(double heightInStaffSpaces, double lowestY)
        {
            double y = Math.Max(
                ys.Count == 0 ? lowestY : double.NegativeInfinity,
                topY + ((MarkGapInStaffSpaces + (heightInStaffSpaces / 2)) * staffSpace));
            double headClearance = staffSpace *
                (GrandStaffLayout.NoteHeadHalfHeightInStaffSpaces + MarkGapInStaffSpaces + (heightInStaffSpaces / 2));
            foreach (double headY in chord.OtherHeadYs)
            {
                if (Math.Abs(y - headY) < headClearance)
                {
                    y = headY + headClearance;
                }
            }

            topY = y + (heightInStaffSpaces * staffSpace / 2);
            return y;
        }

        foreach (double height in heights)
        {
            double lowestY = GrandStaffLayout.GetPointGlyphY(noteY, layout, stemEndY, trebleLift) +
                (((height / 2) - LowestMarkInsetInStaffSpaces) * staffSpace);
            ys.Add(PlaceNext(height, lowestY));
        }

        double? fermataY = hasUprightFermata
            ? PlaceNext(
                GrandStaffLayout.FermataHeightInStaffSpaces,
                GrandStaffLayout.GetFermataY(ScoreFermata.Upright, noteY, layout, stemEndY, trebleLift))
            : null;
        return new MarkStack(ys, fermataY, topY);
    }

    /// <summary>A score's tie, with the staff it is on and the visible measures it spans, for the rows that must clear it.</summary>
    private readonly record struct ScoreTie(GrandStaffTie Tie, Staff Staff, int FirstMeasure, int LastMeasure);

    /// <summary>
    /// The ties of a score's visible notes. A tie joins a note to its continuation
    /// (<see cref="ScoreDerivation.FindTieContinuation"/>). When the continuation is outside the visible measures, the tie is
    /// a half tie running to the row's last barline; a continuation whose first note is outside the window gets a half tie from the
    /// left edge, which is the way the live view draws a tie that leaves its window.
    /// </summary>
    private static List<ScoreTie> BuildScoreTies(
        Score score,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        IReadOnlyDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides,
        double rowEndX,
        double trebleLift)
    {
        var ties = new List<ScoreTie>();
        var visibleIndexByNote = new Dictionary<ScoreNote, int>();
        var noteheads = new GrandStaffTieNotehead[visibleNotes.Count];
        for (int index = 0; index < visibleNotes.Count; index++)
        {
            var (note, layout) = visibleNotes[index];
            visibleIndexByNote[note] = index;
            chordOverrides.TryGetValue(note, out var chordOverride);
            StemDirection stemDirection = GetDrawnStemDirection(note, layout, beamOverrides, chordOverrides);
            double? stemEndY = !layout.HasStem || chordOverride.SuppressStem
                ? null
                : beamOverrides.TryGetValue(note, out var beamOverride)
                    ? beamOverride.StemEndY
                    : GetStemEndY(note, layout, stemDirection, trebleLift);
            noteheads[index] = new GrandStaffTieNotehead(
                layout.X + (float)chordOverride.XOffset,
                GrandStaffLayout.SeparateStaffY(layout.Position.Y, layout.Position.Staff, trebleLift),
                layout.X,
                layout.Position.Staff,
                stemDirection,
                stemEndY,
                IsWholeNote(layout));
        }

        // Continuations whose tie starts before the visible measures: their origin is in the previous measure.
        var continuationsWithVisibleOrigin = new HashSet<ScoreNote>();
        for (int index = 0; index < visibleNotes.Count; index++)
        {
            ScoreNote note = visibleNotes[index].Note;
            if (!note.TiesToNext)
            {
                continue;
            }

            GrandStaffTieNotehead start = noteheads[index];
            ScoreNote? continuation = ScoreDerivation.FindTieContinuation(score, note);
            if (continuation is null)
            {
                continue;
            }

            GrandStaffTieNotehead? end = null;
            if (visibleIndexByNote.TryGetValue(continuation, out int continuationIndex))
            {
                end = noteheads[continuationIndex];
                continuationsWithVisibleOrigin.Add(continuation);
            }

            ties.Add(new ScoreTie(
                GrandStaffTiePlacement.Create(
                    start,
                    end,
                    rowEndX,
                    isActive: false,
                    noteheads,
                    trebleLift),
                start.Staff,
                note.MeasureIndex,
                end is null ? note.MeasureIndex : continuation.MeasureIndex));
        }

        if (visibleNotes.Count == 0)
        {
            return ties;
        }

        int firstVisibleMeasure = visibleNotes.Min(item => item.Note.MeasureIndex);
        int previousMeasure = firstVisibleMeasure - 1;
        if (previousMeasure >= 0)
        {
            foreach (ScoreNote origin in score.Measures[previousMeasure].Notes.Where(note => note.TiesToNext))
            {
                if (ScoreDerivation.FindTieContinuation(score, origin) is { } continuation &&
                    visibleIndexByNote.TryGetValue(continuation, out int continuationIndex) &&
                    !continuationsWithVisibleOrigin.Contains(continuation))
                {
                    GrandStaffTieNotehead end = noteheads[continuationIndex];
                    ties.Add(new ScoreTie(
                        GrandStaffTiePlacement.Create(
                            start: null,
                            end,
                            GrandStaffLayout.ScoreX0,
                            isActive: false,
                            noteheads,
                            trebleLift),
                        end.Staff,
                        continuation.MeasureIndex,
                        continuation.MeasureIndex));
                }
            }
        }

        return ties;
    }

    private readonly record struct DotPlacement(double AnchorX, int OffsetInHalfSpaces, double? LimitX);

    /// <summary>
    /// Where each dotted note's dot goes: in a space, so that of a note on a line is in the space above it, or below it when
    /// another dot of the same moment has that space, and right of every head of that moment on the staff, in one column.
    /// The column's limit is the next thing in the measure that reaches the height of one of its dots.
    /// </summary>
    private static Dictionary<ScoreNote, DotPlacement> PlaceDots(
        Score score,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides,
        IReadOnlyDictionary<ScoreNote, AccidentalPlace> accidentalPlaces,
        IReadOnlyDictionary<int, ScoreNotationMeasureLayout> measureLayouts,
        bool drawRests)
    {
        // A head is 0.87 staff space high and a dot 0.4 to 0.55, so they meet when less than 0.75 apart: one half space. An
        // accidental and a rest are about three high.
        const int headReachInHalfSpaces = 1;
        const int tallGlyphReachInHalfSpaces = 3;
        const int middleLineOffset = 4;

        var dots = new Dictionary<ScoreNote, DotPlacement>();
        foreach (var moment in visibleNotes.GroupBy(item =>
            (item.Note.MeasureIndex, item.Note.BeatOffset, item.Layout.Position.Staff)))
        {
            var (measureIndex, beatOffset, staff) = moment.Key;
            var offsetsInHalfSpaces = new List<(ScoreNote Note, int Offset)>();
            var takenSpaces = new HashSet<int>();
            // A note in a space has no choice, so it goes first.
            foreach (var (note, layout) in moment
                .Where(item => item.Layout.HasDot)
                .OrderBy(item => GrandStaffLayout.IsOnLine(item.Layout.Position))
                .ThenByDescending(item => item.Layout.Position.DiatonicPosition.DiatonicOffset))
            {
                int position = layout.Position.DiatonicPosition.DiatonicOffset;
                int offset = !GrandStaffLayout.IsOnLine(layout.Position)
                    ? 0
                    : takenSpaces.Contains(position + 1) ? -1 : 1;
                takenSpaces.Add(position + offset);
                offsetsInHalfSpaces.Add((note, offset));
            }

            if (offsetsInHalfSpaces.Count == 0)
            {
                continue;
            }

            double limitX = double.PositiveInfinity;
            void LimitTo(double x, int position, int reachInHalfSpaces)
            {
                if (takenSpaces.Any(space => Math.Abs(space - position) <= reachInHalfSpaces))
                {
                    limitX = Math.Min(limitX, x);
                }
            }

            foreach (var later in visibleNotes.Where(item =>
                item.Note.MeasureIndex == measureIndex &&
                item.Note.BeatOffset > beatOffset &&
                item.Layout.Position.Staff == staff))
            {
                int position = later.Layout.Position.DiatonicPosition.DiatonicOffset;
                LimitTo(GetHeadX(later, chordOverrides), position, headReachInHalfSpaces);
                if (accidentalPlaces.TryGetValue(later.Note, out AccidentalPlace accidental))
                {
                    LimitTo(accidental.X, position, tallGlyphReachInHalfSpaces);
                }
            }

            if (drawRests)
            {
                foreach (ScoreRest rest in score.Measures[measureIndex].Rests.Where(rest =>
                    !rest.IsMeasureRest && rest.Staff == staff && rest.BeatOffset > beatOffset))
                {
                    LimitTo(
                        measureLayouts[measureIndex].GetHeadX(rest.BeatOffset),
                        middleLineOffset,
                        tallGlyphReachInHalfSpaces);
                }
            }

            double anchorX = moment.Max(item => GetHeadX(item, chordOverrides));
            foreach (var (note, offset) in offsetsInHalfSpaces)
            {
                dots[note] = new DotPlacement(anchorX, offset, double.IsFinite(limitX) ? limitX : null);
            }
        }

        return dots;
    }

    private static StemDirection GetDrawnStemDirection(
        ScoreNote note,
        ScoreNoteLayout layout,
        IReadOnlyDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides)
    {
        if (beamOverrides.TryGetValue(note, out var beamOverride))
        {
            return beamOverride.Direction;
        }

        return chordOverrides.TryGetValue(note, out var chordOverride)
            ? chordOverride.DirectionOverride ?? layout.StemDirection
            : layout.StemDirection;
    }

    private static int GetDrawnFlagCount(
        ScoreNote note,
        ScoreNoteLayout layout,
        IReadOnlyDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides)
    {
        if (chordOverrides.TryGetValue(note, out var chordOverride) && chordOverride.SuppressStem)
        {
            return 0;
        }

        return beamOverrides.TryGetValue(note, out var beamOverride)
            ? layout.FlagCount - beamOverride.BeamCount
            : layout.FlagCount;
    }

    /// <summary>The room that something on a staff takes which no note carries: a rest off the middle line, or a tuplet's bracket.</summary>
    private readonly record struct StaffInk(int MeasureIndex, Staff Staff, double TopY, double BottomY);

    /// <summary>
    /// Draws visible rests at their written beats, except whole-measure rests, which are centered in the measure. A rest
    /// stands on its staff's middle line unless another voice has a note there at that moment; those that moved are returned.
    /// </summary>
    private static List<StaffInk> AddRestGlyphs(
        List<GrandStaffGlyph> glyphs,
        Score score,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        IReadOnlyDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides,
        IReadOnlyDictionary<int, ScoreNotationMeasureLayout> notationMeasureLayouts,
        int firstMeasureIndex,
        int lastMeasureIndexExclusive,
        double trebleLift)
    {
        var movedRests = new List<StaffInk>();
        for (int measureIndex = firstMeasureIndex; measureIndex < lastMeasureIndexExclusive; measureIndex++)
        {
            ScoreMeasure measure = score.Measures[measureIndex];
            foreach (ScoreRest rest in measure.Rests)
            {
                int denominator = rest.IsMeasureRest ? 1 : rest.NoteValue.Denominator;
                if (GetRestGlyph(denominator) is not { } restGlyph)
                {
                    continue;
                }

                ScoreNotationMeasureLayout layout = notationMeasureLayouts[measureIndex];
                double x = rest.IsMeasureRest
                    ? (layout.StartX + layout.EndX) / 2
                    : layout.GetHeadX(rest.BeatOffset);
                IReadOnlyList<float> staffLines = rest.Staff == Staff.Treble
                    ? GrandStaffLayout.TrebleLineYs
                    : GrandStaffLayout.BassLineYs;
                double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(rest.Staff);
                double centerY = GrandStaffLayout.SeparateStaffY(staffLines[RestStaffLineIndex], rest.Staff, trebleLift);
                double verticalOffset = denominator switch { 1 => 0.75, 2 => 0.25, _ => 0 };
                double y = centerY + (verticalOffset * staffSpace);
                var (above, below) = GetRestInk(restGlyph);
                above *= staffSpace;
                below *= staffSpace;
                int movedSpaces = rest.IsMeasureRest
                    ? 0
                    : GetRestShiftInStaffSpaces(rest, y + above, y - below, visibleNotes, beamOverrides, chordOverrides, trebleLift);
                if (movedSpaces != 0)
                {
                    y += movedSpaces * staffSpace;
                    movedRests.Add(new StaffInk(measureIndex, rest.Staff, y + above, y - below));
                }

                glyphs.Add(new GrandStaffGlyph(
                    restGlyph,
                    x,
                    y,
                    GrandStaffGlyphKind.Rest,
                    2 * Math.Max(above, below),
                    Dots: rest.IsMeasureRest ? 0 : rest.NoteValue.Dots));
            }
        }

        return movedRests;
    }

    /// <summary>
    /// How many whole staff spaces (so it keeps its place among the lines) a rest moves off the notes another voice plays at
    /// its moment: over them when they belong to the lower voice, whose stems point down, or to the left hand's written staff,
    /// and under them otherwise.
    /// </summary>
    private static int GetRestShiftInStaffSpaces(
        ScoreRest rest,
        double restTopY,
        double restBottomY,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        IReadOnlyDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides,
        double trebleLift)
    {
        var notes = visibleNotes
            .Where(item => item.Note.MeasureIndex == rest.MeasureIndex &&
                Math.Abs(item.Note.BeatOffset - rest.BeatOffset) < BeatComparisonTolerance &&
                item.Layout.Position.Staff == rest.Staff)
            .ToArray();
        if (notes.Length == 0)
        {
            return 0;
        }

        double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(rest.Staff);
        double headReach = (GrandStaffLayout.NoteHeadHalfHeightInStaffSpaces + MarkGapInStaffSpaces) * staffSpace;
        double topY = notes.Max(item => GrandStaffLayout.SeparateStaffY(item.Layout.Position.Y, rest.Staff, trebleLift)) + headReach;
        double bottomY = notes.Min(item => GrandStaffLayout.SeparateStaffY(item.Layout.Position.Y, rest.Staff, trebleLift)) - headReach;
        if (restBottomY >= topY || restTopY <= bottomY)
        {
            return 0;
        }

        bool goesOver = notes[0].Note.Staff != rest.Staff
            ? rest.Staff == Staff.Treble
            : GetDrawnStemDirection(notes[0].Note, notes[0].Layout, beamOverrides, chordOverrides) == StemDirection.Down;
        foreach (var (note, layout) in notes.Where(item => item.Layout.HasStem))
        {
            StemDirection direction = GetDrawnStemDirection(note, layout, beamOverrides, chordOverrides);
            double stemEndY = beamOverrides.TryGetValue(note, out var beamOverride)
                ? beamOverride.StemEndY
                : GetStemEndY(note, layout, direction, trebleLift);
            topY = Math.Max(topY, stemEndY + (MarkGapInStaffSpaces * staffSpace));
            bottomY = Math.Min(bottomY, stemEndY - (MarkGapInStaffSpaces * staffSpace));
        }

        return goesOver
            ? (int)Math.Ceiling((topY - restBottomY) / staffSpace)
            : -(int)Math.Ceiling((restTopY - bottomY) / staffSpace);
    }

    /// <summary>
    /// The glyph for the written rest value, independent of dots or tuplet timing.
    /// </summary>
    private static string? GetRestGlyph(int denominator) => denominator switch
    {
        1 => "𝄻",
        2 => "𝄼",
        4 => "𝄽",
        8 => "𝄾",
        16 => "𝄿",
        32 => "𝅀",
        64 => "𝅁",
        128 => "𝅂",
        _ => null,
    };

    /// <summary>
    /// One vertical arpeggio mark per real MusicXML chord (a contiguous
    /// <see cref="ScoreNote.IsChordContinuation"/> run — see <see cref="BuildChordGroups"/>, the
    /// same anchor <see cref="ApplyChordLayout"/> uses for notehead displacement) that carries an
    /// <see cref="ScoreNote.Arpeggio"/> mark on any member. A single non-chord note carrying an
    /// arpeggio mark (musically meaningless but not disallowed by the MusicXML schema) renders
    /// nothing, resolving Task 9's open question toward "ignore" rather than "throw": it is valid,
    /// already-imported data, not a new error condition to invent at render time.
    /// </summary>
    private static IReadOnlyList<GrandStaffArpeggioMark> BuildArpeggioMarks(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> notes,
        IReadOnlyList<GrandStaffNote> renderedNotes)
    {
        var marks = new List<GrandStaffArpeggioMark>();
        int index = 0;
        foreach (var group in BuildChordGroups(notes))
        {
            int groupStart = index;
            index += group.Count;
            if (group.Count < 2)
            {
                continue;
            }

            ScoreArpeggio? arpeggio = group
                .Select(item => item.Note.Arpeggio)
                .FirstOrDefault(value => value is not null);
            if (arpeggio is not { } markKind)
            {
                continue;
            }

            double minX = double.MaxValue;
            double minY = double.MaxValue;
            double maxY = double.MinValue;
            for (int memberIndex = groupStart; memberIndex < index; memberIndex++)
            {
                minX = Math.Min(minX, renderedNotes[memberIndex].X);
                minY = Math.Min(minY, renderedNotes[memberIndex].Y);
                maxY = Math.Max(maxY, renderedNotes[memberIndex].Y);
            }

            marks.Add(new GrandStaffArpeggioMark(
                minX - ArpeggioMarkHorizontalOffset,
                minY,
                maxY,
                markKind == ScoreArpeggio.NonArpeggiate));
        }

        return marks;
    }

    /// <summary>
    /// A score's slur as a window shows it, with the staff whose notation it belongs to (none when it joins the two staves)
    /// and the visible measures it spans, for the rows that must clear it.
    /// </summary>
    private readonly record struct ScoreSlurArc(GrandStaffSlur Slur, Staff? Staff, int FirstMeasure, int LastMeasure);

    /// <summary>Something drawn on a staff that a slur keeps clear of, and the note it belongs to when it is part of one.</summary>
    private readonly record struct NotationInk(ScoreNote? Note, Staff Staff, double X0, double X1, double TopY, double BottomY);

    /// <summary>
    /// What a window draws on and around its staves that a slur must not run through: heads, stems, accidentals, marks, grace
    /// notes, rests, tuplets and ties. A beam needs no ink of its own: an arch that clears two stems clears the line between
    /// their ends.
    /// </summary>
    private static List<NotationInk> GetNotationInk(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        IReadOnlyDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides,
        IReadOnlyDictionary<ScoreNote, MarkedChord> markedChords,
        IReadOnlyDictionary<ScoreNote, AccidentalPlace> accidentalPlaces,
        IReadOnlyList<PlacedGraceNotes> graceNotes,
        IReadOnlyList<GrandStaffGraceGroup> graceGroups,
        IReadOnlyList<GrandStaffGlyph> glyphs,
        IReadOnlyList<GrandStaffTupletBracket> tupletBrackets,
        IReadOnlyList<ScoreTie> ties,
        IReadOnlyList<int> keyFifthsByMeasure,
        double trebleLift)
    {
        var ink = new List<NotationInk>();
        double betweenStavesY = (GrandStaffLayout.SeparateStaffY(GrandStaffLayout.TrebleLineYs[0], Staff.Treble, trebleLift) +
            GrandStaffLayout.SeparateStaffY(GrandStaffLayout.BassLineYs[^1], Staff.Bass)) / 2;

        void AddAround(ScoreNote? note, Staff staff, double x, double topY, double bottomY) =>
            ink.Add(new NotationInk(note, staff, x - NoteheadHalfWidth, x + NoteheadHalfWidth, topY, bottomY));

        foreach (var item in visibleNotes)
        {
            var (note, layout) = item;
            Staff staff = layout.Position.Staff;
            double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(staff);
            double headReach = GrandStaffLayout.NoteHeadHalfHeightInStaffSpaces * staffSpace;
            double x = GetHeadX(item, chordOverrides);
            double y = GrandStaffLayout.SeparateStaffY(layout.Position.Y, staff, trebleLift);
            StemDirection stemDirection = GetDrawnStemDirection(note, layout, beamOverrides, chordOverrides);
            double? stemEndY = GetDrawnStemEndY(item, beamOverrides, chordOverrides, trebleLift);
            AddAround(note, staff, x, y + headReach, y - headReach);
            if (stemEndY is { } endY)
            {
                double stemX = x + ((stemDirection == StemDirection.Up ? 1 : -1) * NoteheadHalfWidth);
                ink.Add(new NotationInk(
                    note, staff, Math.Min(x, stemX), Math.Max(x, stemX), Math.Max(y, endY), Math.Min(y, endY)));
            }

            if (accidentalPlaces.TryGetValue(note, out AccidentalPlace accidental) &&
                GetNoteAccidentalGlyph(note, keyFifthsByMeasure[note.MeasureIndex]) is { } accidentalGlyph)
            {
                // Not the note's own: one on the slur's last note stands between its ends.
                var (above, below, _) = GetAccidentalInk(accidentalGlyph);
                AddAround(null, staff, accidental.X, y + (above * staffSpace), y - (below * staffSpace));
            }

            if (note.Articulation?.HasFlag(ScoreArticulation.Staccato) == true)
            {
                double dotY = GrandStaffLayout.GetStaccatoY(
                    markedChords[note].GetStaccatoHeadY(stemDirection, staffSpace), staff, stemDirection, trebleLift);
                double dotReach = GrandStaffLayout.StaccatoHeightInStaffSpaces * staffSpace / 2;
                AddAround(note, staff, x, dotY + dotReach, dotY - dotReach);
            }

            MarkedChord markedChord = markedChords.GetValueOrDefault(note);
            if (PlaceMarksAbove(note, y, layout, stemEndY, stemDirection, markedChord, trebleLift).TopY is { } marksTopY)
            {
                AddAround(note, staff, x, marksTopY, y);
            }

            if (note.Fermata == ScoreFermata.Inverted)
            {
                AddAround(note, staff, x, y, GrandStaffLayout.GetFermataY(ScoreFermata.Inverted, y, layout, stemEndY, trebleLift) -
                    (GrandStaffLayout.FermataHeightInStaffSpaces * staffSpace / 2));
            }
        }

        foreach (var (placed, group) in graceNotes.Zip(graceGroups))
        {
            for (int index = 0; index < group.Chords.Count; index++)
            {
                var (topY, bottomY) = GrandStaffGraceNoteBuilder.GetInk(
                    group.Chords[index], GrandStaffLayout.GetRenderedStaffSpace(placed.DrawnStaff));
                AddAround(null, placed.DrawnStaff, GrandStaffGraceNoteBuilder.EstimateX(group, index), topY, bottomY);
            }
        }

        double tupletReach = TupletNumeralHalfHeightInStaffSpaces * GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble);
        foreach (GrandStaffGlyph glyph in glyphs.Where(glyph =>
            glyph.Kind is GrandStaffGlyphKind.Rest or GrandStaffGlyphKind.Tuplet))
        {
            double reach = glyph.Height / 2 ?? tupletReach;
            AddAround(null, glyph.Y > betweenStavesY ? Staff.Treble : Staff.Bass, glyph.X, glyph.Y + reach, glyph.Y - reach);
        }

        ink.AddRange(tupletBrackets.Select(bracket => new NotationInk(
            null,
            bracket.Y > betweenStavesY ? Staff.Treble : Staff.Bass,
            bracket.X0,
            bracket.X1,
            bracket.Y + tupletReach,
            bracket.Y - tupletReach)));

        foreach (var (tie, staff, _, _) in ties)
        {
            // Its arc is flat: as high as it gets for most of its length.
            const double endShare = 0.2;
            double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(staff);
            int sign = tie.CurveDirection == StemDirection.Up ? 1 : -1;
            double tipY = tie.Y0 + (sign * tie.TipOffsetInStaffSpaces * staffSpace);
            double outerY = tie.Y0 + (sign * GrandStaffTiePlacement.GetReachInStaffSpaces(tie) * staffSpace);
            ink.Add(new NotationInk(null, staff, tie.X0, tie.X1, tipY, tipY));
            ink.Add(new NotationInk(
                null,
                staff,
                double.Lerp(tie.X0, tie.X1, endShare),
                double.Lerp(tie.X1, tie.X0, endShare),
                Math.Max(tipY, outerY),
                Math.Min(tipY, outerY)));
        }

        return ink;
    }

    // Where the stem that a note is drawn with ends: none for a note whose chord's stem another one has, or when it ends on the
    // other staff, at a beam between the two.
    private static double? GetDrawnStemEndY(
        (ScoreNote Note, ScoreNoteLayout Layout) item,
        IReadOnlyDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides,
        double trebleLift)
    {
        var (note, layout) = item;
        bool isBeamed = beamOverrides.TryGetValue(note, out var beamOverride);
        if (!layout.HasStem || (!isBeamed && chordOverrides.TryGetValue(note, out var chordOverride) && chordOverride.SuppressStem))
        {
            return null;
        }

        double stemEndY = isBeamed
            ? beamOverride.StemEndY
            : GetStemEndY(note, layout, GetDrawnStemDirection(note, layout, beamOverrides, chordOverrides), trebleLift);
        bool endsOnTheOtherStaff = layout.Position.Staff == Staff.Treble
            ? stemEndY <= GrandStaffLayout.SeparateStaffY(GrandStaffLayout.BassLineYs[^1], Staff.Bass)
            : stemEndY >= GrandStaffLayout.SeparateStaffY(GrandStaffLayout.TrebleLineYs[0], Staff.Treble, trebleLift);
        return endsOnTheOtherStaff ? null : stemEndY;
    }

    /// <summary>
    /// The arcs of the slurs that a window shows, between the rendered heads they start and stop on (after any chord
    /// displacement). An end outside the window leaves the arc open at the row's edge, level with its other end, as a tie's is;
    /// a slur that only passes through runs just outside its staff. Each arches over what it covers, and over the shorter slurs
    /// inside it (<see cref="GrandStaffSlurPlacement"/>).
    /// </summary>
    private static List<ScoreSlurArc> BuildScoreSlurs(
        Score score,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        IReadOnlyList<ScoreNoteAddress> visibleNoteAddresses,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides,
        IReadOnlyList<PlacedGraceNotes> graceNotes,
        IReadOnlyList<GrandStaffGraceGroup> graceGroups,
        IReadOnlyList<NotationInk> notationInk,
        bool scoreUsesBothStaves,
        int firstMeasureIndex,
        int lastMeasureIndexExclusive,
        double rowEndX,
        double trebleLift)
    {
        Dictionary<ScoreNoteAddress, int> visibleIndexes = visibleNoteAddresses
            .Select((address, index) => (address, index))
            .ToDictionary(item => item.address, item => item.index);

        IReadOnlyList<IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)>> chords = BuildChordGroups(visibleNotes);

        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)>? GetChord(ScoreNoteAddress address) =>
            visibleIndexes.TryGetValue(address, out int index)
                ? chords.First(chord => chord.Any(item => ReferenceEquals(item.Note, visibleNotes[index].Note)))
                : null;

        // The head of the slurred note's chord that the slur bends around, moved out where the end of its stem, its staccato dot
        // or the marks over it stand outside it. canvas.js puts a slur from the note's own grace notes beside the head.
        (double X, double Y, Staff Staff)? GetHead(
            ScoreNoteAddress address, StemDirection curveDirection, bool isFromItsGraceNotes)
        {
            if (GetChord(address) is not { } chord)
            {
                return null;
            }

            var head = curveDirection == StemDirection.Up
                ? chord.MaxBy(item => item.Layout.Position.Y)
                : chord.MinBy(item => item.Layout.Position.Y);
            Staff staff = head.Layout.Position.Staff;
            double y = GrandStaffLayout.SeparateStaffY(head.Layout.Position.Y, staff, trebleLift);
            if (!isFromItsGraceNotes)
            {
                double offset = GrandStaffLayout.GetRenderedStaffSpace(staff) *
                    (GrandStaffSlurPlacement.TipOffsetInStaffSpaces - SlurTipOffsetFromStemInStaffSpaces);
                IEnumerable<NotationInk> ink = notationInk.Where(ink => chord.Any(item => ReferenceEquals(item.Note, ink.Note)));
                y = curveDirection == StemDirection.Up
                    ? Math.Max(y, ink.Max(ink => ink.TopY) - offset)
                    : Math.Min(y, ink.Min(ink => ink.BottomY) + offset);
            }

            return (GetHeadX(head, chordOverrides), y, staff);
        }

        // Where a slur's end is on a grace note: canvas.js knows its X, and until then it has the X of its main note.
        ((double X, double Y, Staff Staff) Head, GrandStaffGraceSlurEnd End)? GetGraceEnd(
            ScoreNoteAddress address, int? graceNote, StemDirection curveDirection, bool isAtItsMainNote)
        {
            for (int group = 0; group < graceNotes.Count; group++)
            {
                IReadOnlyList<IReadOnlyList<int>> chordIndexes = graceNotes[group].Sequence.Chords;
                int chordIndex = graceNotes[group].MeasureIndex == address.MeasureIndex && graceNote is { } index
                    ? Enumerable.Range(0, chordIndexes.Count).FirstOrDefault(chord => chordIndexes[chord].Contains(index), -1)
                    : -1;
                if (chordIndex >= 0)
                {
                    GrandStaffGraceChord chord = graceGroups[group].Chords[chordIndex];
                    double y = curveDirection == chord.StemDirection ? chord.StemEndY : chord.Heads[0].Y;
                    return ((graceGroups[group].AnchorX, y, graceNotes[group].DrawnStaff),
                        new GrandStaffGraceSlurEnd(group, chordIndex, isAtItsMainNote));
                }
            }

            return null;
        }

        // A slur between grace notes and the note they belong to bends away from their stems, whatever that note's stem does.
        StemDirection? GetGraceCurveDirection(ScoreSlurSpan span)
        {
            if (span.Start.MeasureIndex != span.Stop.MeasureIndex || (span.StartGraceNote ?? span.StopGraceNote) is not { } graceNote)
            {
                return null;
            }

            IReadOnlyList<ScoreNote> notes = score.Measures[span.Start.MeasureIndex].Notes;
            var (group, placed) = graceGroups.Zip(graceNotes).FirstOrDefault(item =>
                item.Second.MeasureIndex == span.Start.MeasureIndex &&
                item.Second.Sequence.Chords.Any(chord => chord.Contains(graceNote)));
            bool isAtItsMainNote = group is not null &&
                notes[span.Start.NoteIndex].BeatOffset == notes[span.Stop.NoteIndex].BeatOffset &&
                (span.StartGraceNote is not null || group.IsBeforeBarline);
            return !isAtItsMainNote ? null
                : group!.Chords[0].StemDirection == StemDirection.Up ? StemDirection.Down
                : StemDirection.Up;
        }

        ScoreSlurSpan[] spans =
        [
            .. ScoreSlurSpan.Find(score).Where(span =>
                span.Start.MeasureIndex < lastMeasureIndexExclusive && span.Stop.MeasureIndex >= firstMeasureIndex),
        ];
        double GetBeat(ScoreNoteAddress address) => score.Measures[address.MeasureIndex].Notes[address.NoteIndex].BeatOffset;

        var stemsByMeasure = new Dictionary<int, (Staff Staff, StemDirection? Stem)[]>();
        var arcs = new ScoreSlurArc[spans.Length];
        var placedArcs = new List<ScoreSlurArc>(spans.Length);
        // A slur that covers another one runs outside it, so the shorter ones have their places first.
        foreach (int spanIndex in Enumerable.Range(0, spans.Length)
            .OrderBy(index => spans[index].Stop.MeasureIndex - spans[index].Start.MeasureIndex)
            .ThenBy(index => GetBeat(spans[index].Stop) - GetBeat(spans[index].Start)))
        {
            ScoreSlurSpan span = spans[spanIndex];
            var (staff, curveDirection) = GetSlurShape(score, span, scoreUsesBothStaves, stemsByMeasure);
            StemDirection? graceCurveDirection = GetGraceCurveDirection(span);
            curveDirection = graceCurveDirection ?? curveDirection;
            var startGrace = GetGraceEnd(span.Start, span.StartGraceNote, curveDirection, graceCurveDirection is not null);
            var stopGrace = GetGraceEnd(span.Stop, span.StopGraceNote, curveDirection, graceCurveDirection is not null);
            var start = startGrace?.Head ?? GetHead(span.Start, curveDirection, graceCurveDirection is not null);
            var stop = stopGrace?.Head ?? GetHead(span.Stop, curveDirection, graceCurveDirection is not null);
            IReadOnlyList<float> staffLines = staff == Staff.Treble ? GrandStaffLayout.TrebleLineYs : GrandStaffLayout.BassLineYs;
            double passingY = GrandStaffLayout.SeparateStaffY(
                curveDirection == StemDirection.Up ? staffLines[^1] : staffLines[0], staff, trebleLift) +
                ((curveDirection == StemDirection.Up ? 1 : -1) * GrandStaffLayout.GetRenderedStaffSpace(staff));
            var slur = new GrandStaffSlur(
                start?.X ?? GrandStaffLayout.ScoreX0,
                start?.Y ?? stop?.Y ?? passingY,
                stop?.X ?? rowEndX,
                stop?.Y ?? start?.Y ?? passingY,
                curveDirection,
                startGrace?.End,
                stopGrace?.End);
            Staff? ownStaff =
                start is { } first && stop is { } last && first.Staff != last.Staff ? null : start?.Staff ?? stop?.Staff ?? staff;
            if (ownStaff is { } slurStaff && graceCurveDirection is null)
            {
                HashSet<ScoreNote> endNotes =
                [
                    .. startGrace is null ? GetChord(span.Start)?.Select(item => item.Note) ?? [] : [],
                    .. stopGrace is null ? GetChord(span.Stop)?.Select(item => item.Note) ?? [] : [],
                ];
                slur = RaiseOffNotation(
                    slur,
                    slurStaff,
                    notationInk.Where(ink => ink.Note is null || !endNotes.Contains(ink.Note)),
                    placedArcs,
                    graceGroups,
                    startIsOpen: start is null,
                    endIsOpen: stop is null);
            }

            arcs[spanIndex] = new ScoreSlurArc(
                slur,
                ownStaff,
                Math.Max(span.Start.MeasureIndex, firstMeasureIndex),
                Math.Min(span.Stop.MeasureIndex, lastMeasureIndexExclusive - 1));
            placedArcs.Add(arcs[spanIndex]);
        }

        return [.. arcs];
    }

    private static GrandStaffSlur RaiseOffNotation(
        GrandStaffSlur slur,
        Staff staff,
        IEnumerable<NotationInk> notationInk,
        IEnumerable<ScoreSlurArc> placedArcs,
        IReadOnlyList<GrandStaffGraceGroup> graceGroups,
        bool startIsOpen,
        bool endIsOpen)
    {
        double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(staff);
        double GetEndX(GrandStaffGraceSlurEnd? graceEnd, double x) =>
            graceEnd is null ? x : GrandStaffGraceNoteBuilder.EstimateX(graceGroups[graceEnd.Group], graceEnd.Chord);

        GrandStaffSlur drawn = slur with { X0 = GetEndX(slur.StartGrace, slur.X0), X1 = GetEndX(slur.StopGrace, slur.X1) };
        IEnumerable<(double X, double Y)> notationEdges = notationInk
            .Where(ink => ink.Staff == staff && ink.X0 <= drawn.X1 && ink.X1 >= drawn.X0)
            .SelectMany(ink =>
            {
                double y = slur.CurveDirection == StemDirection.Up ? ink.TopY : ink.BottomY;
                return new[] { (Math.Max(ink.X0, drawn.X0), y), (Math.Min(ink.X1, drawn.X1), y) };
            });
        IEnumerable<(double X, double Y)> slurEdges = placedArcs
            .Where(arc => arc.Staff == staff &&
                arc.Slur.CurveDirection == slur.CurveDirection &&
                arc.Slur.X0 >= drawn.X0 &&
                arc.Slur.X1 <= drawn.X1 &&
                arc.Slur.X1 - arc.Slur.X0 < drawn.X1 - drawn.X0)
            .SelectMany(arc => GrandStaffSlurPlacement.GetOuterEdge(arc.Slur, staffSpace));
        GrandStaffSlur raised = GrandStaffSlurPlacement.Clear(
            drawn, notationEdges.Concat(slurEdges), staffSpace, startIsOpen, endIsOpen);
        return raised with { X0 = slur.X0, X1 = slur.X1 };
    }

    /// <summary>
    /// The staff a slur starts on and the side it bends to, the same on every page it is on: that of the heads, so below when
    /// every stem it covers there points up and above otherwise. When other voices share the staff with its own, their heads
    /// are on that side, and it takes the side of its stems instead.
    /// </summary>
    private static (Staff Staff, StemDirection CurveDirection) GetSlurShape(
        Score score,
        ScoreSlurSpan span,
        bool scoreUsesBothStaves,
        IDictionary<int, (Staff Staff, StemDirection? Stem)[]> stemsByMeasure)
    {
        var covered = new List<(ScoreNote Note, Staff Staff, StemDirection? Stem)>();
        for (int measureIndex = span.Start.MeasureIndex; measureIndex <= span.Stop.MeasureIndex; measureIndex++)
        {
            ScoreMeasure measure = score.Measures[measureIndex];
            if (!stemsByMeasure.TryGetValue(measureIndex, out var stems))
            {
                stems = GetStems(score, measureIndex, scoreUsesBothStaves);
                stemsByMeasure.Add(measureIndex, stems);
            }

            double firstBeat = measureIndex == span.Start.MeasureIndex ? measure.Notes[span.Start.NoteIndex].BeatOffset : 0;
            double lastBeat = measureIndex == span.Stop.MeasureIndex
                ? measure.Notes[span.Stop.NoteIndex].BeatOffset
                : double.PositiveInfinity;
            covered.AddRange(measure.Notes
                .Zip(stems, (note, stem) => (note, stem.Staff, stem.Stem))
                .Where(item => item.note.BeatOffset >= firstBeat - BeatComparisonTolerance &&
                    item.note.BeatOffset <= lastBeat + BeatComparisonTolerance));
        }

        Staff staff = stemsByMeasure[span.Start.MeasureIndex][span.Start.NoteIndex].Staff;
        covered.RemoveAll(item => item.Staff != staff);
        ScoreNote startNote = score.Measures[span.Start.MeasureIndex].Notes[span.Start.NoteIndex];
        bool IsOfItsVoice(ScoreNote note) => note.Voice == startNote.Voice && note.Staff == startNote.Staff;
        bool sharesItsStaff = covered.Any(item => !IsOfItsVoice(item.Note));
        StemDirection[] stemDirections =
        [
            .. covered.Where(item => IsOfItsVoice(item.Note) && !item.Note.IsChordContinuation)
                .Select(item => item.Stem)
                .OfType<StemDirection>(),
        ];
        int upStemCount = stemDirections.Count(direction => direction == StemDirection.Up);
        if (stemDirections.Length > 0)
        {
            bool bendsUp = sharesItsStaff ? upStemCount * 2 >= stemDirections.Length : upStemCount < stemDirections.Length;
            return (staff, bendsUp ? StemDirection.Up : StemDirection.Down);
        }

        // Whole notes have no stems: the side of those they would have.
        IReadOnlyList<float> staffLines = staff == Staff.Treble ? GrandStaffLayout.TrebleLineYs : GrandStaffLayout.BassLineYs;
        bool stemsWouldPointUp = covered.Average(item =>
            (double)GrandStaffLayout.GetPosition(GrandStaffLayout.GetNotatedPitch(item.Note), staff).Y) < staffLines[2];
        return (staff, stemsWouldPointUp ? StemDirection.Down : StemDirection.Up);
    }

    /// <summary>
    /// The staff each note of a measure is drawn on and the direction of its stem, if it has one. Neither depends on the window
    /// that shows the measure.
    /// </summary>
    private static (Staff Staff, StemDirection? Stem)[] GetStems(Score score, int measureIndex, bool scoreUsesBothStaves)
    {
        ScoreMeasure measure = score.Measures[measureIndex];
        Staff[] staves = GetScoreNotationStaves(score, measure, scoreUsesBothStaves);
        var notes = new List<(ScoreNote Note, ScoreNoteLayout Layout)>(measure.Notes.Count);
        for (int noteIndex = 0; noteIndex < measure.Notes.Count; noteIndex++)
        {
            ScoreNote note = measure.Notes[noteIndex];
            if (GrandStaffLayout.GetScoreNoteLayout(
                note with { Staff = staves[noteIndex] }, score.TimeSignature, measureIndex, visibleMeasureCount: 1) is { } layout)
            {
                notes.Add((note, layout));
            }
        }

        var beamOverrides = new Dictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)>();
        var chordOverrides = new Dictionary<ScoreNote, ChordNoteOverride>();
        BuildBeams(notes, beamOverrides, new Dictionary<ScoreNote, GrandStaffBeam>(), trebleLift: 0);
        ApplyChordLayout(notes, chordOverrides, beamOverrides, trebleLift: 0);
        var stems = new Dictionary<ScoreNote, StemDirection>();
        foreach (var (note, layout) in notes.Where(item => item.Layout.HasStem))
        {
            stems[note] = GetDrawnStemDirection(note, layout, beamOverrides, chordOverrides);
        }

        return
        [
            .. measure.Notes.Select((note, noteIndex) =>
                (staves[noteIndex], stems.TryGetValue(note, out StemDirection stem) ? stem : (StemDirection?)null)),
        ];
    }

    /// <summary>
    /// Matches glissando/slide-start notes to their matching stop by <see cref="ScoreGlissando.Number"/>
    /// (same by-number matching as <see cref="ScoreSlurSpan.Find"/>, not a sequential "next note" scan),
    /// and draws a straight line directly between the two noteheads' final rendered positions.
    /// Glissando and slide render identically in v1 — MusicXML distinguishes them semantically
    /// (a discrete pitch slide vs. a continuous one), but a beginner-learning grand staff doesn't
    /// need visually distinct treatments yet; both use the same <see cref="GrandStaffLineKind.Glissando"/>
    /// line kind. A straight connecting line is a much simpler shape than a slur's arc, so it
    /// reuses the existing <see cref="GrandStaffLine"/>/<c>drawLine</c> machinery directly rather
    /// than a new record/draw-function pair.
    /// </summary>
    private static IReadOnlyList<GrandStaffLine> BuildGlissandoLines(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> notes,
        IReadOnlyList<GrandStaffNote> renderedNotes)
    {
        var lines = new List<GrandStaffLine>();
        for (int startIndex = 0; startIndex < notes.Count; startIndex++)
        {
            if (notes[startIndex].Note.Glissando is not { IsStart: true } start)
            {
                continue;
            }

            Staff staff = notes[startIndex].Layout.Position.Staff;
            for (int stopIndex = startIndex + 1; stopIndex < notes.Count; stopIndex++)
            {
                if (notes[stopIndex].Layout.Position.Staff != staff ||
                    notes[stopIndex].Note.Glissando is not { IsStart: false, Number: var stopNumber } ||
                    stopNumber != start.Number)
                {
                    continue;
                }

                lines.Add(new GrandStaffLine(
                    renderedNotes[startIndex].X,
                    renderedNotes[startIndex].Y,
                    renderedNotes[stopIndex].X,
                    renderedNotes[stopIndex].Y,
                    GrandStaffLineKind.Glissando));
                break;
            }
        }

        return lines;
    }

    private static void AddOctaveShiftMarks(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> notes,
        IReadOnlyList<GrandStaffNote> renderedNotes,
        IReadOnlyList<int> keyFifthsByMeasure,
        double trebleLift,
        ICollection<GrandStaffLine> lines,
        ICollection<GrandStaffGlyph> glyphs,
        ICollection<GrandStaffOctaveShift> octaveShifts)
    {
        foreach (Staff staff in Enum.GetValues<Staff>())
        {
            foreach (int[] run in FindOctaveShiftRuns(staff, notes))
            {
                int shift = notes[run[0]].Note.SoundingOctavesAboveNotated;
                int firstNoteIndex = run[0];
                int lastNoteIndex = run[^1];
                double y = GetOctaveShiftY(
                    staff,
                    shift,
                    run.Select(index => notes[index]),
                    keyFifthsByMeasure,
                    trebleLift);
                double startX = renderedNotes[firstNoteIndex].X;
                double endX = renderedNotes[lastNoteIndex].X;
                double peakX = (startX + endX) / 2d;
                double peakY = y +
                    (Math.Sign(shift) * OctaveShiftPeakRiseInStaffSpaces *
                        GrandStaffLayout.GetRenderedStaffSpace(staff));
                string numeral = Math.Abs(shift) switch
                {
                    1 => "8",
                    2 => "15",
                    3 => "22",
                    _ => throw new InvalidOperationException($"Unsupported octave shift value '{shift}'."),
                };

                lines.Add(new GrandStaffLine(
                    startX,
                    y,
                    peakX,
                    peakY,
                    GrandStaffLineKind.OctaveShift));
                lines.Add(new GrandStaffLine(
                    peakX,
                    peakY,
                    endX,
                    y,
                    GrandStaffLineKind.OctaveShift));
                glyphs.Add(new GrandStaffGlyph(
                    numeral,
                    startX,
                    y,
                    GrandStaffGlyphKind.OctaveShiftNumeral));
                octaveShifts.Add(new GrandStaffOctaveShift(
                    staff,
                    shift,
                    // A score's rendered notes always carry their written beats (BuildStaticScoreParts sets them).
                    renderedNotes[firstNoteIndex].ScoreOnsetBeats ??
                        throw new InvalidOperationException("A rendered score note has no onset beat."),
                    run.Max(index => renderedNotes[index].ScoreEndBeats ??
                        throw new InvalidOperationException("A rendered score note has no end beat."))));
            }
        }
    }

    /// <summary>
    /// The notes of each octave-shift line on a staff, as indexes into <paramref name="notes"/> in the order they are
    /// played: a run of notes with the same shift, which a note without one ends. Start/stop boundary markers are
    /// intentionally not stored on ScoreNote, so immediately adjacent spans with the same shift merge into one run.
    /// </summary>
    private static IEnumerable<int[]> FindOctaveShiftRuns(
        Staff staff,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> notes)
    {
        int[] orderedIndexes = Enumerable.Range(0, notes.Count)
            .Where(index => notes[index].Layout.Position.Staff == staff)
            .OrderBy(index => notes[index].Note.MeasureIndex)
            .ThenBy(index => notes[index].Note.BeatOffset)
            .ThenBy(index => index)
            .ToArray();
        int orderedIndex = 0;
        while (orderedIndex < orderedIndexes.Length)
        {
            int shift = notes[orderedIndexes[orderedIndex]].Note.SoundingOctavesAboveNotated;
            if (shift == 0)
            {
                orderedIndex++;
                continue;
            }

            int runEnd = orderedIndex;
            while (runEnd + 1 < orderedIndexes.Length &&
                notes[orderedIndexes[runEnd + 1]].Note.SoundingOctavesAboveNotated == shift)
            {
                runEnd++;
            }

            yield return orderedIndexes[orderedIndex..(runEnd + 1)];
            orderedIndex = runEnd + 1;
        }
    }

    private static double IncludeDownwardOctaveShiftInNotationBottom(
        Staff staff,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> notes,
        double notationBottomY,
        double trebleLift)
    {
        if (!notes.Any(item =>
                item.Layout.Position.Staff == staff &&
                item.Note.SoundingOctavesAboveNotated < 0))
        {
            return notationBottomY;
        }

        double numeralBottomY = GetOctaveShiftY(staff, shift: -1, trebleLift) -
            (OctaveShiftNumeralHalfHeightInStaffSpaces * GrandStaffLayout.GetRenderedStaffSpace(staff));
        return Math.Min(notationBottomY, numeralBottomY);
    }

    private static double IncludeInkInNotationBottom(
        Staff staff,
        IReadOnlyList<StaffInk> extraInk,
        double notationBottomY) =>
        extraInk.Where(ink => ink.Staff == staff).Select(ink => ink.BottomY).Append(notationBottomY).Min();

    // Only down to a tie's tips: its arc, at most 0.6 staff space more, hangs in the whole staff space kept between the
    // notation and the first note name, and counting it too would push a window's stacked names together for nothing.
    // A slur's arc may hang down as far into that space as a tie's.
    private static double IncludeDownwardTiesAndSlursInNotationBottom(
        Staff staff,
        IReadOnlyList<ScoreTie> ties,
        IReadOnlyList<ScoreSlurArc> slurs,
        double notationBottomY)
    {
        const double roomUnderNotationInStaffSpaces = 0.6;
        double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(staff);
        return ties
            .Where(item => item.Staff == staff && item.Tie.CurveDirection == StemDirection.Down)
            .Select(item => item.Tie.Y0 - (item.Tie.TipOffsetInStaffSpaces * staffSpace))
            .Concat(slurs
                .Where(item => item.Staff == staff && item.Slur.CurveDirection == StemDirection.Down)
                .Select(item => GrandStaffSlurPlacement.GetOuterY(item.Slur, staffSpace) +
                    (roomUnderNotationInStaffSpaces * staffSpace)))
            .Append(notationBottomY)
            .Min();
    }

    /// <summary>
    /// The highest Y a staff's own notation reaches in each measure that has a note on it — the mirror of
    /// <see cref="GrandStaffLayout.GetNotationBottomY"/>, also counting what is drawn only above a note: a printed accidental,
    /// an upright fermata, the stack of articulation, ornament and accidental marks, a beamed tuplet's numeral, the arc of a
    /// slur or tie that curves up, and an upward octave-shift guide with its numeral. A guide, slur or tie that spans measures
    /// raises each of them. The fingering lane of a measure starts above its own top, so one tall note does not lift the lane of the
    /// measures around it.
    /// </summary>
    private static Dictionary<int, double> GetNotationTopYByMeasure(
        Staff staff,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        IReadOnlyDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        IReadOnlyList<int> keyFifthsByMeasure,
        IReadOnlyList<ScoreTie> ties,
        IReadOnlyList<ScoreSlurArc> slurs,
        IReadOnlyList<StaffInk> extraInk,
        double trebleLift,
        bool includeOctaveShiftGuides = true)
    {
        IReadOnlyList<float> staffLines = staff == Staff.Treble ? GrandStaffLayout.TrebleLineYs : GrandStaffLayout.BassLineYs;
        double staffTopY = GrandStaffLayout.SeparateStaffY(staffLines[^1], staff, trebleLift);
        double otherStaffY = GrandStaffLayout.SeparateStaffY(GrandStaffLayout.TrebleLineYs[0], Staff.Treble, trebleLift);
        double renderedStaffSpace = GrandStaffLayout.GetRenderedStaffSpace(staff);
        double strokePadding = renderedStaffSpace * GrandStaffLayout.NotationStrokePaddingInStaffSpaces;
        var topYByMeasure = new Dictionary<int, double>();
        IReadOnlyDictionary<ScoreNote, MarkedChord> markedChords = GetMarkedChords(visibleNotes, keyFifthsByMeasure, trebleLift);

        void Raise(int measureIndex, double y) =>
            topYByMeasure[measureIndex] = Math.Max(topYByMeasure.GetValueOrDefault(measureIndex, staffTopY), y);

        foreach (var (note, layout) in visibleNotes.Where(item => item.Layout.Position.Staff == staff))
        {
            int measureIndex = note.MeasureIndex;
            double noteY = GrandStaffLayout.SeparateStaffY(layout.Position.Y, staff, trebleLift);
            Raise(measureIndex, noteY + (renderedStaffSpace * GetHeadInkReachAbove(note, keyFifthsByMeasure[measureIndex])));
            foreach (float ledgerLineY in layout.Position.LedgerLineYs)
            {
                Raise(measureIndex, GrandStaffLayout.SeparateStaffY(ledgerLineY, staff, trebleLift));
            }

            double? stemEndY = null;
            if (layout.HasStem)
            {
                stemEndY = beamOverrides.TryGetValue(note, out var beamOverride)
                    ? beamOverride.StemEndY
                    : GetStemEndY(note, layout, layout.StemDirection, trebleLift);
                // A cross-staff beam's stem that ends on the other staff is not this staff's notation.
                if (staff == Staff.Treble || stemEndY.Value < otherStaffY)
                {
                    Raise(measureIndex, stemEndY.Value + strokePadding);
                }
            }

            if (beamOverrides.TryGetValue(note, out var tupletBeam) &&
                tupletBeam.Direction == StemDirection.Up &&
                note.NoteValue.TupletActualNotes != note.NoteValue.TupletNormalNotes &&
                !GrandStaffTremoloPlacement.IsOfAPair(note))
            {
                // The numeral of a beamed tuplet sits above its beam (AddTuplets); the note's own stem end stands in
                // for the beam's midpoint, which is never higher.
                Raise(
                    measureIndex,
                    tupletBeam.StemEndY +
                        ((TupletGlyphClearanceInStaffSpaces + TupletNumeralHalfHeightInStaffSpaces) * renderedStaffSpace));
            }

            StemDirection markDirection = beamOverrides.TryGetValue(note, out var staccatoBeam)
                ? staccatoBeam.Direction : layout.StemDirection;
            if (note.Articulation is { } articulation && articulation.HasFlag(ScoreArticulation.Staccato))
            {
                double staccatoY = GrandStaffLayout.GetStaccatoY(
                    markedChords[note].GetStaccatoHeadY(markDirection, renderedStaffSpace), staff, markDirection, trebleLift);
                Raise(measureIndex, staccatoY + (GrandStaffLayout.StaccatoHeightInStaffSpaces * renderedStaffSpace / 2) + strokePadding);
            }

            if (PlaceMarksAbove(
                    note,
                    noteY,
                    layout,
                    stemEndY,
                    markDirection,
                    markedChords.GetValueOrDefault(note),
                    trebleLift).TopY is { } markTopY)
            {
                Raise(measureIndex, markTopY + strokePadding);
            }
        }

        foreach (int[] run in FindOctaveShiftRuns(staff, visibleNotes)
            .Where(run => includeOctaveShiftGuides && visibleNotes[run[0]].Note.SoundingOctavesAboveNotated > 0))
        {
            double guideTopY = GetUpwardOctaveShiftTopY(
                staff,
                visibleNotes[run[0]].Note.SoundingOctavesAboveNotated,
                run.Select(index => visibleNotes[index]),
                keyFifthsByMeasure,
                trebleLift);
            for (int measureIndex = visibleNotes[run[0]].Note.MeasureIndex;
                measureIndex <= visibleNotes[run[^1]].Note.MeasureIndex;
                measureIndex++)
            {
                Raise(measureIndex, guideTopY);
            }
        }

        foreach (StaffInk ink in extraInk.Where(ink => ink.Staff == staff))
        {
            Raise(ink.MeasureIndex, ink.TopY);
        }

        foreach (ScoreSlurArc item in slurs.Where(item => item.Staff == staff && item.Slur.CurveDirection == StemDirection.Up))
        {
            double topY = GrandStaffSlurPlacement.GetOuterY(item.Slur, renderedStaffSpace);
            for (int measureIndex = item.FirstMeasure; measureIndex <= item.LastMeasure; measureIndex++)
            {
                Raise(measureIndex, topY);
            }
        }

        foreach (ScoreTie item in ties.Where(item => item.Staff == staff && item.Tie.CurveDirection == StemDirection.Up))
        {
            for (int measureIndex = item.FirstMeasure; measureIndex <= item.LastMeasure; measureIndex++)
            {
                Raise(
                    measureIndex,
                    item.Tie.Y0 + (GrandStaffTiePlacement.GetReachInStaffSpaces(item.Tie) * renderedStaffSpace));
            }
        }

        return topYByMeasure;
    }

    /// <summary>
    /// The parts of the endings' brackets that a window shows. A part has the hook and label of an end that is in the
    /// window; one that comes from the row before starts at the opening barline without them. Its line is at the engraved
    /// height, or just high enough for its hooks and label to clear the notation and the fingering of the measures under it
    /// and a neighbour's fingering that reaches under it, and parts that meet are equally high.
    /// </summary>
    private static List<GrandStaffEndingBracket> BuildEndingBrackets(
        IReadOnlyList<ScoreEndingBracket> brackets,
        int firstMeasureIndex,
        int lastMeasureIndexExclusive,
        IReadOnlyList<float> barlineXs,
        IReadOnlyDictionary<int, double> trebleNotationTopYByMeasure,
        IReadOnlyList<GrandStaffNote> notes,
        double trebleLift)
    {
        double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble);
        double staffTopY = GrandStaffLayout.SeparateStaffY(GrandStaffLayout.TrebleLineYs[^1], Staff.Treble, trebleLift);
        var parts = new List<GrandStaffEndingBracket>(brackets.Count);
        foreach (ScoreEndingBracket bracket in brackets)
        {
            bool startsHere = bracket.FirstMeasure >= firstMeasureIndex;
            bool endsHere = bracket.LastMeasure < lastMeasureIndexExclusive;
            int firstMeasure = Math.Max(bracket.FirstMeasure, firstMeasureIndex);
            int lastMeasure = Math.Min(bracket.LastMeasure, lastMeasureIndexExclusive - 1);
            double x0 = barlineXs[firstMeasure - firstMeasureIndex];
            double x1 = barlineXs[lastMeasure + 1 - firstMeasureIndex];

            IEnumerable<double> notationTops = Enumerable.Range(firstMeasure, lastMeasure - firstMeasure + 1)
                .Select(measureIndex => trebleNotationTopYByMeasure.GetValueOrDefault(measureIndex, staffTopY));
            IEnumerable<double> fingeringTops = notes
                .Where(note => note.FingeringY is not null && ReachesBetween(note, x0, x1))
                .Select(note => note.FingeringY!.Value + (FingeringInkReachInStaffSpaces * staffSpace));
            double highestTop = notationTops.Concat(fingeringTops).Max();
            double y = Math.Max(
                staffTopY + (EndingBracketHeightInStaffSpaces * staffSpace),
                highestTop + ((EndingBracketHookInStaffSpaces + EndingBracketClearanceInStaffSpaces) * staffSpace));
            parts.Add(new GrandStaffEndingBracket(
                x0,
                x1,
                y,
                startsHere ? bracket.Label : string.Empty,
                startsHere,
                endsHere && bracket.HasRightHook));
        }

        void RaiseToMeetingPart(int index, int other)
        {
            if (brackets[Math.Min(index, other)].LastMeasure + 1 == brackets[Math.Max(index, other)].FirstMeasure)
            {
                parts[index] = parts[index] with { Y = Math.Max(parts[index].Y, parts[other].Y) };
            }
        }

        for (int index = 1; index < parts.Count; index++)
        {
            RaiseToMeetingPart(index, index - 1);
        }

        for (int index = parts.Count - 2; index >= 0; index--)
        {
            RaiseToMeetingPart(index, index + 1);
        }

        return parts;
    }

    private static bool ReachesBetween(GrandStaffNote note, double x0, double x1)
    {
        double halfWidth = note.Fingering!.Length * FingeringCharacterHalfWidth;
        return note.X + halfWidth > x0 && note.X - halfWidth < x1;
    }

    /// <summary>
    /// Where an octave-shift line over the given notes runs: <see cref="GetOctaveShiftY(Staff, int, double)"/>, or for a
    /// line above the staff higher still, half a staff space clear of the highest head or printed accidental under it, so a
    /// note written over the staff (E4 two ledger lines over the bass staff) does not have the line run through it. No more
    /// than that: over the bass staff, all of it widens the gap between the staves (<see cref="GetTrebleLift"/>). A stem
    /// that goes up belongs to a note below the middle line and ends at most a staff space over the staff, under the usual
    /// height.
    /// </summary>
    private static double GetOctaveShiftY(
        Staff staff,
        int shift,
        IEnumerable<(ScoreNote Note, ScoreNoteLayout Layout)> runNotes,
        IReadOnlyList<int> keyFifthsByMeasure,
        double trebleLift)
    {
        double y = GetOctaveShiftY(staff, shift, trebleLift);
        if (shift < 0)
        {
            return y;
        }

        double highestInkY = GetHighestHeadInkY(staff, runNotes, keyFifthsByMeasure, trebleLift);
        return Math.Max(
            y,
            highestInkY + (OctaveShiftNoteClearanceInStaffSpaces * GrandStaffLayout.GetRenderedStaffSpace(staff)));
    }

    /// <summary>
    /// The top of an upward octave-shift line over the given notes: its peak or its numeral, whichever is higher.
    /// </summary>
    private static double GetUpwardOctaveShiftTopY(
        Staff staff,
        int shift,
        IEnumerable<(ScoreNote Note, ScoreNoteLayout Layout)> runNotes,
        IReadOnlyList<int> keyFifthsByMeasure,
        double trebleLift) =>
        GetOctaveShiftY(staff, shift, runNotes, keyFifthsByMeasure, trebleLift) +
        (Math.Max(OctaveShiftPeakRiseInStaffSpaces, OctaveShiftNumeralHalfHeightInStaffSpaces) *
            GrandStaffLayout.GetRenderedStaffSpace(staff));

    /// <summary>The top of the highest notehead, or of the printed accidental before it, among the given notes.</summary>
    private static double GetHighestHeadInkY(
        Staff staff,
        IEnumerable<(ScoreNote Note, ScoreNoteLayout Layout)> notes,
        IReadOnlyList<int> keyFifthsByMeasure,
        double trebleLift)
    {
        double renderedStaffSpace = GrandStaffLayout.GetRenderedStaffSpace(staff);
        return notes.Max(item =>
            GrandStaffLayout.SeparateStaffY(item.Layout.Position.Y, staff, trebleLift) +
            (renderedStaffSpace * GetHeadInkReachAbove(item.Note, keyFifthsByMeasure[item.Note.MeasureIndex])));
    }

    /// <summary>How far a head, or the printed accidental before it, reaches above its line or space, in staff spaces.</summary>
    private static double GetHeadInkReachAbove(ScoreNote note, int keyFifths) =>
        Math.Max(
            GrandStaffLayout.NoteHeadHalfHeightInStaffSpaces,
            GetNoteAccidentalGlyph(note, keyFifths) is { } accidental ? GetAccidentalInk(accidental).Above : 0);

    /// <summary>
    /// How far a score window raises its treble staff over its usual place, to widen the gap between the staves: as far
    /// as an 8va line over the bass staff reaches over the highest head or printed accidental of a measure it spans, in
    /// the measure where it reaches furthest. The bass fingering lane of such a measure goes over the line, under the
    /// treble staff's note names; with the treble staff raised, the names over every measure stand at least as far over
    /// its fingering as over the same notes written without the line, and canvas.js has no name to shrink that it would
    /// not shrink there. Nothing on the bass staff depends on where the treble staff is, so its notes measure the lift as
    /// they are usually placed.
    /// </summary>
    private static double GetTrebleLift(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        IReadOnlyList<int> keyFifthsByMeasure)
    {
        ILookup<int, (ScoreNote Note, ScoreNoteLayout Layout)> bassNotesByMeasure = visibleNotes
            .Where(item => item.Layout.Position.Staff == Staff.Bass)
            .ToLookup(item => item.Note.MeasureIndex);
        return FindOctaveShiftRuns(Staff.Bass, visibleNotes)
            .Select(run => run.Select(index => visibleNotes[index]).ToArray())
            .Where(runNotes => runNotes[0].Note.SoundingOctavesAboveNotated > 0)
            .SelectMany(runNotes =>
            {
                double guideTopY = GetUpwardOctaveShiftTopY(
                    Staff.Bass,
                    runNotes[0].Note.SoundingOctavesAboveNotated,
                    runNotes,
                    keyFifthsByMeasure,
                    trebleLift: 0);
                int firstMeasure = runNotes[0].Note.MeasureIndex;
                // A measure of rests the line runs over has no fingering to raise.
                return Enumerable.Range(firstMeasure, runNotes[^1].Note.MeasureIndex - firstMeasure + 1)
                    .Where(bassNotesByMeasure.Contains)
                    .Select(measureIndex =>
                        guideTopY -
                        GetHighestHeadInkY(
                            Staff.Bass,
                            bassNotesByMeasure[measureIndex],
                            keyFifthsByMeasure,
                            trebleLift: 0));
            })
            .Append(0)
            .Max();
    }

    /// <summary>The two reasons to raise the treble staff for its note names, measured in a first layout without them.</summary>
    /// <param name="OffNotation">See <see cref="GetNameRowLift"/>.</param>
    /// <param name="ForStack">See <see cref="GetNameStackLift"/>.</param>
    private readonly record struct NameRowLift(double OffNotation, double ForStack);

    /// <summary>
    /// How much more room a chord's stacked names need between the first row and the floor over the bass staff, for the rows
    /// to keep the size of text a reader can still make out (<see cref="GrandStaffLayout.MinimumLabelScale"/>).
    /// </summary>
    private static double GetNameStackLift(AnnotationRows rows, int rowCount, double floorY) =>
        rows.LabelY is { } firstRowY && rowCount > 1
            ? Math.Max(
                0,
                ((rowCount - 1) * GrandStaffLayout.MinimumLabelScale * GrandStaffLayout.LabelRowSeparation) - (firstRowY - floorY))
            : 0;

    /// <summary>
    /// How much further than <see cref="GetTrebleLift"/> a score window raises its treble staff so that, in every measure
    /// where the treble staff has note names, the bass staff's notation and fingering stay out of the room
    /// the first row of names takes (one <see cref="GrandStaffLayout.LabelRowSeparation"/> under it, the band a row
    /// hangs into): it keeps the air one row of names keeps from the next. A left hand up at E4 or F4 lifts its lane
    /// over the ledger lines, up under the names, which would leave the two rows of text 2 px apart on the smallest canvas,
    /// and its stems run through the names. Notation is worth at most <see cref="MaximumNotationLiftInStaffSpaces"/>, since
    /// a canvas without room left shrinks the whole system.
    /// Canvas text does not shrink with the scene, so the ink is measured at that canvas, where a scene unit is fewest
    /// pixels; a taller canvas only gets more air. The notation keeps clear of every row of a chord's names; over a
    /// fingering the lower ones are left to canvas.js, which closes a stack up above it.
    /// </summary>
    /// <param name="nameRowY">The treble staff's first row of note names, with no lift.</param>
    /// <param name="rowSeparation">How far apart the rows of a chord's names stand.</param>
    /// <param name="rowCountByMeasure">
    /// How many rows of names each measure has that has any, or something in the lane of dynamics over them (1).
    /// </param>
    /// <param name="bassNotationTopYByMeasure">
    /// The top of the bass staff's notation in each measure, as written: without an 8va line, whose own room
    /// <see cref="GetTrebleLift"/> adds on top, so the names stand at least as clear of the fingering as without it.
    /// </param>
    private static double GetNameRowLift(
        double nameRowY,
        double rowSeparation,
        IReadOnlyDictionary<int, int> rowCountByMeasure,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        IReadOnlyList<string?> fingeringLabels,
        IReadOnlyDictionary<int, double> bassNotationTopYByMeasure)
    {
        double fingeringInkReach = FingeringInkReachInStaffSpaces * GrandStaffLayout.GetRenderedStaffSpace(Staff.Bass);
        return Enumerable.Range(0, visibleNotes.Count)
            .Where(index => fingeringLabels[index] is not null && visibleNotes[index].Layout.Position.Staff == Staff.Bass)
            .Select(index => visibleNotes[index].Note.MeasureIndex)
            .Where(rowCountByMeasure.ContainsKey)
            .Select(measureIndex => bassNotationTopYByMeasure[measureIndex] + GrandStaffLayout.FingeringRowClearance)
            // A lane level with the names or over them (a treble chord far under its staff over a bass voice with its stems
            // up) does not hang into their room from below, and raising the treble staff past it would take a whole row.
            .Where(laneY => laneY < nameRowY)
            .Select(laneY => laneY + fingeringInkReach + GrandStaffLayout.LabelRowSeparation - nameRowY)
            .Concat(rowCountByMeasure
                .Where(rows => bassNotationTopYByMeasure.ContainsKey(rows.Key))
                .Select(rows => Math.Min(
                    bassNotationTopYByMeasure[rows.Key] +
                        Math.Max(GrandStaffLayout.LabelRowSeparation, rows.Value * rowSeparation) - nameRowY,
                    MaximumNotationLiftInStaffSpaces * GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble))))
            .Append(0)
            .Max();
    }

    private static double GetOctaveShiftY(Staff staff, int shift, double trebleLift)
    {
        IReadOnlyList<float> staffLineYs = staff == Staff.Treble
            ? GrandStaffLayout.TrebleLineYs
            : GrandStaffLayout.BassLineYs;
        double staffEdgeY = shift > 0 ? staffLineYs[^1] : staffLineYs[0];
        return GrandStaffLayout.SeparateStaffY(staffEdgeY, staff, trebleLift) +
            (Math.Sign(shift) * OctaveShiftClearanceInStaffSpaces *
                GrandStaffLayout.GetRenderedStaffSpace(staff));
    }

    private static IReadOnlyList<GrandStaffBand> BuildAnnotationBands(params AnnotationRows[] rows)
    {
        var bands = new List<GrandStaffBand>(rows.Length);
        foreach (AnnotationRows row in rows)
        {
            if (row.BandY0 is not { } bandY0 || row.BandY1 is not { } bandY1)
            {
                continue;
            }

            bands.Add(new GrandStaffBand(StaffX0, bandY0, StaffX1, bandY1));
        }

        return bands;
    }

    /// <summary>
    /// The fingering text each visible note draws, or <see langword="null"/> for none. Simple fingering preserves
    /// each note's own number, omitting an unchanged repetition within the measure. In the detailed view, notes
    /// sounding together on one staff share a single label, lowest pitch first with the hand letter repeated only when it changes ("R135",
    /// "L531", "L4R3"; a finger number is one digit), carried by the highest of them: the lane above the staff is one row
    /// tall, and stacking a chord's numbers there would grow it up off the canvas or, for the bass staff, down onto the
    /// treble notation. Without separators a triad is about 37 px wide, narrower than the 45 px between the beats of
    /// five measures on the smallest canvas, so a chord on every beat does not run its labels together.
    /// </summary>
    private static string?[] BuildFingeringLabels(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        bool showFingerings,
        bool simpleFingerings,
        TimeSignature timeSignature)
    {
        var labels = new string?[visibleNotes.Count];
        if (!showFingerings)
        {
            return labels;
        }

        if (simpleFingerings)
        {
            var hands = visibleNotes.Select((item, index) => (item.Note, item.Layout, Index: index))
                .GroupBy(item => (item.Note.MeasureIndex, item.Note.Staff));
            foreach (var hand in hands)
            {
                (Pitch Pitch, int? Finger, Staff DrawnStaff, int OctaveShift)[] previous = [];
                double previousEnd = double.NegativeInfinity;
                foreach (var moment in hand.GroupBy(item => item.Note.BeatOffset).OrderBy(group => group.Key))
                {
                    var current = moment.Select(item => (Pitch: item.Note.Pitch, Finger: item.Note.Fingering?.Number,
                            DrawnStaff: item.Layout.Position.Staff, OctaveShift: item.Note.SoundingOctavesAboveNotated))
                        .OrderBy(item => item.Pitch.MidiNumber)
                        .ThenBy(item => item.Pitch.DiatonicIndex)
                        .ThenBy(item => item.Finger)
                        .ThenBy(item => item.DrawnStaff)
                        .ThenBy(item => item.OctaveShift)
                        .ToArray();
                    bool repeats = moment.Key <= previousEnd + BeatComparisonTolerance && current.SequenceEqual(previous);
                    if (!repeats)
                    {
                        foreach (var item in moment)
                        {
                            labels[item.Index] = item.Note.Fingering?.Number.ToString(CultureInfo.InvariantCulture);
                        }
                    }

                    previous = current;
                    previousEnd = moment.Max(item => item.Note.BeatOffset + MusicalTime.GetBeats(item.Note.NoteValue, timeSignature));
                }
            }

            return labels;
        }

        var chords = visibleNotes
            .Select((item, index) => (item.Note, item.Layout, Index: index))
            .Where(item => item.Note.Fingering is not null)
            .GroupBy(item => (item.Note.MeasureIndex, item.Note.BeatOffset, item.Layout.Position.Staff));
        foreach (var chord in chords)
        {
            var ordered = chord
                .OrderBy(item => item.Note.Pitch.MidiNumber)
                .ThenBy(item => item.Index)
                .ToArray();
            var label = new StringBuilder();
            string? previousHandPrefix = null;
            foreach (var item in ordered)
            {
                string handPrefix = item.Note.Staff == Staff.Treble ? RightHandFingeringPrefix : LeftHandFingeringPrefix;
                if (handPrefix != previousHandPrefix)
                {
                    label.Append(handPrefix);
                }

                label.Append(item.Note.Fingering!.Number.ToString(CultureInfo.InvariantCulture));
                previousHandPrefix = handPrefix;
            }

            labels[ordered[^1].Index] = label.ToString();
        }

        return labels;
    }

    /// <summary>
    /// True once <see cref="GrandStaffLayout.GetAnnotationRows"/> has compressed a staff's stacked label rows
    /// (e.g. a chord) below the point where GrandStaffLayout considers each row individually legible at full
    /// size (<see cref="GrandStaffLayout.MinimumLegibleLabelRowSeparationRatio"/>), so the label font shrinks with them.
    /// </summary>
    private static bool IsLabelStackSevere(AnnotationRows annotationRows) =>
        annotationRows.LabelY is not null &&
        annotationRows.EffectiveLabelRowSeparation <
            GrandStaffLayout.LabelRowSeparation * GrandStaffLayout.MinimumLegibleLabelRowSeparationRatio;

    /// <summary>
    /// Appends the playback cursor and held-note indicators onto a previously built
    /// <see cref="GrandStaffStaticScoreParts"/>, without rebuilding the static geometry.
    /// </summary>
    internal static GrandStaffScene ComposeScore(
        GrandStaffStaticScoreParts staticParts,
        Score score,
        int firstVisibleMeasure,
        double? cursorBeats,
        IReadOnlyList<PerformedNote>? performedNotes = null,
        double? performedNoteBeats = null,
        bool showNoteLabels = true,
        int visibleMeasureCount = GrandStaffLayout.DefaultVisibleMeasureCount,
        bool drawTies = false,
        bool simpleNoteLabels = false)
    {
        GrandStaffScoreOverlay overlay = BuildScoreOverlay(
            staticParts,
            score,
            firstVisibleMeasure,
            cursorBeats,
            performedNotes,
            performedNoteBeats,
            showNoteLabels,
            visibleMeasureCount,
            drawTies,
            simpleNoteLabels: simpleNoteLabels);
        return ComposeScore(staticParts, overlay);
    }

    internal static GrandStaffScoreOverlay BuildScoreOverlay(
        GrandStaffStaticScoreParts staticParts,
        Score score,
        int firstVisibleMeasure,
        double? cursorBeats,
        IReadOnlyList<PerformedNote>? performedNotes = null,
        double? performedNoteBeats = null,
        bool showNoteLabels = true,
        int visibleMeasureCount = GrandStaffLayout.DefaultVisibleMeasureCount,
        bool drawTies = false,
        IReadOnlyList<PlayedBarSpan>? playedBarSpans = null,
        IReadOnlyList<NoteReadingPress>? presses = null,
        IReadOnlyList<WrongKeyPress>? wrongKeys = null,
        bool simpleNoteLabels = false)
    {
        int clampedMeasure = ClampFirstVisibleMeasure(score, firstVisibleMeasure);
        double? cursorX = GetVisibleScoreX(staticParts, cursorBeats, clampedMeasure, visibleMeasureCount);
        double? indicatorBeats = performedNoteBeats ?? cursorBeats;
        double? indicatorX = GetVisibleScoreX(
            staticParts, indicatorBeats, clampedMeasure, visibleMeasureCount, useNoteColumn: true);

        PerformedNote[] heldNotes = performedNotes?
            .Where(note => note.ReleaseTime is null)
            .ToArray() ?? [];
        bool canShowHeldNotes = !indicatorBeats.HasValue || indicatorX.HasValue;
        IReadOnlyList<GrandStaffPlayedBar> playedBars = GrandStaffPlayedBars.Build(
            playedBarSpans ?? [], score, staticParts, clampedMeasure, visibleMeasureCount);
        IReadOnlyList<GrandStaffLengthBarFill> lengthBarFills = GrandStaffLengthBarFills.Build(
            presses ?? [], staticParts.LengthBars, score);
        IReadOnlyList<GrandStaffWrongKey> wrongKeyGhosts = GrandStaffPlayedBars.BuildWrongKeys(
            wrongKeys ?? [],
            score,
            staticParts,
            beats => GetVisibleScoreX(staticParts, beats, clampedMeasure, visibleMeasureCount, useNoteColumn: true));
        if (!cursorX.HasValue && (!canShowHeldNotes || heldNotes.Length == 0) &&
            playedBars.Count == 0 && lengthBarFills.Count == 0 && wrongKeyGhosts.Count == 0)
        {
            return GrandStaffScoreOverlay.Empty;
        }

        GrandStaffLine? cursor = null;
        if (cursorX.HasValue)
        {
            var (cursorY0, cursorY1) = GetCursorLineYBounds(staticParts);
            cursor = new GrandStaffLine(cursorX.Value, cursorY0, cursorX.Value, cursorY1, GrandStaffLineKind.Cursor);
        }

        IReadOnlyList<GrandStaffNote> notes = [];
        IReadOnlyList<GrandStaffLine> ledgerLines = [];
        if (canShowHeldNotes && heldNotes.Length > 0)
        {
            double noteX = indicatorX ?? GrandStaffLayout.ScoreX0;
            var overlayNotes = new List<GrandStaffNote>(heldNotes.Length);
            var overlayLedgerLines = new List<GrandStaffLine>();
            foreach (var heldNote in heldNotes)
            {
                var position = GetHeldKeyPosition(score, staticParts.Timing, heldNote.Pitch, indicatorBeats ?? 0);
                double indicatorY = staticParts.VerticalFit.Map(
                    GrandStaffLayout.SeparateStaffY(position.Y, position.Staff, staticParts.TrebleLift));
                double? labelY = position.Staff == Staff.Treble
                    ? staticParts.TrebleAnnotationLabelY
                    : staticParts.BassAnnotationLabelY;
                bool isNamedAlready = simpleNoteLabels && indicatorBeats is { } keyBeats &&
                    IsNamedEarlierInMeasure(score, staticParts, heldNote.Pitch, position.Staff, keyBeats);
                overlayNotes.Add(new GrandStaffNote(
                    GetNoteLabel(heldNote.Pitch, simpleNoteLabels),
                    noteX,
                    indicatorY,
                    DurationSeconds: 0,
                    IsActive: true,
                    IsFilled: false,
                    LabelY: showNoteLabels && !isNamedAlready
                        ? labelY ?? staticParts.VerticalFit.Map(
                            GrandStaffLayout.GetStaffLabelY(position.Staff, staticParts.TrebleLift))
                        : null));
                overlayLedgerLines.AddRange(position.LedgerLineYs.Select(y =>
                {
                    double ledgerY = staticParts.VerticalFit.Map(
                        GrandStaffLayout.SeparateStaffY(y, position.Staff, staticParts.TrebleLift));
                    return new GrandStaffLine(
                        noteX - LedgerLineHalfWidth,
                        ledgerY,
                        noteX + LedgerLineHalfWidth,
                        ledgerY,
                        GrandStaffLineKind.Ledger);
                }));
            }

            notes = overlayNotes;
            ledgerLines = overlayLedgerLines;
        }

        return new GrandStaffScoreOverlay(cursor, notes, ledgerLines)
        {
            PlayedBars = playedBars,
            LengthBarFills = lengthBarFills,
            WrongKeys = wrongKeyGhosts,
        };
    }

    private static string GetNoteLabel(Pitch pitch, bool simpleNoteLabels) =>
        simpleNoteLabels ? pitch.GetNameWithoutOctave() : pitch.ToString();

    // With simple names a key is a repeat too when its measure has written it before, on the same staff.
    private static bool IsNamedEarlierInMeasure(
        Score score,
        GrandStaffStaticScoreParts staticParts,
        Pitch key,
        Staff staff,
        double beats)
    {
        int measureIndex = staticParts.Timing.FindMeasureIndex(beats);
        double measureStartBeats = staticParts.Timing.GetMeasureStartBeats(measureIndex);
        ScoreMeasure measure = score.Measures[measureIndex];
        Staff[] staves = GetScoreNotationStaves(score, measure, UsesBothStaves(score));
        return measure.Notes.Zip(staves).Any(item =>
            item.Second == staff &&
            item.First.Pitch.MidiNumber == key.MidiNumber &&
            measureStartBeats + item.First.BeatOffset < beats - BeatComparisonTolerance);
    }

    internal static GrandStaffScene ComposeScore(
        GrandStaffStaticScoreParts staticParts,
        GrandStaffScoreOverlay overlay)
    {
        if (ReferenceEquals(overlay, GrandStaffScoreOverlay.Empty))
        {
            return CreateStaticScoreScene(staticParts);
        }

        var lines = new List<GrandStaffLine>(staticParts.Lines.Count + overlay.LedgerLines.Count + 1);
        lines.AddRange(staticParts.Lines);
        if (overlay.Cursor is { } cursor)
        {
            lines.Add(cursor);
        }

        lines.AddRange(overlay.LedgerLines);
        IReadOnlyList<GrandStaffNote> notes = overlay.Notes.Count == 0
            ? staticParts.Notes
            : [.. staticParts.Notes, .. overlay.Notes];
        return new GrandStaffScene(lines, staticParts.Glyphs, notes)
        {
            Beams = staticParts.Beams,
            Bands = staticParts.Bands,
            Slurs = staticParts.Slurs,
            ArpeggioMarks = staticParts.ArpeggioMarks,
            Ties = staticParts.Ties,
            EndingBrackets = staticParts.EndingBrackets,
            TupletBrackets = staticParts.TupletBrackets,
            Directions = staticParts.Directions,
            LengthBars = staticParts.LengthBars,
            HeadShifts = staticParts.HeadShifts,
            GraceGroups = staticParts.GraceGroups,
            VerticalFitScale = staticParts.VerticalFit.Scale,
        };
    }

    internal static GrandStaffScene CreateStaticScoreScene(GrandStaffStaticScoreParts staticParts) =>
        new(staticParts.Lines, staticParts.Glyphs, staticParts.Notes)
        {
            Beams = staticParts.Beams,
            Bands = staticParts.Bands,
            Slurs = staticParts.Slurs,
            ArpeggioMarks = staticParts.ArpeggioMarks,
            Ties = staticParts.Ties,
            EndingBrackets = staticParts.EndingBrackets,
            TupletBrackets = staticParts.TupletBrackets,
            Directions = staticParts.Directions,
            LengthBars = staticParts.LengthBars,
            HeadShifts = staticParts.HeadShifts,
            GraceGroups = staticParts.GraceGroups,
            VerticalFitScale = staticParts.VerticalFit.Scale,
        };

    /// <summary>
    /// Exports the measure time axes for the browser's audio-clock cursor.
    /// </summary>
    internal static IReadOnlyList<ScoreCursorMeasureLayout> CreateScoreCursorMeasureLayouts(
        GrandStaffStaticScoreParts staticParts,
        int firstVisibleMeasure,
        int visibleMeasureCount)
    {
        int firstMeasure = Math.Clamp(
            firstVisibleMeasure,
            0,
            Math.Max(0, staticParts.Timing.KeyFifthsByMeasure.Count - 1));
        int lastMeasure = Math.Min(
            staticParts.Timing.KeyFifthsByMeasure.Count,
            firstMeasure + visibleMeasureCount);
        var cursorLayouts = new List<ScoreCursorMeasureLayout>(lastMeasure - firstMeasure);
        for (int measureIndex = firstMeasure; measureIndex < lastMeasure; measureIndex++)
        {
            if (!staticParts.NotationMeasureLayouts.TryGetValue(measureIndex, out var layout))
            {
                continue;
            }

            cursorLayouts.Add(new ScoreCursorMeasureLayout(
                measureIndex,
                staticParts.Timing.GetMeasureStartBeats(measureIndex),
                staticParts.Timing.GetMeasureStartBeats(measureIndex + 1),
                layout.StartX,
                layout.EndX,
                [0, layout.LengthInBeats],
                [0, 1]));
        }

        return cursorLayouts;
    }

    private static double? GetVisibleScoreX(
        GrandStaffStaticScoreParts staticParts,
        double? beats,
        int firstVisibleMeasure,
        int visibleMeasureCount,
        bool useNoteColumn = false)
    {
        if (!beats.HasValue)
        {
            return null;
        }

        ScoreTimingIndex timing = staticParts.Timing;
        double windowStartBeat = timing.GetMeasureStartBeats(firstVisibleMeasure);
        int windowEndMeasure = Math.Min(timing.KeyFifthsByMeasure.Count, firstVisibleMeasure + visibleMeasureCount);
        double windowEndBeat = timing.GetMeasureStartBeats(windowEndMeasure);
        if (beats.Value < windowStartBeat || beats.Value >= windowEndBeat)
        {
            return null;
        }

        int measureIndex = timing.FindMeasureIndex(beats.Value);
        double beatOffset = beats.Value - timing.GetMeasureStartBeats(measureIndex);
        if (!staticParts.NotationMeasureLayouts.TryGetValue(measureIndex, out var layout))
        {
            return null;
        }

        return useNoteColumn && layout.Heads.Count > 0 ? layout.GetHeadX(beatOffset) : layout.GetTimeX(beatOffset);
    }

    /// <summary>
    /// Precomputes the notation X geometry for a measure: its time axis, between its barlines or what stands at them, and the
    /// column of each onset's heads. Everything in the measure shares it, so its spacing is worked out once per window.
    /// </summary>
    private static ScoreNotationMeasureLayout CreateNotationMeasureLayout(
        Score score,
        int measureIndex,
        int keyFifths,
        double signatureChangeWidth,
        int firstVisibleMeasure,
        bool startsWithAnArrivingTie,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> measureNotes,
        IReadOnlyList<PlacedGraceNotes> graceNotes,
        bool drawRests,
        int visibleMeasureCount)
    {
        ScoreMeasure measure = score.Measures[measureIndex];
        int lastVisibleMeasureExclusive = Math.Min(score.Measures.Count, firstVisibleMeasure + visibleMeasureCount);
        double barlineX = GrandStaffLayout.MapScoreOnsetToX(
            score, measureIndex, beatOffset: 0, firstVisibleMeasure, visibleMeasureCount);
        double nextBarlineX = GrandStaffLayout.MapScoreOnsetToX(
            score, measureIndex + 1, beatOffset: 0, firstVisibleMeasure, visibleMeasureCount);
        double availableWidth = nextBarlineX - barlineX - signatureChangeWidth;
        GrandStaffLineKind? signBefore = GrandStaffBarlineSigns.GetRepeatSign(
            score, measureIndex, firstVisibleMeasure, lastVisibleMeasureExclusive);
        GrandStaffLineKind? signAfter = GrandStaffBarlineSigns.GetRepeatSign(
            score, measureIndex + 1, firstVisibleMeasure, lastVisibleMeasureExclusive);
        double startSignWidth = signBefore is null
            ? 0
            : Math.Min(
                GrandStaffBarlineSigns.GetReachAfter(signBefore.Value, opensWindow: measureIndex == firstVisibleMeasure),
                availableWidth * RepeatSignMaxStartFraction);
        double endSignWidth = signAfter is null
            ? 0
            : Math.Min(
                GrandStaffBarlineSigns.GetReachBefore(signAfter.Value, nextBarlineX, StaffX1),
                (availableWidth - startSignWidth) * RepeatSignMaxEndFraction);
        double signatureStartX = barlineX + startSignWidth;
        double startX = signatureStartX + signatureChangeWidth;
        double endX = nextBarlineX - endSignWidth;
        double lengthInBeats = measure.LengthInBeats ?? score.TimeSignature.Numerator;

        // Spacing reads only which way the stems go, which does not depend on where the treble staff stands.
        var beamOverrides = new Dictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)>();
        BuildBeams(measureNotes, beamOverrides, new Dictionary<ScoreNote, GrandStaffBeam>(), trebleLift: 0);
        var chordOverrides = new Dictionary<ScoreNote, ChordNoteOverride>();
        ApplyChordLayout(measureNotes, chordOverrides, beamOverrides, trebleLift: 0);
        ScoreRest[] rests = drawRests ? [.. measure.Rests.Where(rest => !rest.IsMeasureRest)] : [];
        double lastBeat = measureNotes.Select(item => item.Note.BeatOffset)
            .Concat(rests.Select(rest => rest.BeatOffset))
            .DefaultIfEmpty(0)
            .Max();
        double GetGraceRoom(Staff staff, double beat) => graceNotes
            .Where(item => item.DrawnStaff == staff && item.Sequence.BeatOffset == beat)
            .Select(item => GrandStaffGraceNoteBuilder.GetRoom(measure, item.Sequence, keyFifths))
            .Append(0)
            .Max();
        double startRoom = GetStartRoom(measureNotes, keyFifths, startsWithAnArrivingTie, chordOverrides, GetGraceRoom);
        double endRoom = GetEndRoom(
            [.. measureNotes.Where(item => item.Note.BeatOffset == lastBeat)],
            beamOverrides,
            chordOverrides) + signatureStaves.Max(staff => GetGraceRoom(staff, lengthInBeats));
        var (headAreaStartX, headAreaEndX) = ScoreHeadPlacement.GetLimits(startX, endX, startRoom, endRoom);
        double widthPerBeat = (endX - startX) / lengthInBeats;
        return new ScoreNotationMeasureLayout(
            signatureStartX,
            startX,
            endX,
            lengthInBeats,
            headAreaStartX,
            headAreaEndX,
            ScoreHeadPlacement.Place(
                startX,
                endX,
                lengthInBeats,
                headAreaStartX,
                headAreaEndX,
                [
                    .. signatureStaves.Select(staff => GetHeadOnsets(
                        staff, measureNotes, rests, keyFifths, chordOverrides, beat => GetGraceRoom(staff, beat), widthPerBeat)),
                ]));
    }

    /// <summary>
    /// How much further right than any first head a measure's first one has to stand: for an accidental, grace notes, an
    /// arriving tie and a head left of its stem (that head then stands where a first head always stands, clear of the
    /// barline). A flag needs no room here: it is drawn right of its stem, and a down stem's flag stays over its own head.
    /// </summary>
    private static double GetStartRoom(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> measureNotes,
        int keyFifths,
        bool startsWithAnArrivingTie,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides,
        Func<Staff, double, double> getGraceRoom)
    {
        var firstNotes = measureNotes.Where(item => item.Note.BeatOffset == 0).ToArray();
        double room = signatureStaves.Max(staff => GetAccidentalRoom(
                firstNotes.Where(item => item.Layout.Position.Staff == staff), keyFifths, LeadingAccidentalClearance) +
                getGraceRoom(staff, 0)) +
            (startsWithAnArrivingTie ? ArrivingTieClearance : 0) +
            GetRoomLeftOfStem(firstNotes, chordOverrides);
        return room > 0 ? room + MeasureEdgeNoteClearance - ScoreHeadPlacement.Inset : 0;
    }

    /// <summary>How far left of its moment's column a head stands that is on the left of its stem (0 without one).</summary>
    private static double GetRoomLeftOfStem(
        IEnumerable<(ScoreNote Note, ScoreNoteLayout Layout)> notes,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides) =>
        notes
            .Where(item => chordOverrides.TryGetValue(item.Note, out var chordOverride) && chordOverride.XOffset < 0)
            .Select(item => GetSecondDisplacement([item]).X)
            .Append(0)
            .Max();

    /// <summary>How far right of one head a measure's last onset draws: a displaced head, and its dot or flag.</summary>
    private static double GetEndRoom(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> lastNotes,
        IReadOnlyDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides)
    {
        double displacement = lastNotes
            .Select(item => chordOverrides.TryGetValue(item.Note, out var chordOverride) ? chordOverride.XOffset : 0)
            .Append(0)
            .Max();
        return lastNotes.Any(item => item.Layout.HasDot)
            ? displacement + DotReachPastNotehead
            : lastNotes.Any(item =>
                GetDrawnFlagCount(item.Note, item.Layout, beamOverrides, chordOverrides) > 0 &&
                GetDrawnStemDirection(item.Note, item.Layout, beamOverrides, chordOverrides) == StemDirection.Up)
                ? displacement + FlagReachPastNotehead
                : displacement;
    }

    /// <summary>
    /// The moments of one staff of a measure, with the room that each keeps from its neighbours: before an accidental, on
    /// both sides of a 2nd (a real chord's or two voices') and of a drawn rest, and after a dotted note when its dot could
    /// run into the next head. A dot gets no more than the dotted note's own share of the measure, which the other notes
    /// cannot spare.
    /// </summary>
    private static ScoreHeadOnset[] GetHeadOnsets(
        Staff staff,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> measureNotes,
        IReadOnlyList<ScoreRest> rests,
        int keyFifths,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides,
        Func<double, double> getGraceRoom,
        double widthPerBeat)
    {
        // A dot is at most one step from its note, and a head one step from the dot still touches its height.
        const int dotReachInSteps = 2;
        var notes = measureNotes
            .Where(item => item.Layout.Position.Staff == staff)
            .ToLookup(item => item.Note.BeatOffset);
        HashSet<double> restBeats = [.. rests.Where(rest => rest.Staff == staff).Select(rest => rest.BeatOffset)];
        double[] beats = [.. notes.Select(onset => onset.Key).Union(restBeats).Order()];
        return
        [
            .. beats.Select((beat, index) =>
            {
                int[] steps = [.. notes[beat].Select(item => item.Layout.Position.DiatonicPosition.DiatonicOffset)];
                double room = steps.Any(step => steps.Contains(step + 1)) ? MinimumGapBesideSecond
                    : restBeats.Contains(beat) ? MinimumGapBesideRest
                    : 0;
                double? nextBeat = index + 1 < beats.Length ? beats[index + 1] : null;
                bool dotCouldMeetTheNextHead = nextBeat is not null && notes[beat].Any(item =>
                    item.Layout.HasDot &&
                    notes[nextBeat.Value].Any(next => Math.Abs(
                        next.Layout.Position.DiatonicPosition.DiatonicOffset -
                        item.Layout.Position.DiatonicPosition.DiatonicOffset) <= dotReachInSteps));
                double dotRoom = dotCouldMeetTheNextHead
                    ? Math.Min(MinimumGapAfterDottedNote, (nextBeat!.Value - beat) * widthPerBeat)
                    : 0;
                double accidentalRoom = GetAccidentalRoom(notes[beat], keyFifths, MinimumGapBeforeAccidentalNote);
                double graceRoom = getGraceRoom(beat);
                if (graceRoom > 0)
                {
                    accidentalRoom = Math.Max(accidentalRoom, 2 * NoteheadHalfWidth) + graceRoom;
                }

                return new ScoreHeadOnset(
                    beat,
                    RoomBefore: accidentalRoom > 0
                        ? Math.Max(room, accidentalRoom + GetRoomLeftOfStem(notes[beat], chordOverrides))
                        : room,
                    RoomAfter: Math.Max(room, dotRoom));
            }),
        ];
    }

    /// <summary>
    /// Whether the first visible measure begins with a note that finishes a tie from the previous measure, so the row opens
    /// with a half tie arriving from the barline (see <see cref="ArrivingTieClearance"/>).
    /// </summary>
    private static bool HasArrivingTie(Score score, int firstVisibleMeasure) =>
        firstVisibleMeasure > 0 &&
        firstVisibleMeasure < score.Measures.Count &&
        score.Measures[firstVisibleMeasure - 1].Notes.Any(origin =>
            origin.TiesToNext &&
            ScoreDerivation.FindTieContinuation(score, origin) is { MeasureIndex: var measureIndex, BeatOffset: 0 } &&
            measureIndex == firstVisibleMeasure);

    /// <summary>
    /// The accidentals that notes are drawn with: those the score states, and those the renderer derives because a pitch's
    /// alteration differs from the key signature. Spacing reserves room for exactly the glyphs that are drawn.
    /// </summary>
    private static IEnumerable<GrandStaffAccidentalPlacement.Sign> GetAccidentals(
        IEnumerable<(ScoreNote Note, ScoreNoteLayout Layout)> notes,
        int keyFifths) =>
        from item in notes
        let accidental = GetNoteAccidentalGlyph(item.Note, keyFifths)
        where accidental is not null
        select new GrandStaffAccidentalPlacement.Sign(item.Layout.Position.DiatonicPosition.DiatonicOffset, accidental);

    /// <summary>
    /// The room that the accidentals of one moment take on one staff: none without any, <paramref name="sharpRoom"/> for one
    /// sharp or a narrower sign, and as much more as a wider one or another column takes.
    /// </summary>
    private static double GetAccidentalRoom(
        IEnumerable<(ScoreNote Note, ScoreNoteLayout Layout)> notes,
        int keyFifths,
        double sharpRoom)
    {
        GrandStaffAccidentalPlacement.Sign[] accidentals = [.. GetAccidentals(notes, keyFifths)];
        return accidentals.Length == 0 ? 0 : sharpRoom + GrandStaffAccidentalPlacement.GetRoomPastOneSharp(accidentals);
    }

    /// <summary>Where an accidental stands, and the leftmost head of its moment, which it is placed from.</summary>
    private readonly record struct AccidentalPlace(double X, double AnchorX);

    /// <summary>The accidentals of a window by their notes: those of one moment on a staff stand in columns left of its heads.</summary>
    private static Dictionary<ScoreNote, AccidentalPlace> PlaceAccidentals(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides,
        IReadOnlyList<int> keyFifthsByMeasure)
    {
        var places = new Dictionary<ScoreNote, AccidentalPlace>();
        foreach (var moment in visibleNotes.GroupBy(item =>
            (item.Note.MeasureIndex, item.Note.BeatOffset, item.Layout.Position.Staff)))
        {
            int keyFifths = keyFifthsByMeasure[moment.Key.MeasureIndex];
            var offsets = GrandStaffAccidentalPlacement.GetOffsets(GetAccidentals(moment, keyFifths));
            double anchorX = moment.Min(item => GetHeadX(item, chordOverrides));
            foreach (var item in moment)
            {
                foreach (GrandStaffAccidentalPlacement.Sign accidental in GetAccidentals([item], keyFifths))
                {
                    places[item.Note] = new AccidentalPlace(anchorX - offsets[accidental], anchorX);
                }
            }
        }

        return places;
    }

    /// <summary>The X of a note's head, beside its column for a 2nd or another voice's note.</summary>
    private static float GetHeadX(
        (ScoreNote Note, ScoreNoteLayout Layout) item,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides) =>
        chordOverrides.TryGetValue(item.Note, out var chordOverride)
            ? item.Layout.X + (float)chordOverride.XOffset
            : item.Layout.X;

    /// <summary>
    /// The Y span (in scene coordinates) that barlines and the playback cursor line run through.
    /// Also used by JS to draw the score-playback cursor on its own, off the C# tick loop.
    /// </summary>
    internal static (double Y0, double Y1) GetCursorLineYBounds(double trebleLift = 0) =>
        (GrandStaffLayout.SeparateStaffY(GrandStaffLayout.BassLineYs[0], Staff.Bass),
            GrandStaffLayout.SeparateStaffY(GrandStaffLayout.TrebleLineYs[^1], Staff.Treble, trebleLift));

    /// <summary>
    /// The same span on a score window's own canvas: <see cref="GetCursorLineYBounds(double)"/> for the window's treble
    /// lift, placed by its fit.
    /// </summary>
    internal static (double Y0, double Y1) GetCursorLineYBounds(GrandStaffStaticScoreParts staticParts)
    {
        var (y0, y1) = GetCursorLineYBounds(staticParts.TrebleLift);
        return (staticParts.VerticalFit.Map(y0), staticParts.VerticalFit.Map(y1));
    }

    internal static GrandStaffScene Build(
        IReadOnlyList<PerformedNote> notes,
        TimeSpan currentTime,
        bool showNoteLabels = true,
        bool simpleNoteLabels = false,
        bool fixedStaffHeight = false) =>
        Build(
            notes,
            currentTime,
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            showNoteLabels,
            simpleNoteLabels,
            fixedStaffHeight);

    internal static GrandStaffScene Build(
        IReadOnlyList<PerformedNote> notes,
        TimeSpan currentTime,
        TimeSignature timeSignature,
        Tempo tempo,
        bool showNoteLabels = true,
        bool simpleNoteLabels = false,
        bool fixedStaffHeight = false) =>
        FitLiveRows([BuildLiveRow(
            notes,
            currentTime,
            timeSignature,
            tempo,
            GrandStaffLayout.GetLiveFirstVisibleMeasure(currentTime, timeSignature, tempo),
            showNoteLabels,
            simpleNoteLabels: simpleNoteLabels)], fixedStaffHeight)[0];

    internal static (GrandStaffScene Upper, GrandStaffScene Lower) BuildLivePair(
        IReadOnlyList<PerformedNote> notes,
        TimeSpan currentTime,
        bool showNoteLabels = true,
        bool fixedStaffHeight = false) =>
        BuildLivePair(
            notes,
            currentTime,
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            showNoteLabels,
            fixedStaffHeight: fixedStaffHeight);

    /// <summary>
    /// Builds the two rows of the live grand staff: the pair of five-measure pages chosen by
    /// <see cref="ScoreGrandStaffWindowPair.FromLivePageIndex"/>, so the cursor crosses the upper row, then the lower
    /// one, then the upper one again. Only the row holding the current beat carries a cursor line. Both rows share one
    /// vertical mapping (<see cref="FitLiveRows"/>), so the staves stay the same size and in step. With
    /// <paramref name="growsActiveNotesInBrowser"/> a held note's tail is left to the browser to grow from the audio
    /// clock (see <see cref="GrandStaffNote.DurationGrowthLimitX"/>), so the scene stays the same for as long as the
    /// clock stays in one measure.
    /// </summary>
    internal static (GrandStaffScene Upper, GrandStaffScene Lower) BuildLivePair(
        IReadOnlyList<PerformedNote> notes,
        TimeSpan currentTime,
        TimeSignature timeSignature,
        Tempo tempo,
        bool showNoteLabels = true,
        bool growsActiveNotesInBrowser = false,
        bool simpleNoteLabels = false,
        LiveGrandStaffMeasureCache? measureCache = null,
        TimeSpan? origin = null,
        bool fixedStaffHeight = false)
    {
        int activePageIndex =
            GrandStaffLayout.GetLiveFirstVisibleMeasure(currentTime, timeSignature, tempo)
            / GrandStaffLayout.DefaultVisibleMeasureCount;
        // Unlike a score's pairing, the live pairing always fills both rows.
        var pair = ScoreGrandStaffWindowPair.FromLivePageIndex(activePageIndex);
        measureCache?.PrepareRows(notes, currentTime, timeSignature, tempo,
            pair.UpperFirstMeasure, pair.LowerFirstMeasure!.Value, origin);
        var upper = BuildLiveRow(
            notes,
            currentTime,
            timeSignature,
            tempo,
            pair.UpperFirstMeasure,
            showNoteLabels,
            growsActiveNotesInBrowser,
            simpleNoteLabels,
            measureCache,
            origin ?? TimeSpan.Zero);
        var lower = BuildLiveRow(
            notes,
            currentTime,
            timeSignature,
            tempo,
            pair.LowerFirstMeasure!.Value,
            showNoteLabels,
            growsActiveNotesInBrowser,
            simpleNoteLabels,
            measureCache,
            origin ?? TimeSpan.Zero);
        GrandStaffScene[] fitted = FitLiveRows([upper, lower], fixedStaffHeight);
        return (fitted[0], fitted[1]);
    }

    private static GrandStaffScene BuildLiveRow(
        IReadOnlyList<PerformedNote> notes,
        TimeSpan currentTime,
        TimeSignature timeSignature,
        Tempo tempo,
        int firstVisibleMeasure,
        bool showNoteLabels,
        bool growsActiveNotesInBrowser = false,
        bool simpleNoteLabels = false,
        LiveGrandStaffMeasureCache? measureCache = null,
        TimeSpan origin = default)
    {
        var lines = CreateStaffLines();
        var glyphs = CreateClefGlyphs();
        AddTimeSignatureGlyphs(glyphs, timeSignature, symbol: null, TimeSignatureX);
        AddLiveMeasureGrid(lines, currentTime, timeSignature, tempo, firstVisibleMeasure);

        if (measureCache is not null && growsActiveNotesInBrowser)
        {
            return measureCache.BuildRow(notes, currentTime, timeSignature, tempo, firstVisibleMeasure,
                showNoteLabels, simpleNoteLabels, new GrandStaffScene(lines, glyphs, [], ShouldClipNotesAtClefs: true), origin);
        }

        LiveGrandStaffMeasure notation = BuildLiveMeasure(notes, currentTime, timeSignature, tempo,
            firstVisibleMeasure, showNoteLabels, growsActiveNotesInBrowser, simpleNoteLabels, origin: origin);
        GrandStaffScene scene = notation.Scene;
        return scene with
        {
            Lines = [.. lines, .. scene.Lines],
            Glyphs = [.. glyphs, .. scene.Glyphs],
            Ties = BuildLiveTies([(notation, notes)], notes),
        };
    }

    internal static LiveGrandStaffMeasure BuildLiveMeasure(
        IReadOnlyList<PerformedNote> notes,
        TimeSpan currentTime,
        TimeSignature timeSignature,
        Tempo tempo,
        int firstVisibleMeasure,
        bool showNoteLabels,
        bool growsActiveNotesInBrowser,
        bool simpleNoteLabels,
        int? onlyMeasure = null,
        TimeSpan origin = default,
        LiveGrandStaffHeadCache? headCache = null,
        int clockPhase = 0)
    {
        // All the finished heads in this row compare against the same durations at this tempo.
        long[]? durationTicks = null;
        var heads = new List<GrandStaffLiveHead>(notes.Count);
        TimeSpan audioTime = origin + currentTime;
        for (int inputIndex = 0; inputIndex < notes.Count; inputIndex++)
        {
            PerformedNote note = notes[inputIndex];
            if (headCache is not null && headCache.TryGetRaw(note, audioTime, clockPhase, inputIndex, out GrandStaffLiveHead? cachedHead))
            {
                if (cachedHead is { } cached)
                {
                    heads.Add(cached);
                }
                continue;
            }
            int firstHead = heads.Count;
            TimeSpan startTime = note.StartTime - origin;
            TimeSpan endTime = note.ReleaseTime is { } release ? release - origin : currentTime;
            var segments = GrandStaffLayout.GetLiveNoteSegmentLayouts(
                note.Pitch,
                startTime,
                endTime,
                firstVisibleMeasure,
                timeSignature,
                tempo);
            // A key can arrive ahead of the audio clock, or be released in the same input tick.
            // Its onset still belongs on the staff even without a duration segment.
            if (segments.Count == 0 && startTime >= TimeSpan.Zero &&
                (note.ReleaseTime is not null || growsActiveNotesInBrowser) &&
                GrandStaffLayout.GetLiveFirstVisibleMeasure(startTime, timeSignature, tempo) == firstVisibleMeasure)
            {
                double beat = MusicalTime.DurationToBeats(startTime, tempo);
                float x = GrandStaffLayout.MapAbsoluteBeatToScoreX(beat, timeSignature, firstVisibleMeasure);
                segments = [new LiveNoteSegmentLayout(x, x, beat, beat, GrandStaffLayout.GetLivePosition(note.Pitch),
                    HasIncomingTie: false, HasOutgoingTie: false)];
            }

            if (segments.Count == 0)
            {
                headCache?.RememberRaw(note, audioTime, clockPhase, null);
                continue;
            }

            var position = segments[0].Position;
            double noteY = GrandStaffLayout.SeparateStaffY(position.Y, position.Staff);
            var stemDirection = GrandStaffLayout.GetStemDirection(position);
            for (int segmentIndex = 0; segmentIndex < segments.Count; segmentIndex++)
            {
                LiveNoteSegmentLayout segment = segments[segmentIndex];
                int measureIndex = (int)Math.Floor(segment.StartBeat / timeSignature.Numerator);
                if (onlyMeasure is { } measure && measureIndex != measure)
                {
                    continue;
                }

                float measureStartX = GrandStaffLayout.MapScoreOnsetToX(
                    measureIndex,
                    beatOffset: 0,
                    timeSignature,
                    firstVisibleMeasure);
                float measureEndX = GrandStaffLayout.MapScoreOnsetToX(
                    measureIndex + 1,
                    beatOffset: 0,
                    timeSignature,
                    firstVisibleMeasure);
                double renderedX = Math.Clamp(
                    segment.X,
                    measureStartX + MeasureEdgeNoteClearance,
                    measureEndX - MeasureEdgeNoteClearance);
                // A held note that runs on into the other row is still sounding there, not in this row's last segment.
                bool isActiveSegment = note.ReleaseTime is null
                    && segmentIndex == segments.Count - 1
                    && !segment.HasOutgoingTie;
                NoteValue? noteValue = null;
                if (!isActiveSegment)
                {
                    durationTicks ??= Array.ConvertAll(supportedLiveNoteValues,
                        value => MusicalTime.ToDuration(value, timeSignature, tempo).Ticks);
                    noteValue = GetNearestLiveNoteValue(
                        MusicalTime.BeatsToDuration(segment.EndBeat - segment.StartBeat, tempo), durationTicks);
                }
                bool hasStem = noteValue is { Denominator: not 1 };
                heads.Add(new GrandStaffLiveHead(
                    note,
                    segment,
                    measureStartX,
                    measureEndX,
                    renderedX,
                    isActiveSegment,
                    noteValue,
                    stemDirection,
                    hasStem ? GrandStaffLayout.GetUsualStemEndY(noteY, position.Staff, stemDirection) : null,
                    FlagCount: noteValue?.Denominator switch
                    {
                        8 => 1,
                        16 => 2,
                        _ => 0,
                    }) { InputIndex = inputIndex });
            }
            headCache?.RememberRaw(note, audioTime, clockPhase, heads.Count > firstHead ? heads[^1] : null);
        }

        var lines = new List<GrandStaffLine>();
        var glyphs = new List<GrandStaffGlyph>();
        GrandStaffLiveHead[] placedHeads = [.. heads];
        GrandStaffHeadShift[] headShifts = GrandStaffLiveChordPlacement.Place(placedHeads, tempo);
        var renderedNotes = new List<GrandStaffNote>(placedHeads.Length);
        var tieNoteheads = new List<GrandStaffTieNotehead>(placedHeads.Length);
        var accidentals = new List<(int GlyphIndex, GrandStaffTieNotehead Head, GrandStaffAccidentalPlacement.Sign Sign)>();
        var tieHeads = new List<LiveGrandStaffTieHead>(placedHeads.Length);
        var staffHasVisibleNotes = new HashSet<Staff>();
        // Simple names leave out a note that the same measure has named before: the heads come in the order they were played.
        var namedInMeasure = new HashSet<(double MeasureStartX, Pitch Pitch)>();
        for (int index = 0; index < placedHeads.Length; index++)
        {
            GrandStaffLiveHead head = placedHeads[index];
            StaffPlacement position = head.Segment.Position;
            staffHasVisibleNotes.Add(position.Staff);
            bool growsInBrowser = growsActiveNotesInBrowser && head.IsActive;
            bool isNamed = showNoteLabels &&
                (!simpleNoteLabels || namedInMeasure.Add((head.MeasureStartX, head.Note.Pitch)));
            LiveGrandStaffEngravedHead engraved;
            if (headCache is not null && headCache.TryGetEngraved(head, isNamed, out LiveGrandStaffEngravedHead? cachedInk))
            {
                engraved = cachedInk!;
            }
            else
            {
                engraved = EngraveLiveHead(head, position, growsInBrowser, isNamed, simpleNoteLabels, tempo);
                headCache?.RememberEngraved(head, isNamed, engraved);
            }
            renderedNotes.Add(engraved.Note);
            lines.AddRange(engraved.LedgerLines);
            GrandStaffTieNotehead notehead = engraved.TieHead;
            if (engraved.Accidental is { } glyph && engraved.Sign is { } sign)
            {
                accidentals.Add((glyphs.Count, notehead, sign));
                glyphs.Add(glyph);
            }

            tieNoteheads.Add(notehead);
            tieHeads.Add(new LiveGrandStaffTieHead(head.InputIndex, notehead,
                head.Segment.HasIncomingTie, head.Segment.HasOutgoingTie));
        }

        PlaceLiveAccidentals(glyphs, accidentals, tieNoteheads, placedHeads, tempo);

        IReadOnlyList<GrandStaffBand> bands = showNoteLabels
            ? signatureStaves
                .Where(staffHasVisibleNotes.Contains)
                .Select(staff => new GrandStaffBand(
                    StaffX0,
                    GrandStaffLayout.GetStaffLabelY(staff) - GrandStaffLayout.AnnotationBandPadding,
                    StaffX1,
                    GrandStaffLayout.GetStaffLabelY(staff) + GrandStaffLayout.AnnotationBandPadding))
                .ToArray()
            : [];
        return new LiveGrandStaffMeasure(new GrandStaffScene(lines, glyphs, renderedNotes, ShouldClipNotesAtClefs: true)
        {
            Bands = bands,
            HeadShifts = headShifts,
        }, tieHeads);
    }


    private static LiveGrandStaffEngravedHead EngraveLiveHead(GrandStaffLiveHead head, StaffPlacement position,
        bool growsInBrowser, bool isNamed, bool simpleNoteLabels, Tempo tempo)
    {
        var renderedNote = new GrandStaffNote(
            GetNoteLabel(head.Note.Pitch, simpleNoteLabels),
            head.X,
            head.Y,
            growsInBrowser ? 0 : MusicalTime.BeatsToDuration(head.Segment.EndBeat - head.Segment.StartBeat, tempo).TotalSeconds,
            IsActive: head.IsActive,
            IsFilled: head.IsFilled,
            HasStem: head.StemEndY is not null,
            StemDirection: head.StemDirection,
            HasDot: head.NoteValue?.Dots > 0,
            FlagCount: head.FlagCount,
            DurationEndX: head.IsActive && !growsInBrowser
                ? Math.Max(head.X, head.Segment.DurationEndX)
                : null,
            StemEndY: head.StemEndY,
            LabelY: isNamed ? GrandStaffLayout.GetStaffLabelY(position.Staff) : null,
            DurationGrowthLimitX: growsInBrowser ? head.MeasureEndX : null,
            DotOffsetInHalfSpaces: head.NoteValue?.Dots > 0 && GrandStaffLayout.IsOnLine(position) ? 1 : 0,
            IsWhole: head.IsWhole);
        GrandStaffLine[] ledgers = position.LedgerLineYs.Select(
            y => new GrandStaffLine(
                head.X - LedgerLineHalfWidth,
                GrandStaffLayout.SeparateStaffY(y, position.Staff),
                head.X + LedgerLineHalfWidth,
                GrandStaffLayout.SeparateStaffY(y, position.Staff),
                GrandStaffLineKind.Ledger,
                IsWholeNoteLedger: head.IsWhole)).ToArray();
        var notehead = new GrandStaffTieNotehead(
            head.X,
            head.Y,
            head.ColumnX,
            position.Staff,
            head.StemDirection,
            head.StemEndY,
            head.IsWhole);
        GrandStaffGlyph? glyph = null;
        GrandStaffAccidentalPlacement.Sign? sign = null;
        if (position.NeedsAccidental && !head.Segment.HasIncomingTie)
        {
            string accidental = GetAccidentalGlyph(head.Note.Pitch.Alter);
            sign = new GrandStaffAccidentalPlacement.Sign(position.DiatonicPosition.DiatonicOffset, accidental);
            glyph = new GrandStaffGlyph(accidental, head.X, head.Y, GrandStaffGlyphKind.Accidental,
                GetAccidentalHeight(accidental, position.Staff), IsActive: head.IsActive, NoteX: head.X);
        }
        return new LiveGrandStaffEngravedHead(renderedNote, ledgers, notehead, glyph, sign);
    }

    internal static GrandStaffTie[] BuildLiveTies(
        IReadOnlyList<(LiveGrandStaffMeasure Measure, IReadOnlyList<PerformedNote> Notes)> measures,
        IReadOnlyList<PerformedNote> notes)
    {
        var tiesByNote = new Dictionary<PerformedNote, List<(LiveGrandStaffTieHead Head, LiveGrandStaffMeasure Measure)>>(ReferenceEqualityComparer.Instance);
        foreach (var (measure, measureNotes) in measures)
        {
            foreach (LiveGrandStaffTieHead head in measure.TiedHeads)
            {
                PerformedNote note = measureNotes[head.InputIndex];
                if (!tiesByNote.TryGetValue(note, out var chain))
                {
                    chain = [];
                    tiesByNote.Add(note, chain);
                }
                chain.Add((head, measure));
            }
        }

        if (tiesByNote.Count == 0)
        {
            return [];
        }

        var ties = new List<GrandStaffTie>();
        foreach (PerformedNote note in notes)
        {
            if (!tiesByNote.TryGetValue(note, out var chain))
            {
                continue;
            }

            GrandStaffTieNotehead? previous = null;
            LiveGrandStaffMeasure? previousMeasure = null;
            foreach (var (head, measure) in chain)
            {
                if (head.HasIncomingTie)
                {
                    GrandStaffTieNotehead[] neighbors = previous is not { } start || previousMeasure is null
                        ? measure.GetNearbyHeads(head.Head)
                        : ReferenceEquals(previousMeasure, measure)
                            ? measure.GetNearbyHeads(start, head.Head)
                            : [.. previousMeasure.GetNearbyHeads(start), .. measure.GetNearbyHeads(head.Head)];
                    ties.Add(GrandStaffTiePlacement.Create(previous, head.Head, GrandStaffLayout.ScoreX0,
                        note.ReleaseTime is null, neighbors));
                }
                previous = head.Head;
                previousMeasure = measure;
            }
            if (chain[^1].Head.HasOutgoingTie && previous is { } last && previousMeasure is not null)
            {
                ties.Add(GrandStaffTiePlacement.Create(previous, null, GrandStaffLayout.ScoreX1,
                    note.ReleaseTime is null, previousMeasure.GetNearbyHeads(last)));
            }
        }
        return [.. ties];
    }

    /// <summary>
    /// Moves accidentals to the leftmost head of their sounding chord. A rapid run cannot extend
    /// the chord indefinitely merely because each onset is close to the preceding one.
    /// </summary>
    private static void PlaceLiveAccidentals(
        List<GrandStaffGlyph> glyphs,
        IReadOnlyList<(int GlyphIndex, GrandStaffTieNotehead Head, GrandStaffAccidentalPlacement.Sign Sign)> accidentals,
        IReadOnlyList<GrandStaffTieNotehead> noteheads,
        IReadOnlyList<GrandStaffLiveHead> placedHeads,
        Tempo tempo)
    {
        if (accidentals.Count == 0)
        {
            return;
        }

        var anchorXs = new Dictionary<(Staff Staff, double OnsetX), double>();
        double spread = GrandStaffLiveChordPlacement.GetLongestSpreadInBeats(tempo);
        foreach (var staff in Enumerable.Range(0, noteheads.Count).GroupBy(index => noteheads[index].Staff))
        {
            var chord = new List<int>();
            foreach (int index in staff.OrderBy(index => noteheads[index].OnsetX))
            {
                GrandStaffTieNotehead head = noteheads[index];
                if (chord.Count > 0 &&
                    (head.OnsetX - noteheads[chord[^1]].OnsetX > GrandStaffTiePlacement.OnsetTolerance ||
                     (head.OnsetX != noteheads[chord[0]].OnsetX &&
                         !GrandStaffLiveChordPlacement.IsPressedWith(placedHeads[chord[0]], placedHeads[index], spread))))
                {
                    AddAnchor(chord);
                    chord.Clear();
                }

                chord.Add(index);
            }

            AddAnchor(chord);
        }

        foreach (var chord in accidentals.GroupBy(item => (item.Head.Staff, AnchorX: anchorXs[(item.Head.Staff, item.Head.OnsetX)])))
        {
            var offsets = GrandStaffAccidentalPlacement.GetOffsets(chord.Select(item => item.Sign));
            foreach (var (glyphIndex, _, sign) in chord)
            {
                glyphs[glyphIndex] = glyphs[glyphIndex] with
                {
                    X = chord.Key.AnchorX - offsets[sign],
                    AnchorX = chord.Key.AnchorX,
                };
            }
        }

        void AddAnchor(List<int> chord)
        {
            double anchorX = chord.Min(index => noteheads[index].X);
            foreach (int index in chord)
            {
                GrandStaffTieNotehead head = noteheads[index];
                anchorXs[(head.Staff, head.OnsetX)] = anchorX;
            }
        }
    }

    // These two templates depend on no per-call inputs at all (no score, no notes, no time) —
    // they are the same on every single call, forever. Computing them once and handing out a
    // shallow List copy (mutated further by callers via AddRange/Add) avoids repeating the same
    // LINQ/allocation work on every 16ms tick of the practice and live-keyboard refresh loops.
    // This is a memoized constant, not caller-visible mutable state: nothing ever assigns into
    // it based on a per-call input, and nothing outside this class can observe or mutate it.
    private static readonly IReadOnlyList<GrandStaffLine> baseStaffLines = BuildStaffLines();
    private static readonly IReadOnlyList<GrandStaffGlyph> baseClefGlyphs = BuildClefGlyphs();

    private static List<GrandStaffLine> CreateStaffLines(double trebleLift = 0) =>
        trebleLift == 0 ? new(baseStaffLines) : BuildStaffLines(trebleLift);

    private static List<GrandStaffGlyph> CreateClefGlyphs(double trebleLift = 0) =>
        trebleLift == 0 ? new(baseClefGlyphs) : BuildClefGlyphs(trebleLift);

    private static List<GrandStaffLine> BuildStaffLines(double trebleLift = 0)
    {
        var lines = GrandStaffLayout.TrebleLineYs
            .Select(y => GrandStaffLayout.SeparateStaffY(y, Staff.Treble, trebleLift))
            .Concat(GrandStaffLayout.BassLineYs.Select(y => GrandStaffLayout.SeparateStaffY(y, Staff.Bass)))
            .Select(y => new GrandStaffLine(StaffX0, y, StaffX1, y, GrandStaffLineKind.Staff))
            .ToList();
        var (barlineY0, barlineY1) = GetCursorLineYBounds(trebleLift);
        lines.Add(new GrandStaffLine(StaffX0, barlineY0, StaffX0, barlineY1, GrandStaffLineKind.Barline));
        // The canvas places the brace's visible right edge a fixed pixel gap before this staff boundary.
        lines.Add(new GrandStaffLine(StaffX0, barlineY0, StaffX0, barlineY1, GrandStaffLineKind.Brace));
        return lines;
    }

    private static void AddLiveMeasureGrid(
        List<GrandStaffLine> lines,
        TimeSpan currentTime,
        TimeSignature timeSignature,
        Tempo tempo,
        int firstVisibleMeasure)
    {
        var (barlineY0, barlineY1) = GetCursorLineYBounds();
        foreach (var gridLine in GrandStaffLayout.GetLiveMeasureGridLines(
            currentTime,
            timeSignature,
            tempo,
            firstVisibleMeasure))
        {
            var kind = gridLine.Kind switch
            {
                GridLineKind.Barline => GrandStaffLineKind.Barline,
                GridLineKind.Beat => GrandStaffLineKind.Beat,
                GridLineKind.Cursor => GrandStaffLineKind.Cursor,
                _ => throw new ArgumentOutOfRangeException(nameof(gridLine), gridLine.Kind, message: null),
            };
            lines.Add(new GrandStaffLine(gridLine.X, barlineY0, gridLine.X, barlineY1, kind));
        }
    }

    // A clef stands on the line it names: canvas.js draws its outline from there.
    private static List<GrandStaffGlyph> BuildClefGlyphs(double trebleLift = 0) =>
    [
        BuildClefGlyph("𝄞", GrandStaffLayout.SeparateStaffY(GrandStaffLayout.TrebleLineYs[1], Staff.Treble, trebleLift)),
        BuildClefGlyph("𝄢", GrandStaffLayout.SeparateStaffY(GrandStaffLayout.BassLineYs[3], Staff.Bass)),
    ];

    private static GrandStaffGlyph BuildClefGlyph(string clef, double y)
    {
        var (above, below) = GetClefInk(clef);
        return new(
            clef, ClefX, y, GrandStaffGlyphKind.Clef, (above + below) * GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble));
    }

    /// <summary>A beam with the notes whose stems it starts and ends at; a hook has only one.</summary>
    private readonly record struct StemmedBeam(GrandStaffBeam Beam, ScoreNote Start, ScoreNote End);

    /// <summary>
    /// The beams where their stems are in the end: <see cref="ApplyChordLayout"/> moves a whole voice aside where another one
    /// has a note beside it.
    /// </summary>
    private static List<GrandStaffBeam> MoveBeamsToTheirStems(
        IReadOnlyList<StemmedBeam> beams,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides)
    {
        // The head farthest from the beam carries the stem; a second beside it stands across the stem.
        double Move(double x, ScoreNote note) => (float)x + (float)chordOverrides.GetValueOrDefault(note).StemXOffset;
        return
        [
            .. beams.Select(item => item.Beam with
            {
                X0 = Move(item.Beam.X0, item.Start),
                X1 = Move(item.Beam.X1, item.End),
            }),
        ];
    }

    private static IReadOnlyList<StemmedBeam> BuildBeams(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> notes,
        IDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        IDictionary<ScoreNote, GrandStaffBeam> primaryBeams,
        double trebleLift)
    {
        var beams = new List<StemmedBeam>();
        foreach (var measureStaff in notes.GroupBy(item => (item.Note.MeasureIndex, item.Note.Staff, item.Note.Voice)))
        {
            IReadOnlyList<BeamStem> stems = BuildChordGroups(measureStaff.OrderBy(item => item.Note.BeatOffset).ToArray());
            if (stems.Any(stem => stem[0].Note.Beams.Count > 0))
            {
                BuildExplicitBeams(stems, beams, beamOverrides, primaryBeams, trebleLift);
            }
            else
            {
                BuildLegacyBeams(stems, beams, beamOverrides, primaryBeams, trebleLift);
            }

            AddTremolosBetweenStems(stems, beams, beamOverrides, primaryBeams, trebleLift);
        }

        return beams;
    }

    /// <summary>The chords of one voice that a tremolo alternates between, and how many strokes it has.</summary>
    private static IEnumerable<(BeamStem First, BeamStem Second, int Marks)> FindTremoloPairs(IReadOnlyList<BeamStem> stems) =>
        from pair in stems.Zip(stems.Skip(1), (first, second) => (First: first, Second: second))
        let marks = GrandStaffTremoloPlacement.GetMarks(pair.First.Select(item => item.Note), ScoreTremoloKind.Start)
        where marks > 0 &&
            GrandStaffTremoloPlacement.GetMarks(pair.Second.Select(item => item.Note), ScoreTremoloKind.Stop) > 0
        select (pair.First, pair.Second, marks);

    /// <summary>
    /// The strokes of the tremolos between two notes with stems, inside the notes' own beam where they have one. The book has
    /// no such tremolo; its strokes float clear of both stems here, so that they are not taken for beams.
    /// </summary>
    private static void AddTremolosBetweenStems(
        IReadOnlyList<BeamStem> stems,
        ICollection<StemmedBeam> beams,
        IDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        IDictionary<ScoreNote, GrandStaffBeam> primaryBeams,
        double trebleLift)
    {
        foreach (var (first, second, marks) in FindTremoloPairs(stems))
        {
            var (firstNote, firstLayout) = first[0];
            var (secondNote, secondLayout) = second[0];
            if (!firstLayout.HasStem || !secondLayout.HasStem)
            {
                continue;
            }

            int beamCount = Math.Min(firstLayout.FlagCount, secondLayout.FlagCount);
            bool isBeamed = primaryBeams.TryGetValue(firstNote, out var firstBeam) &&
                primaryBeams.TryGetValue(secondNote, out var secondBeam) &&
                firstBeam == secondBeam;
            if (!isBeamed)
            {
                BeamStem[] pair = [first, second];
                StemDirection direction = ResolveBeamDirection([.. first, .. second]);
                var (y0, y1) = GetBeamEndYs(pair, direction, trebleLift);
                foreach (var (stem, stemEndY) in pair.Zip([y0, y1]))
                {
                    foreach (var item in stem)
                    {
                        beamOverrides[item.Note] = (direction, stemEndY, beamCount);
                    }
                }

                if (beamCount > 0)
                {
                    beams.Add(new StemmedBeam(
                        new GrandStaffBeam(firstLayout.X, y0, secondLayout.X, y1, beamCount, direction), firstNote, secondNote));
                }
            }

            beams.Add(new StemmedBeam(
                new GrandStaffBeam(
                    firstLayout.X,
                    beamOverrides[firstNote].StemEndY,
                    secondLayout.X,
                    beamOverrides[secondNote].StemEndY,
                    marks,
                    beamOverrides[firstNote].Direction,
                    Level: beamCount,
                    TremoloSpan: GrandStaffTremoloSpan.BetweenStems),
                firstNote,
                secondNote));
        }
    }

    /// <summary>The strokes of the tremolos between two whole notes: halfway up their heads, with a slant of one staff space at most.</summary>
    private static IEnumerable<GrandStaffBeam> BuildWholeNoteTremolos(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides,
        double trebleLift)
    {
        double GetMiddleY(BeamStem chord) => (GetBeamSideHeadY(chord, StemDirection.Up, trebleLift) +
            GetBeamSideHeadY(chord, StemDirection.Down, trebleLift)) / 2;

        return from voice in visibleNotes.GroupBy(item => (item.Note.MeasureIndex, item.Note.Staff, item.Note.Voice))
            from pair in FindTremoloPairs(BuildChordGroups([.. voice.OrderBy(item => item.Note.BeatOffset)]))
            where !pair.First[0].Layout.HasStem && !pair.Second[0].Layout.HasStem
            let staffSpace = GrandStaffLayout.GetRenderedStaffSpace(pair.First[0].Layout.Position.Staff)
            let halfHeight = (GrandStaffTremoloPlacement.BeamThickness + ((pair.Marks - 1) * BeamSpacingInStaffSpaces)) / 2 * staffSpace
            let topY = ((GetMiddleY(pair.First) + GetMiddleY(pair.Second)) / 2) + halfHeight
            let maximumRise = MaximumBeamRiseInStaffSpaces * staffSpace
            let halfRise = Math.Clamp(GetMiddleY(pair.Second) - GetMiddleY(pair.First), -maximumRise, maximumRise) / 2
            select new GrandStaffBeam(
                pair.First.Max(item => GetHeadX(item, chordOverrides)),
                topY - halfRise,
                pair.Second.Min(item => GetHeadX(item, chordOverrides)),
                topY + halfRise,
                pair.Marks,
                StemDirection.Up,
                TremoloSpan: GrandStaffTremoloSpan.BetweenHeads);
    }

    /// <summary>
    /// Where the strokes of the notes that are repeated stand, each on the note whose stem they cross: halfway between its
    /// chord's nearest head and its beams or flag. A stem that is too short for them is made longer.
    /// </summary>
    private static Dictionary<ScoreNote, GrandStaffTremolo> PlaceTremolos(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        IDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides,
        double trebleLift)
    {
        var tremolos = new Dictionary<ScoreNote, GrandStaffTremolo>();
        foreach (var chord in BuildChordGroups(visibleNotes))
        {
            int marks = GrandStaffTremoloPlacement.GetMarks(chord.Select(item => item.Note), ScoreTremoloKind.Single);
            if (marks == 0)
            {
                continue;
            }

            var (note, layout) = chord.First(item => !chordOverrides.GetValueOrDefault(item.Note).SuppressStem);
            bool hasOverride = beamOverrides.TryGetValue(note, out var stem);
            StemDirection direction = hasOverride
                ? stem.Direction
                : chordOverrides.GetValueOrDefault(note).DirectionOverride ?? layout.StemDirection;
            double headY = GetBeamSideHeadY(chord, direction, trebleLift);
            double staffSpace = (direction == StemDirection.Up ? 1 : -1) *
                GrandStaffLayout.GetRenderedStaffSpace(layout.Position.Staff);
            if (!layout.HasStem)
            {
                tremolos[note] = new GrandStaffTremolo(
                    marks, headY + (GrandStaffTremoloPlacement.GetDistanceFromWholeNote(marks) * staffSpace));
                continue;
            }

            double endY = hasOverride ? stem.StemEndY : GetStemEndY(note, layout, direction, trebleLift);
            double taken = GrandStaffTremoloPlacement.GetLengthOfBeamsOrFlag(
                stem.BeamCount, layout.FlagCount - stem.BeamCount, BeamSpacingInStaffSpaces);
            double length = Math.Max(
                (endY - headY) / staffSpace, GrandStaffTremoloPlacement.GetMinimumStemLength(marks, taken));
            if (length * Math.Abs(staffSpace) > Math.Abs(endY - headY))
            {
                beamOverrides[note] = (direction, headY + (length * staffSpace), stem.BeamCount);
            }

            tremolos[note] = new GrandStaffTremolo(
                marks, headY + (GrandStaffTremoloPlacement.GetDistanceOnStem(length, taken) * staffSpace));
        }

        return tremolos;
    }

    // Strokes on a stem are within the note's own height.
    private static IEnumerable<StaffInk> GetWholeNoteTremoloInk(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        IReadOnlyDictionary<ScoreNote, GrandStaffTremolo> tremolos) =>
        from item in visibleNotes
        where IsWholeNote(item.Layout) && tremolos.ContainsKey(item.Note)
        let staff = item.Layout.Position.Staff
        let tremolo = tremolos[item.Note]
        let halfHeight = GrandStaffTremoloPlacement.GetHeight(tremolo.Marks) / 2 * GrandStaffLayout.GetRenderedStaffSpace(staff)
        select new StaffInk(item.Note.MeasureIndex, staff, tremolo.Y + halfHeight, tremolo.Y - halfHeight);

    private static void BuildLegacyBeams(
        IReadOnlyList<BeamStem> stems,
        ICollection<StemmedBeam> beams,
        IDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        IDictionary<ScoreNote, GrandStaffBeam> primaryBeams,
        double trebleLift)
    {
        var currentGroup = new List<BeamStem>();
        foreach (BeamStem stem in stems)
        {
            switch (stem[0].Note.BeamState)
            {
                case BeamState.Begin:
                    currentGroup.Clear();
                    currentGroup.Add(stem);
                    break;
                case BeamState.Continue when currentGroup.Count > 0:
                    currentGroup.Add(stem);
                    break;
                case BeamState.End when currentGroup.Count > 0:
                    currentGroup.Add(stem);
                    int beamCount = currentGroup.Min(candidate => candidate[0].Layout.FlagCount);
                    AddPrimaryBeam(currentGroup, beamCount, beams, beamOverrides, primaryBeams, trebleLift);
                    currentGroup.Clear();
                    break;
                default:
                    currentGroup.Clear();
                    break;
            }
        }
    }

    private static void BuildExplicitBeams(
        IReadOnlyList<BeamStem> stems,
        ICollection<StemmedBeam> beams,
        IDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        IDictionary<ScoreNote, GrandStaffBeam> primaryBeams,
        double trebleLift)
    {
        int highestBeamLevel = stems.Max(stem => stem[0].Note.Beams.Count == 0
            ? 0
            : Math.Min(stem[0].Layout.FlagCount, stem[0].Note.Beams.Max(beam => beam.Number)));
        var primaryGroups = new Dictionary<BeamStem, IReadOnlyList<BeamStem>>();
        for (int beamLevel = 1; beamLevel <= highestBeamLevel; beamLevel++)
        {
            var currentGroup = new List<BeamStem>();
            foreach (BeamStem stem in stems)
            {
                ScoreBeamKind? kind = GetBeamKind(stem[0].Note, beamLevel);
                switch (kind)
                {
                    case ScoreBeamKind.Begin:
                        currentGroup.Clear();
                        currentGroup.Add(stem);
                        break;
                    case ScoreBeamKind.Continue when currentGroup.Count > 0:
                        currentGroup.Add(stem);
                        break;
                    case ScoreBeamKind.End when currentGroup.Count > 0:
                        currentGroup.Add(stem);
                        if (beamLevel == 1)
                        {
                            AddPrimaryBeam(currentGroup, 1, beams, beamOverrides, primaryBeams, trebleLift);
                            var primaryGroup = currentGroup.ToArray();
                            foreach (BeamStem member in primaryGroup)
                            {
                                primaryGroups[member] = primaryGroup;
                            }
                        }
                        else
                        {
                            AddSecondaryBeam(currentGroup, beamLevel, beams, beamOverrides);
                        }

                        currentGroup.Clear();
                        break;
                    case ScoreBeamKind.ForwardHook:
                    case ScoreBeamKind.BackwardHook:
                        AddBeamHook(stem, beamLevel, kind.Value, primaryGroups, beams, beamOverrides);
                        currentGroup.Clear();
                        break;
                    default:
                        currentGroup.Clear();
                        break;
                }
            }
        }
    }

    private static ScoreBeamKind? GetBeamKind(ScoreNote note, int beamLevel) =>
        note.Beams.FirstOrDefault(beam => beam.Number == beamLevel)?.Kind;

    private static void AddPrimaryBeam(
        IReadOnlyList<BeamStem> group,
        int beamCount,
        ICollection<StemmedBeam> beams,
        IDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        IDictionary<ScoreNote, GrandStaffBeam> primaryBeams,
        double trebleLift)
    {
        if (group.Count < 2)
        {
            return;
        }

        if (beamCount == 0)
        {
            return;
        }

        var notes = group.SelectMany(stem => stem).ToArray();
        StemDirection direction = ResolveBeamDirection(notes);
        double x0 = group[0][0].Layout.X;
        double x1 = group[^1][0].Layout.X;
        var (y0, y1) = GetBeamEndYs(group, direction, trebleLift);
        var beam = new GrandStaffBeam(x0, y0, x1, y1, beamCount, direction);
        beams.Add(new StemmedBeam(beam, group[0][0].Note, group[^1][0].Note));

        foreach (var item in notes)
        {
            double progress = x1 == x0 ? 0 : (item.Layout.X - x0) / (x1 - x0);
            double stemEndY = y0 + ((y1 - y0) * progress);
            beamOverrides[item.Note] = (direction, stemEndY, beamCount);
            primaryBeams[item.Note] = beam;
        }
    }

    private static void AddSecondaryBeam(
        IReadOnlyList<BeamStem> group,
        int beamLevel,
        ICollection<StemmedBeam> beams,
        IDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides)
    {
        if (group.Count < 2 || group.Any(stem => !beamOverrides.ContainsKey(stem[0].Note)))
        {
            return;
        }

        var firstOverride = beamOverrides[group[0][0].Note];
        var lastOverride = beamOverrides[group[^1][0].Note];
        beams.Add(new StemmedBeam(
            new GrandStaffBeam(
                X0: group[0][0].Layout.X,
                Y0: firstOverride.StemEndY,
                X1: group[^1][0].Layout.X,
                Y1: lastOverride.StemEndY,
                Count: 1,
                StemDirection: firstOverride.Direction,
                Level: beamLevel - 1),
            group[0][0].Note,
            group[^1][0].Note));
        foreach (BeamStem stem in group)
        {
            RaiseBeamCount(stem, beamLevel, beamOverrides);
        }
    }

    private static void RaiseBeamCount(
        BeamStem stem,
        int beamLevel,
        IDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides)
    {
        foreach (var item in stem)
        {
            var beamOverride = beamOverrides[item.Note];
            beamOverrides[item.Note] = beamOverride with { BeamCount = Math.Max(beamOverride.BeamCount, beamLevel) };
        }
    }

    private static void AddBeamHook(
        BeamStem stem,
        int beamLevel,
        ScoreBeamKind kind,
        IReadOnlyDictionary<BeamStem, IReadOnlyList<BeamStem>> primaryGroups,
        ICollection<StemmedBeam> beams,
        IDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides)
    {
        if (!primaryGroups.TryGetValue(stem, out IReadOnlyList<BeamStem>? group))
        {
            return;
        }

        double stemX = stem[0].Layout.X;
        var beamOverride = beamOverrides[stem[0].Note];
        double hookX = GetBeamHookRoomEndX(stemX, kind, group);
        beams.Add(new StemmedBeam(
            new GrandStaffBeam(
                X0: stemX,
                Y0: beamOverride.StemEndY,
                X1: hookX,
                Y1: beamOverride.StemEndY + ((hookX - stemX) * GetBeamSlope(group, beamOverrides)),
                Count: 1,
                StemDirection: beamOverride.Direction,
                Level: beamLevel - 1,
                IsHook: true),
            stem[0].Note,
            stem[0].Note));
        RaiseBeamCount(stem, beamLevel, beamOverrides);
    }

    /// <summary>
    /// Where a hook has to end at the latest: its share of the gap to the next stem of its group on its own side. A hook
    /// that points out of its group has no such stem, so it takes its share of the gap on the other side.
    /// </summary>
    private static double GetBeamHookRoomEndX(double stemX, ScoreBeamKind kind, IReadOnlyList<BeamStem> group)
    {
        int direction = kind == ScoreBeamKind.ForwardHook ? 1 : -1;
        double[] gaps = group.Select(stem => stem[0].Layout.X - stemX).Where(gap => gap != 0).ToArray();
        double[] gapsOnHookSide = gaps.Where(gap => Math.Sign(gap) == direction).ToArray();
        double nearestGap = (gapsOnHookSide.Length > 0 ? gapsOnHookSide : gaps).Select(Math.Abs).DefaultIfEmpty(0).Min();
        return stemX + (direction * nearestGap * BeamHookMaximumGapFraction);
    }

    private static double GetBeamSlope(
        IReadOnlyList<BeamStem> group,
        IDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides)
    {
        var first = group[0][0];
        var last = group[^1][0];
        double width = last.Layout.X - first.Layout.X;
        return width == 0 ? 0 : (beamOverrides[last.Note].StemEndY - beamOverrides[first.Note].StemEndY) / width;
    }

    private static StemDirection ResolveBeamDirection(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> group)
    {
        Staff staff = group[0].Layout.Position.Staff;
        var staffLines = staff == Staff.Treble ? GrandStaffLayout.TrebleLineYs : GrandStaffLayout.BassLineYs;
        double averageY = group.Average(item => item.Layout.Position.Y);
        StemDirection automaticDirection = averageY < staffLines[2] ? StemDirection.Up : StemDirection.Down;
        ScoreStemDirection[] explicitDirections = group
            .Select(item => item.Note.StemDirection)
            .OfType<ScoreStemDirection>()
            .Distinct()
            .ToArray();
        return explicitDirections.Length == 1
            ? group.First(item => item.Note.StemDirection == explicitDirections[0]).Layout.StemDirection
            : automaticDirection;
    }

    /// <summary>
    /// Where a beam starts and ends: at its first and last stems' imported ends, or at least the usual stem length from their
    /// heads with the slant of <see cref="GetBeamRise"/>, moved off every head of the group that it would otherwise touch. A
    /// group with a note drawn on the other staff gets a level beam past all of its heads, since a line between its ends would
    /// run through the staves.
    /// </summary>
    private static (double Y0, double Y1) GetBeamEndYs(
        IReadOnlyList<BeamStem> group,
        StemDirection direction,
        double trebleLift)
    {
        int sign = direction == StemDirection.Up ? 1 : -1;
        int levels = group.Max(stem => stem[0].Layout.FlagCount +
            GrandStaffTremoloPlacement.GetMarks(stem.Select(item => item.Note), ScoreTremoloKind.Start));
        double GetExtraLength(int levelsThatFit) =>
            Math.Max(0, levels - levelsThatFit) * BeamSpacingInStaffSpaces * GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble);
        double stemLength = GrandStaffLayout.StemLength + GetExtraLength(levelsThatFit: 3);
        double minimumLength =
            (GrandStaffLayout.MinimumStemLengthInStaffSpaces * GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble)) +
            GetExtraLength(levelsThatFit: 1);
        double GetMinimumLength(BeamStem stem)
        {
            int marks = GrandStaffTremoloPlacement.GetMarks(stem.Select(item => item.Note), ScoreTremoloKind.Single);
            return marks == 0 ? minimumLength : Math.Max(minimumLength, GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble) *
                GrandStaffTremoloPlacement.GetMinimumStemLength(
                    marks,
                    GrandStaffTremoloPlacement.GetLengthOfBeamsOrFlag(stem[0].Layout.FlagCount, flagCount: 0, BeamSpacingInStaffSpaces)));
        }

        // Heights are counted along the stems, so the outermost one is the highest whichever way they point.
        double[] heads = [.. group.Select(stem => sign * GetBeamSideHeadY(stem, direction, trebleLift))];
        if (group.Any(stem => stem[0].Layout.Position.Staff != group[0][0].Layout.Position.Staff))
        {
            double levelY = sign * (heads.Max() + Math.Max(stemLength, group.Max(GetMinimumLength)));
            return (levelY, levelY);
        }

        double? GetImportedEnd(BeamStem stem)
        {
            var (note, layout) = GetBeamSideNote(stem, direction);
            return sign * GetImportedStemEndY(note, layout, direction, trebleLift);
        }

        double rise = sign * GetBeamRise(group, direction, trebleLift);
        Staff staff = group[0][0].Layout.Position.Staff;
        double middleY = sign * GrandStaffLayout.SeparateStaffY(
            (staff == Staff.Treble ? GrandStaffLayout.TrebleLineYs : GrandStaffLayout.BassLineYs)[2], staff, trebleLift);
        double usualFirst = Math.Max(Math.Max(heads[0], heads[^1] - rise) + stemLength, middleY - Math.Min(0, rise));
        (double first, double last) = (GetImportedEnd(group[0]), GetImportedEnd(group[^1])) is ({ } importedFirst, { } importedLast)
            ? (importedFirst, importedLast)
            : (usualFirst, usualFirst + rise);
        double x0 = group[0][0].Layout.X;
        double width = group[^1][0].Layout.X - x0;
        double shortfall = group
            .Select((stem, index) => heads[index] + GetMinimumLength(stem) -
                double.Lerp(first, last, width == 0 ? 0 : (stem[0].Layout.X - x0) / width))
            .Append(0)
            .Max();
        return (sign * (first + shortfall), sign * (last + shortfall));
    }

    /// <summary>
    /// How far a beam without usable imported ends rises from its first stem to its last: as printed, which still holds where
    /// the ends were measured from another staff or clef than the drawn one, or else as its outer heads do.
    /// </summary>
    private static double GetBeamRise(IReadOnlyList<BeamStem> group, StemDirection direction, double trebleLift)
    {
        ScoreNote first = GetBeamSideNote(group[0], direction).Note;
        ScoreNote last = GetBeamSideNote(group[^1], direction).Note;
        double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble);
        double rise = first.Staff == last.Staff && last.StemEndYInTenths - first.StemEndYInTenths is { } printedRiseInTenths
            ? printedRiseInTenths / 10 * staffSpace
            : GetBeamSideHeadY(group[^1], direction, trebleLift) - GetBeamSideHeadY(group[0], direction, trebleLift);
        double maximumRise = MaximumBeamRiseInStaffSpaces * staffSpace;
        return Math.Clamp(rise, -maximumRise, maximumRise);
    }

    // A chord's stem is measured from its note nearest the beam.
    private static (ScoreNote Note, ScoreNoteLayout Layout) GetBeamSideNote(BeamStem stem, StemDirection direction) =>
        direction == StemDirection.Up
            ? stem.MaxBy(item => item.Layout.Position.Y)
            : stem.MinBy(item => item.Layout.Position.Y);

    private static double GetBeamSideHeadY(BeamStem stem, StemDirection direction, double trebleLift)
    {
        StaffPlacement position = GetBeamSideNote(stem, direction).Layout.Position;
        return GrandStaffLayout.SeparateStaffY(position.Y, position.Staff, trebleLift);
    }

    private static double GetStemEndY(
        ScoreNote note,
        ScoreNoteLayout layout,
        StemDirection direction,
        double trebleLift) =>
        GetImportedStemEndY(note, layout, direction, trebleLift) ??
        GrandStaffLayout.GetUsualStemEndY(
            GrandStaffLayout.SeparateStaffY(layout.Position.Y, layout.Position.Staff, trebleLift),
            layout.Position.Staff,
            direction,
            trebleLift);

    // An imported end belongs to the stem as it was written, so one drawn the other way does not have it.
    private static double? GetImportedStemEndY(
        ScoreNote note,
        ScoreNoteLayout layout,
        StemDirection direction,
        double trebleLift) =>
        note.StemDirection is { } written && (written == ScoreStemDirection.Up) != (direction == StemDirection.Up)
            ? null
            : GrandStaffLayout.GetImportedStemEndY(note, layout.Position.Staff, trebleLift);

    /// <summary>
    /// Numbers the window's tuplets. One whose notes all hang on one beam gets its numeral at that beam, outside it; the
    /// others (with rests, or with notes that have no beam) get a bracket over their staff's notation, whose room is
    /// returned through <paramref name="extraInk"/>.
    /// </summary>
    private static List<GrandStaffTupletBracket> AddTuplets(
        Score score,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        IReadOnlyDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        IReadOnlyDictionary<ScoreNote, GrandStaffBeam> primaryBeams,
        IReadOnlyDictionary<int, ScoreNotationMeasureLayout> notationMeasureLayouts,
        IReadOnlyList<int> keyFifthsByMeasure,
        bool drawRests,
        ICollection<GrandStaffGlyph> glyphs,
        ICollection<StaffInk> extraInk,
        double trebleLift)
    {
        var brackets = new List<GrandStaffTupletBracket>();
        foreach (var (measureIndex, measureLayout) in notationMeasureLayouts)
        {
            ScoreMeasure measure = score.Measures[measureIndex];
            foreach (ScoreTupletGroup tuplet in ScoreTupletGroup.Find(
                measure.Notes, drawRests ? measure.Rests : [], score.TimeSignature))
            {
                var notes = visibleNotes.Where(item => tuplet.Notes.Contains(item.Note)).ToArray();
                if (notes.Length == 0)
                {
                    continue;
                }

                string numeral = tuplet.ActualNotes.ToString(CultureInfo.InvariantCulture);
                double x0 = measureLayout.GetHeadX(tuplet.StartBeat);
                double x1 = measureLayout.GetHeadX(tuplet.LastBeat);
                if (!tuplet.HasRests &&
                    primaryBeams.TryGetValue(notes[0].Note, out GrandStaffBeam? beam) &&
                    notes.All(item => primaryBeams.GetValueOrDefault(item.Note) == beam))
                {
                    double x = (x0 + x1) / 2;
                    double beamY = double.Lerp(beam.Y0, beam.Y1, beam.X1 == beam.X0 ? 0 : (x - beam.X0) / (beam.X1 - beam.X0));
                    double clearance = TupletGlyphClearanceInStaffSpaces *
                        GrandStaffLayout.GetRenderedStaffSpace(notes[0].Layout.Position.Staff);
                    glyphs.Add(new GrandStaffGlyph(
                        numeral,
                        x,
                        beam.StemDirection == StemDirection.Up ? beamY + clearance : beamY - clearance,
                        GrandStaffGlyphKind.Tuplet));
                    continue;
                }

                Staff staff = notes.Any(item => item.Layout.Position.Staff == Staff.Treble) ? Staff.Treble : Staff.Bass;
                double notationTopY = GetNotationTopYByMeasure(
                    staff,
                    [
                        .. visibleNotes.Where(item =>
                            item.Note.MeasureIndex == measureIndex &&
                            item.Note.BeatOffset > tuplet.StartBeat - BeatComparisonTolerance &&
                            item.Note.BeatOffset < tuplet.LastBeat + BeatComparisonTolerance),
                    ],
                    beamOverrides,
                    keyFifthsByMeasure,
                    ties: [],
                    slurs: [],
                    extraInk: [],
                    trebleLift,
                    includeOctaveShiftGuides: false)[measureIndex];
                double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(staff);
                double halfHeight = TupletNumeralHalfHeightInStaffSpaces * staffSpace;
                double y = notationTopY + halfHeight + (MarkGapInStaffSpaces * staffSpace);
                brackets.Add(new GrandStaffTupletBracket(x0, x1, y, numeral));
                extraInk.Add(new StaffInk(measureIndex, staff, y + halfHeight, y - halfHeight));
            }
        }

        return brackets;
    }

    /// <summary>
    /// Per-note adjustments produced by <see cref="ApplyChordLayout"/>: how far a chord member's
    /// notehead (and everything anchored to it — ledger lines, accidental, fermata) is displaced
    /// to the side of the shared stem, and whether this member draws its own stem/flags at all
    /// (only the chord's stem-owning member does; the rest share its stem visually). <c>StemXOffset</c> is how far that stem
    /// itself is moved, with its whole chord, beside another voice. <c>DistanceInStaffSpaces</c> is what XOffset stands for on
    /// the staff (see <see cref="GrandStaffHeadShift"/>).
    /// </summary>
    private readonly record struct ChordNoteOverride(
        double XOffset,
        bool SuppressStem,
        StemDirection? DirectionOverride = null,
        double StemXOffset = 0,
        double DistanceInStaffSpaces = 0);

    /// <summary>
    /// Groups simultaneous notes that form one true MusicXML chord (contiguous
    /// <see cref="ScoreNote.IsChordContinuation"/> runs on the same notation staff), displaces
    /// noteheads that are a 2nd apart to the correct side of the shared stem, and gives the
    /// group's stem-owning member a <paramref name="beamOverrides"/> entry spanning the full
    /// chord so it renders as a single stem. Beamed chords are left untouched here:
    /// <see cref="BuildBeams"/> already took every member's stem to the beam, and displacing their
    /// 2nds is out of scope for this pass. Afterward, independent voices that share an onset and
    /// staff without a real chord link between them (different durations, so never eligible for a
    /// shared stem) still get pulled apart via <see cref="ApplyVoiceOverlapDisplacement"/> — they
    /// are just as unreadable fully overlapping as an undisplaced chord would be.
    /// </summary>
    private static void ApplyChordLayout(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> notes,
        IDictionary<ScoreNote, ChordNoteOverride> chordOverrides,
        IDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        double trebleLift)
    {
        IReadOnlyList<IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)>> chordGroups = BuildChordGroups(notes);
        foreach (var group in chordGroups)
        {
            if (group.Count < 2)
            {
                continue;
            }

            bool isBeamed = beamOverrides.TryGetValue(group[0].Note, out var beam);
            StemDirection direction = isBeamed ? beam.Direction : ResolveChordStemDirection(group);
            var ordered = (direction == StemDirection.Up
                    ? group.OrderBy(item => item.Layout.Position.DiatonicPosition.DiatonicOffset)
                    : group.OrderByDescending(item => item.Layout.Position.DiatonicPosition.DiatonicOffset))
                .ToArray();

            bool[] displaced = FindDisplacedSeconds(
                Array.ConvertAll(ordered, item => item.Layout.Position.DiatonicPosition.DiatonicOffset));

            // Every head of a beamed chord draws the same stem, so that it needs no other unless one stands across it.
            if (isBeamed && !displaced.Contains(true))
            {
                continue;
            }

            double displacementSign = direction == StemDirection.Up ? 1 : -1;
            var (secondDisplacement, distanceInStaffSpaces) = GetSecondDisplacement(ordered);
            double maxDisplacement = ClampDisplacementToNeighbor(
                notes,
                ordered[0].Note,
                ordered[0].Layout.Position.Staff,
                ordered[0].Layout.X,
                displacementSign,
                secondDisplacement);

            for (int index = 0; index < ordered.Length; index++)
            {
                chordOverrides[ordered[index].Note] = new ChordNoteOverride(
                    displaced[index] ? displacementSign * maxDisplacement : 0,
                    SuppressStem: index > 0,
                    DistanceInStaffSpaces: displaced[index] ? displacementSign * distanceInStaffSpaces : 0);
            }

            if (isBeamed)
            {
                continue;
            }

            Staff staff = ordered[0].Layout.Position.Staff;
            double stemEndY = GrandStaffLayout.GetUsualStemEndY(
                GrandStaffLayout.SeparateStaffY(ordered[^1].Layout.Position.Y, staff, trebleLift), staff, direction, trebleLift);
            beamOverrides[ordered[0].Note] = (direction, stemEndY, BeamCount: 0);
        }

        ApplyVoiceOverlapDisplacement(notes, chordGroups, chordOverrides);
    }

    /// <summary>
    /// Which notes of a chord stand on the other side of its stem: every second one of a row of neighbours, counted from where
    /// the stem starts, as <paramref name="diatonicOffsets"/> are ordered.
    /// </summary>
    internal static bool[] FindDisplacedSeconds(int[] diatonicOffsets)
    {
        var displaced = new bool[diatonicOffsets.Length];
        for (int index = 1; index < displaced.Length; index++)
        {
            displaced[index] = Math.Abs(diatonicOffsets[index] - diatonicOffsets[index - 1]) == 1 && !displaced[index - 1];
        }

        return displaced;
    }

    private static bool IsWholeNote(ScoreNoteLayout layout) => !layout.HasStem;

    /// <summary>
    /// How far apart the heads of a 2nd stand when <paramref name="left"/> are the ones on its left: in scene-X units, and on
    /// the staff.
    /// </summary>
    private static (double X, double InStaffSpaces) GetSecondDisplacement(IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> left) =>
        GetSecondDisplacement(
            left.Any(item => IsWholeNote(item.Layout)),
            left.Any(item => item.Layout.HeadStyle != NoteHeadStyle.Filled));

    internal static (double X, double InStaffSpaces) GetSecondDisplacement(bool hasWholeNotes, bool hasOpenHeads) =>
        hasWholeNotes ? (WholeNoteheadDisplacement, WholeNoteSecondDistanceInStaffSpaces)
        : hasOpenHeads ? (HalfNoteheadDisplacement, HalfNoteSecondDistanceInStaffSpaces)
        : (ChordNoteheadDisplacement, SecondDistanceInStaffSpaces);

    /// <summary>The heads that <see cref="ApplyChordLayout"/> moved aside, once per place.</summary>
    private static GrandStaffHeadShift[] GetHeadShifts(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> notes,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides,
        IReadOnlyList<float> barlineXs)
    {
        var shifts = new Dictionary<double, GrandStaffHeadShift>();
        foreach (var item in notes)
        {
            var (note, layout) = item;
            if (!chordOverrides.TryGetValue(note, out var chordOverride) || chordOverride.XOffset == 0)
            {
                continue;
            }

            double[] others =
            [
                GrandStaffLayout.ScoreX0,
                GrandStaffLayout.ScoreX1,
                .. barlineXs,
                .. notes
                    .Where(other =>
                        other.Layout.Position.Staff == layout.Position.Staff &&
                        (other.Note.MeasureIndex, other.Note.BeatOffset) != (note.MeasureIndex, note.BeatOffset))
                    .Select(other => (double)GetHeadX(other, chordOverrides)),
            ];
            double limitX = chordOverride.XOffset > 0
                ? others.Where(x => x > layout.X).DefaultIfEmpty(GrandStaffLayout.ScoreX1).Min()
                : others.Where(x => x < layout.X).DefaultIfEmpty(GrandStaffLayout.ScoreX0).Max();
            float x = GetHeadX(item, chordOverrides);
            shifts.TryAdd(x, new GrandStaffHeadShift(x, layout.X, chordOverride.DistanceInStaffSpaces, limitX));
        }

        return [.. shifts.Values];
    }

    /// <summary>
    /// Clamps a requested chord-notehead displacement so it can never cross past the nearest
    /// same-staff neighbor at a different onset in this measure. The spacing
    /// (<see cref="ScoreHeadPlacement"/>) tries to leave room for this, but a room is capped in a
    /// busy measure and must never be the only thing preventing a displaced notehead from visually
    /// landing behind — or on top of — its neighbor.
    /// </summary>
    private static double ClampDisplacementToNeighbor(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> notes,
        ScoreNote referenceNote,
        Staff staff,
        double referenceX,
        double displacementSign,
        double requestedDisplacement)
    {
        if (displacementSign < 0)
        {
            double? previousNeighborX = notes
                .Where(item =>
                    item.Note.MeasureIndex == referenceNote.MeasureIndex &&
                    item.Layout.Position.Staff == staff &&
                    item.Note.BeatOffset < referenceNote.BeatOffset)
                .Select(item => (double?)item.Layout.X)
                .Max();
            return previousNeighborX is { } previousX
                ? Math.Clamp(referenceX - previousX - MinimumOnsetClearance, 0, requestedDisplacement)
                : requestedDisplacement;
        }

        double? nextNeighborX = notes
            .Where(item =>
                item.Note.MeasureIndex == referenceNote.MeasureIndex &&
                item.Layout.Position.Staff == staff &&
                item.Note.BeatOffset > referenceNote.BeatOffset)
            .Select(item => (double?)item.Layout.X)
            .Min();
        return nextNeighborX is { } nextX
            ? Math.Clamp(nextX - referenceX - MinimumOnsetClearance, 0, requestedDisplacement)
            : requestedDisplacement;
    }

    /// <summary>
    /// Displaces independent voices — chord groups from <see cref="BuildChordGroups"/> that share
    /// an onset and staff but were never linked by a real <c>&lt;chord/&gt;</c>, so each keeps its
    /// own stem — when they are pitch-adjacent enough to otherwise render on top of each other.
    /// Two notes at the same onset with different durations can never be one real chord (a chord
    /// shares a single stem and duration across all its members), but they are exactly as
    /// unreadable fully overlapping as an undisplaced chord would be. Reuses the same "flip sides
    /// on each adjacent 2nd" rule as real chords, and the same neighbor clamp, but only ever
    /// shifts whole voices as rigid units — a voice that already got its own internal chord
    /// displacement in the caller's earlier loop keeps that shape, just moved as one piece.
    /// </summary>
    private static void ApplyVoiceOverlapDisplacement(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> notes,
        IReadOnlyList<IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)>> chordGroups,
        IDictionary<ScoreNote, ChordNoteOverride> chordOverrides)
    {
        var buckets = chordGroups.GroupBy(group =>
            (group[0].Note.MeasureIndex, group[0].Note.BeatOffset, group[0].Layout.Position.Staff));
        foreach (var bucket in buckets)
        {
            var voices = bucket.ToArray();
            if (voices.Length < 2)
            {
                continue;
            }

            var ordered = voices
                .OrderBy(voice => voice.Average(item => item.Layout.Position.DiatonicPosition.DiatonicOffset))
                .ToArray();

            var displaced = new bool[ordered.Length];
            for (int index = 1; index < ordered.Length; index++)
            {
                int forwardGap = Math.Abs(
                    ordered[index].Min(item => item.Layout.Position.DiatonicPosition.DiatonicOffset) -
                    ordered[index - 1].Max(item => item.Layout.Position.DiatonicPosition.DiatonicOffset));
                int backwardGap = Math.Abs(
                    ordered[index].Max(item => item.Layout.Position.DiatonicPosition.DiatonicOffset) -
                    ordered[index - 1].Min(item => item.Layout.Position.DiatonicPosition.DiatonicOffset));
                displaced[index] = Math.Min(forwardGap, backwardGap) <= 1 && !displaced[index - 1];
            }

            if (!displaced.Any(needsDisplacement => needsDisplacement))
            {
                // No two voices in this bucket are actually close enough to collide (e.g. a 5th
                // apart) — leave each note's independently-resolved stem direction alone. The
                // top-voice-up/bottom-voice-down convention below is only for telling apart
                // voices that would otherwise visually overlap.
                continue;
            }

            // Independent voices sharing a staff use a different stem-direction convention than a
            // single line of notes once they're close enough to need disambiguating: the top
            // voice always stems up and the bottom voice always stems down, regardless of where
            // either one actually sits relative to the middle line, so a reader can keep each
            // voice visually distinct. (Any voices strictly between the top and bottom keep
            // whatever direction their own pitch already resolved to — three or more real,
            // independent voices sharing one exact onset on one staff is rare enough not to need
            // a general rule here.) A direction written in the score is the engraver's own choice and stays.
            var directionOverrides = new StemDirection?[ordered.Length];
            directionOverrides[0] = HasWrittenStemDirection(ordered[0]) ? null : StemDirection.Down;
            directionOverrides[^1] = HasWrittenStemDirection(ordered[^1]) ? null : StemDirection.Up;

            for (int index = 0; index < ordered.Length; index++)
            {
                double shift = 0;
                double distanceInStaffSpaces = 0;
                if (displaced[index])
                {
                    StemDirection ownDirection = directionOverrides[index] ?? ResolveChordStemDirection(ordered[index]);
                    double displacementSign = ownDirection == StemDirection.Up ? 1 : -1;
                    var anchor = ordered[index][0];
                    var second = GetSecondDisplacement(displacementSign > 0 ? ordered[index - 1] : ordered[index]);
                    distanceInStaffSpaces = displacementSign * second.InStaffSpaces;
                    shift = ClampDisplacementToNeighbor(
                        notes,
                        anchor.Note,
                        anchor.Layout.Position.Staff,
                        anchor.Layout.X,
                        displacementSign,
                        second.X) * displacementSign;
                }

                if (shift == 0 && directionOverrides[index] is null)
                {
                    continue;
                }

                foreach (var (note, _) in ordered[index])
                {
                    ChordNoteOverride existing = chordOverrides.TryGetValue(note, out var current)
                        ? current
                        : new ChordNoteOverride(0, SuppressStem: false);
                    chordOverrides[note] = existing with
                    {
                        XOffset = existing.XOffset + shift,
                        StemXOffset = shift,
                        DistanceInStaffSpaces = existing.DistanceInStaffSpaces + distanceInStaffSpaces,
                        DirectionOverride = directionOverrides[index] ?? existing.DirectionOverride,
                    };
                }
            }
        }
    }

    private static IReadOnlyList<IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)>> BuildChordGroups(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> notes)
    {
        var groups = new List<List<(ScoreNote Note, ScoreNoteLayout Layout)>>();
        foreach (var item in notes)
        {
            List<(ScoreNote Note, ScoreNoteLayout Layout)>? currentGroup = groups.Count > 0 ? groups[^1] : null;
            bool continuesChord = item.Note.IsChordContinuation &&
                currentGroup is not null &&
                currentGroup[^1].Note.MeasureIndex == item.Note.MeasureIndex &&
                currentGroup[^1].Layout.Position.Staff == item.Layout.Position.Staff;
            if (continuesChord)
            {
                currentGroup!.Add(item);
            }
            else
            {
                groups.Add([item]);
            }
        }

        return groups;
    }

    private static bool HasWrittenStemDirection(IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> group) =>
        group.Select(item => item.Note.StemDirection).OfType<ScoreStemDirection>().Distinct().Count() == 1;

    private static StemDirection ResolveChordStemDirection(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> group)
    {
        StemDirection automaticDirection = GetChordStemDirection(
            group.Select(item => item.Layout.Position.Y), group[0].Layout.Position.Staff);
        var explicitDirections = group
            .Select(item => item.Note.StemDirection)
            .OfType<ScoreStemDirection>()
            .Distinct()
            .ToArray();
        return explicitDirections.Length == 1
            ? group.First(item => item.Note.StemDirection == explicitDirections[0]).Layout.StemDirection
            : automaticDirection;
    }

    internal static StemDirection GetChordStemDirection(IEnumerable<float> positionYs, Staff staff)
    {
        var staffLines = staff == Staff.Treble ? GrandStaffLayout.TrebleLineYs : GrandStaffLayout.BassLineYs;
        return positionYs.Average(y => (double)y) < staffLines[2] ? StemDirection.Up : StemDirection.Down;
    }

    // The signatures the window opens with: the key in effect at its first measure (a change in that very measure
    // included), so scrolling to a later part of the piece never shows a stale key.
    private static void AddScoreSignatures(
        ICollection<GrandStaffGlyph> glyphs,
        Score score,
        ScoreTimingIndex timing,
        int firstVisibleMeasure,
        double trebleLift)
    {
        int keyFifths = firstVisibleMeasure < timing.KeyFifthsByMeasure.Count
            ? timing.KeyFifthsByMeasure[firstVisibleMeasure]
            : score.KeyFifths;
        int accidentalCount = Math.Abs(keyFifths);
        double spacing = GetOpeningKeySignatureSpacing(accidentalCount);
        AddKeySignatureGlyphs(glyphs, keyFifths, spacing, trebleLift);
        double timeSignatureX = accidentalCount == 0
            ? ScoreTimeSignatureX
            : KeySignatureX0
                + ((accidentalCount - 1) * spacing)
                + TimeSignatureGapAfterKeySignature;
        TimeSignature meter = firstVisibleMeasure < timing.MetersByMeasure.Count
            ? timing.MetersByMeasure[firstVisibleMeasure]
            : score.TimeSignature;
        ScoreTimeSymbol? symbol = firstVisibleMeasure < timing.TimeSymbolsByMeasure.Count
            ? timing.TimeSymbolsByMeasure[firstVisibleMeasure]
            : score.TimeSymbol;
        AddTimeSignatureGlyphs(glyphs, meter, symbol, timeSignatureX, trebleLift);
    }

    private static double GetOpeningKeySignatureSpacing(int accidentalCount) =>
        accidentalCount <= 1
            ? KeySignatureXSpacing
            : Math.Min(
                KeySignatureXSpacing,
                (OpeningTimeSignatureMaxX - TimeSignatureGapAfterKeySignature - KeySignatureX0) / (accidentalCount - 1));

    /// <summary>
    /// The new key and meter that a measure inside a row starts with, and the room (scene-X) that each takes at its left edge
    /// before its time axis starts; 0 for the one that does not change.
    /// </summary>
    private readonly record struct SignatureChange(
        IReadOnlyList<(string Text, bool IsSharp, int OrderIndex)> KeyGlyphs,
        double KeyLeftMargin,
        double KeySpacing,
        double KeyWidth,
        double MeterWidth)
    {
        internal double Width => KeyWidth + MeterWidth;
    }

    private static SignatureChange CreateSignatureChange(ScoreMeasure measure, int previousKeyFifths, double measureWidth)
    {
        double meterWidth = 0;
        if (measure.TimeSignature is { } meter)
        {
            double digitsWidth = TimeChangeDigitWidth * meter.Numerator.ToString(CultureInfo.InvariantCulture).Length;
            meterWidth = measure.KeyFifths is null
                ? Math.Min(
                    digitsWidth + Math.Clamp((measureWidth / 2) - digitsWidth, TimeChangeMinimumPadding, TimeChangePadding),
                    measureWidth * SignatureChangeMaxMeasureFraction)
                : Math.Min(
                    digitsWidth + TimeChangePaddingAfterKeyChange,
                    measureWidth * TimeChangeMaxMeasureFractionAfterKeyChange);
        }

        if (measure.KeyFifths is not { } newFifths)
        {
            return new SignatureChange([], 0, 0, 0, meterWidth);
        }

        var keyGlyphs = GetKeyChangeGlyphs(previousKeyFifths, newFifths);
        double availableWidth = Math.Min(
            measureWidth * KeyChangeMaxMeasureFraction,
            (measureWidth * SignatureChangeMaxMeasureFraction) - meterWidth);
        // The signs keep half of it at least.
        double margins = Math.Min(KeyChangeLeftMargin + KeyChangeRightGap, availableWidth / 2);
        double spacing = Math.Min(KeySignatureXSpacing, (availableWidth - margins) / Math.Max(1, keyGlyphs.Count));
        return new SignatureChange(
            keyGlyphs,
            margins * KeyChangeLeftMargin / (KeyChangeLeftMargin + KeyChangeRightGap),
            spacing,
            margins + (keyGlyphs.Count * spacing),
            meterWidth);
    }

    /// <summary>
    /// The new signature's glyphs at each visible measure that changes the key (never the window's first measure, whose
    /// key opens the system): naturals cancelling what the old key no longer carries, then the new accidentals.
    /// </summary>
    private static void AddKeyChangeGlyphs(
        ICollection<GrandStaffGlyph> glyphs,
        IReadOnlyDictionary<int, SignatureChange> signatureChanges,
        IReadOnlyDictionary<int, ScoreNotationMeasureLayout> notationMeasureLayouts,
        double trebleLift)
    {
        foreach (var (measureIndex, change) in signatureChanges)
        {
            double signatureX = notationMeasureLayouts[measureIndex].SignatureStartX + change.KeyLeftMargin;
            foreach (var (glyphIndex, (text, isSharp, orderIndex)) in change.KeyGlyphs.Index())
            {
                AddKeySignatureAccidental(
                    glyphs,
                    text,
                    isSharp,
                    orderIndex,
                    signatureX + (glyphIndex * change.KeySpacing),
                    signatureX,
                    trebleLift);
            }
        }
    }

    // (glyph text, whether its position follows the sharps or the flats order, its index in that order)
    private static List<(string Text, bool IsSharp, int OrderIndex)> GetKeyChangeGlyphs(int oldFifths, int newFifths)
    {
        var glyphs = new List<(string, bool, int)>();
        // Moving to more accidentals of the same kind cancels nothing, to fewer cancels the dropped ones, and moving to
        // the other kind (or to C major) cancels them all.
        int firstCancelled = Math.Sign(oldFifths) == Math.Sign(newFifths)
            ? Math.Min(Math.Abs(oldFifths), Math.Abs(newFifths))
            : 0;
        for (int index = firstCancelled; index < Math.Abs(oldFifths); index++)
        {
            glyphs.Add(("♮", oldFifths > 0, index));
        }

        for (int index = 0; index < Math.Abs(newFifths); index++)
        {
            glyphs.Add((newFifths > 0 ? "♯" : "♭", newFifths > 0, index));
        }

        return glyphs;
    }

    private static void AddKeySignatureGlyphs(
        ICollection<GrandStaffGlyph> glyphs,
        int keyFifths,
        double spacing,
        double trebleLift)
    {
        bool isSharp = keyFifths > 0;
        for (int index = 0; index < Math.Abs(keyFifths); index++)
        {
            AddKeySignatureAccidental(
                glyphs,
                isSharp ? "♯" : "♭",
                isSharp,
                index,
                KeySignatureX0 + (index * spacing),
                KeySignatureX0,
                trebleLift);
        }
    }

    /// <summary>Where the signs of a key signature stand, in the order they are added: diatonic steps above the bottom line.</summary>
    internal static IReadOnlyList<int> GetKeySignatureOffsets(Staff staff, bool isSharp) => (staff, isSharp) switch
    {
        (Staff.Treble, true) => trebleSharpOffsets,
        (Staff.Bass, true) => bassSharpOffsets,
        (Staff.Treble, false) => trebleFlatOffsets,
        _ => bassFlatOffsets,
    };

    private static void AddKeySignatureAccidental(
        ICollection<GrandStaffGlyph> glyphs,
        string text,
        bool isSharp,
        int orderIndex,
        double x,
        double signatureX,
        double trebleLift)
    {
        foreach (Staff staff in signatureStaves)
        {
            IReadOnlyList<int> offsets = GetKeySignatureOffsets(staff, isSharp);
            double bottomLineY = staff == Staff.Treble
                ? GrandStaffLayout.TrebleLineYs[0]
                : GrandStaffLayout.BassLineYs[0];
            glyphs.Add(new GrandStaffGlyph(
                text,
                x,
                GrandStaffLayout.SeparateStaffY(
                    bottomLineY + (offsets[orderIndex] * GrandStaffLayout.DiatonicStep),
                    staff,
                    trebleLift),
                GrandStaffGlyphKind.KeySignature,
                GetAccidentalHeight(text, staff),
                SignatureX: signatureX));
        }
    }

    // Two numbers over each other, or one sign on the middle line.
    private static void AddTimeSignatureGlyphs(
        ICollection<GrandStaffGlyph> glyphs,
        TimeSignature timeSignature,
        ScoreTimeSymbol? symbol,
        double x,
        double trebleLift = 0,
        double? roomEndX = null)
    {
        (string Text, int LineIndex)[] signs = symbol switch
        {
            null =>
            [
                (timeSignature.Numerator.ToString(CultureInfo.InvariantCulture), 3),
                (timeSignature.BeatNoteValue.Denominator.ToString(CultureInfo.InvariantCulture), 1),
            ],
            ScoreTimeSymbol.Common => [("𝄴", 2)],
            ScoreTimeSymbol.Cut => [("𝄵", 2)],
            _ => throw new ArgumentOutOfRangeException(nameof(symbol), symbol, null),
        };
        foreach (Staff staff in signatureStaves)
        {
            var staffLines = staff == Staff.Treble ? GrandStaffLayout.TrebleLineYs : GrandStaffLayout.BassLineYs;
            foreach (var (text, lineIndex) in signs)
            {
                glyphs.Add(new GrandStaffGlyph(
                    text,
                    x,
                    GrandStaffLayout.SeparateStaffY(staffLines[lineIndex], staff, trebleLift),
                    GrandStaffGlyphKind.TimeSignature,
                    TimeSignatureHeightInStaffSpaces * GrandStaffLayout.GrandStaffVerticalScale * (staffLines[1] - staffLines[0]),
                    RoomEndX: roomEndX));
            }
        }
    }

    /// <summary>
    /// Places the rows of the live staff on their canvases with one fit for all of them
    /// (<see cref="GrandStaffVerticalFit.CreateForLiveRows"/>). Fixed staff height reserves the input range across all
    /// keyboard octaves and visible notation changes.
    /// </summary>
    internal static GrandStaffScene[] FitLiveRows(IReadOnlyList<GrandStaffScene> rows, bool fixedStaffHeight = false)
    {
        GrandStaffVerticalFit fit = GrandStaffVerticalFit.CreateForLiveRows(rows, fixedStaffHeight);
        return rows.Select(scene => scene.LiveParts is not null
            ? LiveGrandStaffMeasureCache.FitMeasure(scene, fit, FitLiveRow)
            : FitLiveScene(scene, fit)).ToArray();
    }

    private static GrandStaffScene FitLiveRow(GrandStaffScene scene, GrandStaffVerticalFit fit)
    {
        LiveGrandStaffRowParts parts = scene.LiveParts!;
        return new LiveGrandStaffRowParts(FitLiveScene(parts.Base, fit),
            parts.Measures.Select(measure => LiveGrandStaffMeasureCache.FitMeasure(measure, fit, FitLiveScene)).ToArray()).Compose();
    }

    private static GrandStaffScene FitLiveScene(GrandStaffScene scene, GrandStaffVerticalFit fit) =>
        new GrandStaffScene(
            scene.Lines.Select(line => line with { Y0 = fit.Map(line.Y0), Y1 = fit.Map(line.Y1) }).ToArray(),
            scene.Glyphs.Select(glyph => glyph with
                {
                    Y = fit.Map(glyph.Y),
                    Height = glyph.Height * fit.Scale,
                }).ToArray(),
            scene.Notes.Select(note => note with
                {
                    Y = fit.Map(note.Y),
                    StemEndY = note.StemEndY.HasValue ? fit.Map(note.StemEndY.Value) : null,
                    LabelY = note.LabelY.HasValue ? fit.Map(note.LabelY.Value) : null,
                }).ToArray(),
            scene.ShouldClipNotesAtClefs)
            {
                Beams = scene.Beams.Select(beam => beam with { Y0 = fit.Map(beam.Y0), Y1 = fit.Map(beam.Y1) }).ToArray(),
                Ties = scene.Ties.Select(tie => tie with { Y0 = fit.Map(tie.Y0), Y1 = fit.Map(tie.Y1) }).ToArray(),
                Bands = scene.Bands.Select(band => band with { Y0 = fit.Map(band.Y0), Y1 = fit.Map(band.Y1) }).ToArray(),
                Slurs = scene.Slurs.Select(slur => slur with { Y0 = fit.Map(slur.Y0), Y1 = fit.Map(slur.Y1) }).ToArray(),
                ArpeggioMarks = scene.ArpeggioMarks
                    .Select(mark => mark with { Y0 = fit.Map(mark.Y0), Y1 = fit.Map(mark.Y1) })
                    .ToArray(),
                HeadShifts = scene.HeadShifts,
                VerticalFitScale = fit.Scale,
            };

    private static NoteValue GetNearestLiveNoteValue(TimeSpan duration, long[] durationTicks)
    {
        int nearest = 0;
        long closest = Math.Abs(durationTicks[0] - duration.Ticks);
        for (int index = 1; index < durationTicks.Length; index++)
        {
            long distance = Math.Abs(durationTicks[index] - duration.Ticks);
            if (distance < closest)
            {
                nearest = index;
                closest = distance;
            }
        }

        return supportedLiveNoteValues[nearest];
    }

    internal static string GetAccidentalGlyph(int alter) => alter switch
    {
        -2 => "𝄫",
        -1 => "♭",
        1 => "♯",
        2 => "𝄪",
        _ => string.Empty,
    };

    /// <summary>
    /// How tall a mark over or under a note is, in staff spaces: the outlines that canvas.js draws
    /// (wwwroot/js/grand-staff-marks.js).
    /// </summary>
    internal static double GetMarkHeight(string mark) => mark switch
    {
        "●" => GrandStaffLayout.StaccatoHeightInStaffSpaces,
        "–" => 0.14,
        ">" or "▾" => 0.92,
        "^" => 1.3,
        "𝄒" => 1.06,
        "𝄓" => 2.03,
        "tr" => 1.54,
        "𝆗" or "𝆘" => 1.19,
        "𝆜𝆠𝆝" => 1.69,
        "𝆜𝆝" => 1,
        "𝆜𝆜𝆝" => 1.01,
        "𝄐" or "𝄑" => GrandStaffLayout.FermataHeightInStaffSpaces,
        _ => throw new ArgumentOutOfRangeException(nameof(mark), mark, message: null),
    };

    /// <summary>How far a rest's ink reaches above and below its place, in staff spaces (see <see cref="GetMarkHeight"/>).</summary>
    internal static (double Above, double Below) GetRestInk(string rest) => rest switch
    {
        "𝄻" => (0.25, 0.33),
        "𝄼" => (0.26, 0.25),
        "𝄽" => (1.55, 1.44),
        "𝄾" => (0.86, 0.99),
        "𝄿" => (0.86, 2.04),
        "𝅀" => (1.87, 2.02),
        "𝅁" => (1.86, 3.04),
        "𝅂" => (2.87, 3.05),
        _ => throw new ArgumentOutOfRangeException(nameof(rest), rest, message: null),
    };

    private static string GetArticulationGlyph(ScoreArticulation articulation) => articulation switch
    {
        ScoreArticulation.Staccato => "●",
        ScoreArticulation.Tenuto => "–",
        ScoreArticulation.Accent => ">",
        ScoreArticulation.Staccatissimo => "▾",
        ScoreArticulation.StrongAccent => "^",
        ScoreArticulation.BreathMark => "𝄒",
        ScoreArticulation.Caesura => "𝄓",
        _ => throw new ArgumentOutOfRangeException(nameof(articulation), articulation, message: null),
    };

    private static string GetOrnamentGlyph(ScoreOrnament ornament) => ornament switch
    {
        ScoreOrnament.TrillMark => "tr",
        ScoreOrnament.Turn => "𝆗",
        ScoreOrnament.InvertedTurn => "𝆘",
        // Unicode has the strokes these are written with, not the signs: waves, and a line through a mordent's.
        ScoreOrnament.Mordent => "𝆜𝆠𝆝",
        ScoreOrnament.InvertedMordent => "𝆜𝆝",
        ScoreOrnament.Shake => "𝆜𝆜𝆝",
        _ => throw new ArgumentOutOfRangeException(nameof(ornament), ornament, message: null),
    };

    /// <summary>The individual values set in a flags enum, lowest first; none when it is null.</summary>
    private static IEnumerable<TFlags> GetSetFlags<TFlags>(TFlags? flags)
        where TFlags : struct, Enum =>
        flags is { } value
            ? Enum.GetValues<TFlags>().Where(flag => value.HasFlag(flag))
            : [];

    internal static string GetAccidentalGlyph(ScoreAccidental accidental) => accidental switch
    {
        ScoreAccidental.Natural => "♮",
        ScoreAccidental.Sharp => "♯",
        ScoreAccidental.Flat => "♭",
        ScoreAccidental.DoubleSharp => "𝄪",
        ScoreAccidental.SharpSharp => "♯♯",
        ScoreAccidental.DoubleFlat => "𝄫",
        _ => throw new ArgumentOutOfRangeException(nameof(accidental), accidental, message: null),
    };

    /// <summary>How far a clef's ink reaches above and below the line it names, in staff spaces (see <see cref="GetAccidentalInk"/>).</summary>
    internal static (double Above, double Below) GetClefInk(string clef) => clef == "𝄞" ? (4.68, 2.76) : (1, 2.344);

    /// <summary>
    /// How far an accidental's ink reaches above and below its note's line or space, and how wide it is, in staff spaces: the
    /// outlines that canvas.js draws (wwwroot/js/grand-staff-signs.js).
    /// </summary>
    internal static (double Above, double Below, double Width) GetAccidentalInk(string accidental) => accidental switch
    {
        "♯" => (1.376, 1.356, 0.952),
        "♯♯" => (1.376, 1.356, 2.044),
        "♭" => (1.732, 0.632, 0.84),
        "♮" => (1.524, 1.5, 0.66),
        "𝄪" => (0.516, 0.488, 1.008),
        "𝄫" => (1.732, 0.632, 1.74),
        _ => throw new ArgumentOutOfRangeException(nameof(accidental), accidental, message: null),
    };

    private static double GetAccidentalHeight(string accidental, Staff staff)
    {
        var (above, below, _) = GetAccidentalInk(accidental);
        return (above + below) * GrandStaffLayout.GetRenderedStaffSpace(staff);
    }

    /// <summary>The glyph drawn left of a note, or <see langword="null"/> for none: the score's own accidental if it states
    /// one, else the one the pitch needs against the key signature.</summary>
    private static string? GetNoteAccidentalGlyph(ScoreNote note, int keyFifths) =>
        note.Accidental is { } accidental
            ? GetAccidentalGlyph(accidental)
            : GetScoreAccidentalGlyph(note.Pitch, keyFifths);

    internal static string? GetScoreAccidentalGlyph(Pitch pitch, int keyFifths)
    {
        var keyLetters = keyFifths >= 0 ? sharpKeyLetters : flatKeyLetters;
        int keyLetterIndex = Array.IndexOf(keyLetters, pitch.Letter);
        int expectedAlter = keyLetterIndex >= 0 && keyLetterIndex < Math.Abs(keyFifths)
            ? Math.Sign(keyFifths)
            : 0;
        if (pitch.Alter == expectedAlter)
        {
            return null;
        }

        return pitch.Alter == 0 ? "♮" : GetAccidentalGlyph(pitch.Alter);
    }

}
