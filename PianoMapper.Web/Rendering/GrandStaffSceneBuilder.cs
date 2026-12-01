using System.Globalization;
using System.Text;
using PianoMapper.Rendering;
using PianoMapper.Music;
using PianoMapper.Practice;
// One stem of a beam: a single note, or all the notes of a chord (which share it), as BuildChordGroups groups them. Its
// first note carries its beams: MusicXML writes a chord's beams there only, Audiveris repeats them on the other notes.
using BeamStem = System.Collections.Generic.IReadOnlyList<(
    PianoMapper.Music.ScoreNote Note,
    PianoMapper.Rendering.ScoreNoteLayout Layout)>;

namespace PianoMapper.Web.Rendering;

internal static class GrandStaffSceneBuilder
{
    private const double StaffX0 = -0.92;
    private const double StaffX1 = 0.96;
    private const double EndingBarlineGap = 0.012;
    private const double ClefX = -0.87;
    private const double KeySignatureX0 = -0.78;
    private const double KeySignatureXSpacing = 0.025;
    private const double TimeSignatureGapAfterKeySignature = 0.08;
    // A key change inside the system: its first glyph sits this far right of the barline, and the notes start this much
    // after its last one. A change is capped at this fraction of a measure's width (glyph spacing shrinks to fit), so a
    // seven-accidental change with naturals cannot leave a measure no room for its notes.
    private const double KeyChangeLeftMargin = 0.012;
    private const double KeyChangeRightGap = 0.02;
    private const double KeyChangeMaxMeasureFraction = 0.45;
    private const double TimeSignatureX = -0.59;
    private const double MeasureEdgeNoteClearance = 0.02;
    // Extra room after the barline for a measure whose first onset prints an accidental: the glyph sits about
    // AccidentalHorizontalOffset left of its notehead and is itself roughly 0.018 wide, so with only
    // MeasureEdgeNoteClearance it was drawn on top of the barline. Measured the same way as the offset below.
    private const double LeadingAccidentalClearance = 0.015;
    // The least a note that prints an accidental may sit right of the note before it, in scene-X units: that note's stem
    // stands half a notehead (4.5 px) right of its centre, and this note's accidental ink starts AccidentalHorizontalOffset
    // plus its own left reach (3.3 px) left of its notehead, so with 1 px of air the two need 17.2 px between them. Measured
    // on a real 916 x 240 canvas (440 px per scene-X unit), the same way as the offsets above.
    private const double MinimumGapBeforeAccidentalNote = 0.045;
    // The least a note may sit right of a dotted one on its staff whose dot it could meet (see EnsureRoom), in scene-X units:
    // their two half heads (9 px), the smallest dot that is drawn (2 px) and 1 px of air. Measured on a real 916 x 240 canvas
    // (440 px per scene-X unit), like the one above. Rows of six measures or fewer leave more than this by themselves.
    private const double MinimumGapAfterDottedNote = 0.027;
    // How much further left a stem-down note's accidental sits than a stem-up note's: a down stem stands on the left of its
    // head, right where the accidental goes, and at AccidentalHorizontalOffset alone a sharp's ink overlapped that stem by
    // about 1 px and a flat's touched it (measured on a real 916 x 240 canvas, 440 px per scene-X unit). 0.005 (2.2 px)
    // leaves at least 1.2 px of air for a sharp and more for a flat. MinimumGapBeforeAccidentalNote above includes it, since
    // the spacing does not know which way a note's stem will point.
    private const double StemDownAccidentalExtraOffset = 0.005;
    private const double OpeningBarlineLead = MeasureEdgeNoteClearance;
    // What a note beside a repeat sign keeps from it (0.8 staff space), and what it draws right of its own centre: half its
    // head, and past that its dot, or the flag of an up stem. Measured on a real 928 x 240 canvas (446 px per scene-X unit).
    private const double RepeatSignNoteGap = 0.0135;
    private const double NoteheadHalfWidth = 0.0101;
    private const double DotReachPastNotehead = 0.0157;
    private const double FlagReachPastNotehead = 0.0117;
    // The most of a measure's note area that a repeat sign at its start, and one at its end, may take. In a row of twelve
    // they would take more, and their neighbours then stand closer to them instead of on top of each other. The start gets
    // more of it, because a new signature there leaves little area and still has to clear the sign.
    private const double RepeatSignMaxStartFraction = 1.0 / 2;
    private const double RepeatSignMaxEndFraction = 1.0 / 3;
    // What room an accidental or a dot keeps does not shrink with the note area, so the other gaps shrink more than it. If
    // that leaves one of them less than this share of an even shrink, the whole measure shrinks evenly instead: in a row of
    // twelve the notes of such a measure would otherwise end up on one X.
    private const double UnevenShrinkMinimumShare = 0.75;
    // Extra room right of the opening barline for a row whose first note finishes a tie from the previous row, so the
    // half tie that arrives from the barline has room to be seen: beside the heads of a chord it stops 6 px short of the
    // notehead centre, and with only OpeningBarlineLead (8.8 px) it was about 2.8 px long, and with the note on the row's
    // left edge no length at all. 0.02 more (8.8 px) makes it about 11.6 px, and one over or under a single notehead about
    // 16 px. Measured on a real 916 x 240 canvas, 440 px per scene-X unit.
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
    // Re-tune only by measuring a real render again, not by recomputing from Y or from a formula.
    private const double ChordNoteheadDisplacement = 0.016;
    // How much of the gap to the neighbouring stem a partial secondary beam may take. Its length is canvas.js's
    // beamHookLengthInStaffSpaces (scene X and staff spaces do not scale alike on a responsive canvas), but sixteenths in
    // a row of five measures are closer than that, and a hook that reaches the next stem reads as that note's beam too.
    private const double BeamHookMaximumGapFraction = 0.5;
    // Minimum visual gap a displaced chord notehead must keep from its nearest same-staff
    // neighbor — see the clamp in ApplyChordLayout.
    private const double MinimumOnsetClearance = ChordNoteheadDisplacement * 0.15;
    // At most this fraction of a measure's total width may be spent on extra chord/accidental
    // spacing, combined across every dense onset in that measure — see BuildNotationSpacingAnchors.
    private const double MaxMeasureSpacingBudgetFraction = 0.2;
    // How far left of the notehead an accidental glyph's center sits, in scene-X units — tuned by
    // rendering a real accidental next to a real notehead and measuring the pixel gap, the same
    // way as ChordNoteheadDisplacement above. Do NOT derive this from a Y-axis quantity: it must
    // shrink to match AccidentalHeightInStaffSpaces below whenever that height changes, since a
    // taller glyph renders wider too.
    private const double AccidentalHorizontalOffset = 0.019;
    // Slightly larger than the key signature's own accidental glyphs
    // (KeySignatureHeightInStaffSpaces) so an inline accidental reads clearly next to its notehead.
    private const double AccidentalHeightInStaffSpaces = 2.6;
    // Smaller than a printed accidental: articulation/ornament marks (a dot, dash, wedge, "tr")
    // read clearly at a more modest size than an accidental glyph needs to stay legible.
    private const double NotationMarkHeightInStaffSpaces = 1.2;
    // How far apart (in staff spaces) several marks over one note stack: a mark's height plus a little air.
    private const double MarkStackStepInStaffSpaces = 1.4;

    /// <summary>A quarter rest is about three staff spaces tall, centered on the middle line.</summary>
    private const double RestHeightInStaffSpaces = 3.0;

    /// <summary>An eighth rest is about two staff spaces tall, centered on the middle line.</summary>
    private const double EighthRestHeightInStaffSpaces = 2.0;

    private const int RestStaffLineIndex = 2;
    // How far left of the leftmost chord notehead an arpeggio mark sits — tuned the same way as
    // AccidentalHorizontalOffset, but a little wider since the mark itself has visual width (a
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
    // A slur arcs over its end notes by a cubic Bezier whose control points sit at most canvas.js's
    // slurMaximumHeightInStaffSpaces (1.6) from the chord between them, so the arc's highest point is 0.75 of that, plus
    // half its 0.12 staff space stroke.
    internal const double SlurMaximumApexInStaffSpaces = (0.75 * 1.6) + 0.06;
    private const double OctaveShiftClearanceInStaffSpaces = 2.25;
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
    private const double FingeringCharacterHalfWidth = 0.0093;
    private const double ViewY0 = -0.9;
    private const double ViewY1 = 0.9;
    // A scene's own scale: the staff size of an unfitted score or exercise row. Fitting to the selected octave may only
    // shrink a scene below it, never enlarge it, so the live staff matches those rows when its content leaves room.
    private const double MaximumFitScale = 1;
    private const int TrebleClefHeightInStaffSpaces = 7;
    private const int BassClefHeightInStaffSpaces = 3;
    private const int KeySignatureHeightInStaffSpaces = 2;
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
        IReadOnlyDictionary<ScoreNote, ReviewMark>? reviewMarks = null) =>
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
                reviewMarks),
            score,
            firstVisibleMeasure,
            cursorBeats,
            performedNotes,
            performedNoteBeats,
            showNoteLabels,
            visibleMeasureCount,
            drawTies);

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
        IReadOnlyDictionary<ScoreNote, ReviewMark>? reviewMarks = null)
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
        bool scoreUsesBothStaves = score.Measures.Any(measure => measure.Notes.Any(note => note.Staff == Staff.Treble)) &&
            score.Measures.Any(measure => measure.Notes.Any(note => note.Staff == Staff.Bass));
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
        for (int measureIndex = clampedMeasure; measureIndex < lastMeasureIndexExclusive; measureIndex++)
        {
            ScoreMeasure measure = score.Measures[measureIndex];
            HashSet<int> trebleChordNotes = GetTrebleChordNotesCrossingMiddleC(measure);
            bool hasBassRegisterNote = measure.Notes.Any(candidate =>
                candidate.Staff == Staff.Bass &&
                GrandStaffLayout.GetLivePosition(GrandStaffLayout.GetNotatedPitch(candidate)).Staff == Staff.Bass);
            bool isGrandStaffChordOnlyMeasure = measure.Notes.Count > 1 &&
                measure.Notes.Any(candidate => candidate.Staff == Staff.Treble) &&
                measure.Notes.Any(candidate => candidate.Staff == Staff.Bass) &&
                measure.Notes.Skip(1).All(candidate => candidate.BeatOffset == measure.Notes[0].BeatOffset);
            var measureNotes = new List<(ScoreNote Note, ScoreNoteLayout Layout)>(measure.Notes.Count);
            for (int noteIndex = 0; noteIndex < measure.Notes.Count; noteIndex++)
            {
                ScoreNote note = measure.Notes[noteIndex];
                Staff notationStaff = trebleChordNotes.Contains(noteIndex)
                    ? Staff.Treble
                    : !scoreUsesBothStaves && note.SoundingOctavesAboveNotated == 0
                        ? note.Staff
                        : note.Staff == Staff.Bass && (hasBassRegisterNote || isGrandStaffChordOnlyMeasure)
                            ? Staff.Bass
                            : GrandStaffLayout.GetLivePosition(GrandStaffLayout.GetNotatedPitch(note)).Staff;
                ScoreNote notationNote = note with { Staff = notationStaff };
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

            ScoreNotationMeasureLayout measureLayout = CreateNotationMeasureLayout(
                score,
                measure,
                measureIndex,
                score.TimeSignature,
                keyFifthsByMeasure[measureIndex],
                GetKeyChangeWidth(
                    measure,
                    keyFifthsByMeasure[Math.Max(0, measureIndex - 1)],
                    measureIndex,
                    clampedMeasure,
                    visibleMeasureCount),
                clampedMeasure,
                reserveArrivingTieRoom,
                StartsWithAHeadLeftOfItsStem(measureNotes),
                measureNotes,
                drawRests,
                visibleMeasureCount);
            notationMeasureLayouts.Add(measureIndex, measureLayout);
            visibleNotes.AddRange(measureNotes.Select(item =>
                (item.Note, item.Layout with { X = MapScoreNotationBeatToX(measureLayout, item.Note.BeatOffset) })));
        }

        var glyphs = CreateClefGlyphs();
        AddScoreSignatures(glyphs, score, keyFifthsByMeasure, clampedMeasure);
        AddKeyChangeGlyphs(
            glyphs,
            score,
            keyFifthsByMeasure,
            notationMeasureLayouts,
            clampedMeasure,
            lastMeasureIndexExclusive,
            visibleMeasureCount);
        if (drawRests)
        {
            AddRestGlyphs(
                glyphs,
                score,
                notationMeasureLayouts,
                clampedMeasure,
                lastMeasureIndexExclusive);
        }

        // Score pitch determines notation placement for unanchored bass-hand notes. A bass-register
        // note or isolated grand-staff chord anchors the explicit bass staff assignment. The source
        // hand still controls R/L fingerings independently of notation placement.
        var beamOverrides = new Dictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)>();
        IReadOnlyList<GrandStaffBeam> beams = BuildBeams(visibleNotes, beamOverrides, glyphs);
        var chordOverrides = new Dictionary<ScoreNote, ChordNoteOverride>();
        ApplyChordLayout(visibleNotes, chordOverrides, beamOverrides);
        Dictionary<ScoreNote, DotPlacement> dots = PlaceDots(
            score,
            visibleNotes,
            chordOverrides,
            keyFifthsByMeasure,
            notationMeasureLayouts,
            drawRests);
        IReadOnlyList<ScoreTie> ties = drawTies
            ? BuildScoreTies(score, visibleNotes, beamOverrides, chordOverrides)
            : [];
        int[] labelRowIndexes = GrandStaffLayout.GetLabelRowIndexes(visibleNotes);
        double trebleNotationBottomY = IncludeDownwardOctaveShiftInNotationBottom(
            Staff.Treble,
            visibleNotes,
            IncludeDownwardTiesInNotationBottom(
                Staff.Treble,
                ties,
                GrandStaffLayout.GetNotationBottomY(Staff.Treble, visibleNotes, beamOverrides)));
        // Guards the treble staff's note-name rows from running into the bass staff below when several simultaneous
        // notes stack their names — see GetAnnotationRows's floorY parameter doc comment. Margin reuses
        // LabelRowSeparation (not the smaller AnnotationNotationGap/AnnotationBandPadding) because it's the constant
        // already calibrated to keep a rendered text row legible at the minimum canvas height (see its own doc
        // comment) — the smaller gap constants proved too thin to actually engage the clamp for realistic content.
        double trebleAnnotationFloorY = GrandStaffLayout.SeparateStaffY(GrandStaffLayout.BassLineYs[^1], Staff.Bass)
            + GrandStaffLayout.LabelRowSeparation;
        AnnotationRows trebleAnnotationRows = GrandStaffLayout.GetAnnotationRows(
            trebleNotationBottomY,
            showNoteLabels ? GrandStaffLayout.GetLabelRowCount(Staff.Treble, visibleNotes, labelRowIndexes) : 0,
            trebleAnnotationFloorY);
        double bassNotationBottomY = IncludeDownwardOctaveShiftInNotationBottom(
            Staff.Bass,
            visibleNotes,
            IncludeDownwardTiesInNotationBottom(
                Staff.Bass,
                ties,
                GrandStaffLayout.GetNotationBottomY(Staff.Bass, visibleNotes, beamOverrides)));
        AnnotationRows bassAnnotationRows = GrandStaffLayout.GetAnnotationRows(
            bassNotationBottomY,
            showNoteLabels ? GrandStaffLayout.GetLabelRowCount(Staff.Bass, visibleNotes, labelRowIndexes) : 0);

        ScoreEndingBracket[] endingBrackets =
        [
            .. ScoreEndingBracket.Find(score).Where(bracket =>
                bracket.FirstMeasure < lastMeasureIndexExclusive && bracket.LastMeasure >= clampedMeasure),
        ];
        // Fingering goes in a row above each staff, not in the name strips below: in each measure the lane starts above
        // everything that staff draws upward there, so it is a hard boundary for that staff's own notation.
        Dictionary<int, double> trebleNotationTopYByMeasure = showFingerings || endingBrackets.Length > 0
            ? GetNotationTopYByMeasure(Staff.Treble, visibleNotes, beamOverrides, keyFifthsByMeasure, ties)
            : [];
        Dictionary<int, double> bassNotationTopYByMeasure = showFingerings
            ? GetNotationTopYByMeasure(Staff.Bass, visibleNotes, beamOverrides, keyFifthsByMeasure, ties)
            : [];
        double GetFingeringLaneY(Staff staff, int measureIndex) =>
            (staff == Staff.Treble ? trebleNotationTopYByMeasure : bassNotationTopYByMeasure)[measureIndex] +
                GrandStaffLayout.FingeringRowClearance;
        string?[] fingeringLabels = BuildFingeringLabels(visibleNotes, showFingerings);

        // A simultaneous label stack this compressed (e.g. a 3-note chord) no longer has room for full-size,
        // legibly separated rows, and here the label font itself shrinks by the same ratio the row spacing
        // compressed by. Row spacing and font size shrinking together preserves the row-gap-to-text-height
        // ratio a normal (uncompressed) row already has, so rows stay just as visually separated — smaller, but
        // not more cramped relative to their own size. Mild compression (e.g. two simultaneous notes) leaves
        // both alone, same full-size rendering as before this fix.
        bool isTrebleLabelStackSevere = IsLabelStackSevere(trebleAnnotationRows);
        bool isBassLabelStackSevere = IsLabelStackSevere(bassAnnotationRows);

        var lines = CreateStaffLines();
        var renderedNotes = new List<GrandStaffNote>();
        // A review mark is drawn once around the heads that share it: the notes of one prompt on one staff (a chord, or
        // one hand of a hands-together prompt). Numbering them here keeps the canvas from having to guess staves.
        var reviewMarkGroups = new Dictionary<(Staff Staff, double OnsetBeats), int>();

        var (barlineY0, barlineY1) = GetCursorLineYBounds();
        IReadOnlyList<float> barlineXs = GrandStaffLayout.GetScoreBarlineXs(score, clampedMeasure, visibleMeasureCount);
        double GetBarlineX(int boundary) => boundary == 0 && clampedMeasure < score.Measures.Count
            ? barlineXs[boundary] - OpeningBarlineLead
            : barlineXs[boundary];
        for (int boundary = 0; boundary < barlineXs.Count; boundary++)
        {
            double barlineX = GetBarlineX(boundary);
            if (GrandStaffBarlineSigns.GetRepeatSign(
                score, clampedMeasure + boundary, clampedMeasure, lastMeasureIndexExclusive) is { } repeatSign)
            {
                lines.Add(new GrandStaffLine(barlineX, barlineY0, barlineX, barlineY1, repeatSign));
                continue;
            }

            bool isEndingBarline = boundary == barlineXs.Count - 1 && lastMeasureIndexExclusive == score.Measures.Count;
            if (isEndingBarline)
            {
                lines.Add(new GrandStaffLine(
                    barlineX - EndingBarlineGap,
                    barlineY0,
                    barlineX - EndingBarlineGap,
                    barlineY1,
                    GrandStaffLineKind.Barline));
            }

            lines.Add(new GrandStaffLine(
                barlineX,
                barlineY0,
                barlineX,
                barlineY1,
                isEndingBarline ? GrandStaffLineKind.FinalBarline : GrandStaffLineKind.Barline));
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
            double noteY = GrandStaffLayout.SeparateStaffY(layout.Position.Y, layout.Position.Staff);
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
            int labelRowIndex = labelRowIndexes[visibleNoteIndex];
            bool hasStem = !suppressChordStem && layout.HasStem;
            StemDirection stemDirection = GetDrawnStemDirection(note, layout, beamOverrides, chordOverrides);
            double? renderedStemEndY = isBeamed
                ? beamOverride.StemEndY
                : GrandStaffLayout.GetImportedStemEndY(note, layout.Position.Staff);
            renderedNotes.Add(new GrandStaffNote(
                note.Pitch.ToString(),
                layout.X,
                noteY,
                DurationSeconds: 0,
                IsActive: expectedNotes?.Contains(note) == true,
                IsFilled: layout.HeadStyle == NoteHeadStyle.Filled,
                HasStem: hasStem,
                stemDirection,
                layout.HasDot,
                FlagCount: suppressChordStem ? 0 : (isBeamed ? layout.FlagCount - beamOverride.BeamCount : layout.FlagCount),
                verdict,
                StemEndY: renderedStemEndY,
                LabelY: showNoteLabels && annotationRows.LabelY is { } labelY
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
                // One label per set of notes sounding together on a staff, carried by its highest note (see
                // BuildFingeringLabels); the lane above the note's staff holds it in a single row.
                Fingering: fingeringLabels[visibleNoteIndex],
                FingeringY: fingeringLabels[visibleNoteIndex] is null
                    ? null
                    : GetFingeringLaneY(layout.Position.Staff, note.MeasureIndex),
                Address: visibleNoteAddresses[visibleNoteIndex],
                ReviewMark: reviewMark,
                ReviewMarkGroup: reviewMarkGroup,
                DotAnchorX: layout.HasDot ? dots[note].AnchorX : null,
                DotOffsetInHalfSpaces: layout.HasDot ? dots[note].OffsetInHalfSpaces : 0,
                DotLimitX: layout.HasDot ? dots[note].LimitX : null));
            lines.AddRange(layout.Position.LedgerLineYs.Select(
                y => new GrandStaffLine(
                    layout.X - LedgerLineHalfWidth,
                    GrandStaffLayout.SeparateStaffY(y, layout.Position.Staff),
                    layout.X + LedgerLineHalfWidth,
                    GrandStaffLayout.SeparateStaffY(y, layout.Position.Staff),
                    GrandStaffLineKind.Ledger)));
            string? accidentalGlyph = GetNoteAccidentalGlyph(note, keyFifthsByMeasure[note.MeasureIndex]);
            if (accidentalGlyph is not null)
            {
                noteAccidentalGlyphIndexes[visibleNoteIndex] = glyphs.Count;
                glyphs.Add(new GrandStaffGlyph(
                    accidentalGlyph,
                    layout.X - AccidentalHorizontalOffset - (hasStem && stemDirection == StemDirection.Down
                        ? StemDownAccidentalExtraOffset
                        : 0),
                    noteY,
                    GrandStaffGlyphKind.Accidental,
                    AccidentalHeightInStaffSpaces * GrandStaffLayout.GetRenderedStaffSpace(layout.Position.Staff),
                    IsActive: expectedNotes?.Contains(note) == true,
                    Verdict: verdict));
            }

            if (note.Fermata is { } fermata)
            {
                glyphs.Add(new GrandStaffGlyph(
                    fermata == ScoreFermata.Upright ? "𝄐" : "𝄑",
                    layout.X,
                    GrandStaffLayout.GetFermataY(fermata, noteY, layout, renderedStemEndY),
                    GrandStaffGlyphKind.Fermata,
                    GrandStaffLayout.FermataHeightInStaffSpaces
                        * GrandStaffLayout.GetRenderedStaffSpace(layout.Position.Staff)));
            }

            // Staccato belongs near the notehead; other marks stack above the staff and stem.
            double pointGlyphY = GetPointGlyphY(note, noteY, layout, renderedStemEndY, stemDirection);
            double renderedStaffSpace = GrandStaffLayout.GetRenderedStaffSpace(layout.Position.Staff);
            int stackedMarkCount = 0;
            double NextPointGlyphY() => pointGlyphY + (stackedMarkCount++ * MarkStackStepInStaffSpaces * renderedStaffSpace);
            foreach (var articulation in GetSetFlags(note.Articulation))
            {
                bool isStaccato = articulation == ScoreArticulation.Staccato;
                glyphs.Add(new GrandStaffGlyph(
                    GetArticulationGlyph(articulation),
                    layout.X,
                    isStaccato ? GrandStaffLayout.GetStaccatoY(noteY, layout.Position.Staff, stemDirection) : NextPointGlyphY(),
                    GrandStaffGlyphKind.Articulation,
                    (isStaccato ? GrandStaffLayout.StaccatoHeightInStaffSpaces : NotationMarkHeightInStaffSpaces) * renderedStaffSpace));
            }

            foreach (var ornament in GetSetFlags(note.Ornament))
            {
                glyphs.Add(new GrandStaffGlyph(
                    GetOrnamentGlyph(ornament),
                    layout.X,
                    NextPointGlyphY(),
                    GrandStaffGlyphKind.Ornament,
                    NotationMarkHeightInStaffSpaces * renderedStaffSpace));
            }

            if (note.AccidentalMark is { } accidentalMark)
            {
                glyphs.Add(new GrandStaffGlyph(
                    GetAccidentalGlyph(accidentalMark),
                    layout.X,
                    NextPointGlyphY(),
                    GrandStaffGlyphKind.AccidentalMark,
                    AccidentalHeightInStaffSpaces * renderedStaffSpace));
            }
        }

        IReadOnlyList<GrandStaffBand> bands = BuildAnnotationBands(
            trebleAnnotationRows,
            bassAnnotationRows);
        IReadOnlyList<GrandStaffSlur> slurs = BuildSlurs(visibleNotes, renderedNotes);
        IReadOnlyList<GrandStaffArpeggioMark> arpeggioMarks = BuildArpeggioMarks(visibleNotes, renderedNotes);
        lines.AddRange(BuildGlissandoLines(visibleNotes, renderedNotes));
        AddOctaveShiftMarks(visibleNotes, renderedNotes, lines, glyphs);
        IReadOnlyList<GrandStaffEndingBracket> endingBracketParts = endingBrackets.Length == 0
            ? []
            : BuildEndingBrackets(
                endingBrackets,
                clampedMeasure,
                lastMeasureIndexExclusive,
                GetBarlineX,
                trebleNotationTopYByMeasure,
                renderedNotes);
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
            slurs,
            arpeggioMarks,
            [.. ties.Select(tie => tie.Tie)],
            endingBracketParts,
            timing,
            notationMeasureLayouts,
            GrandStaffVerticalFit.Identity));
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

    private static double GetPointGlyphY(
        ScoreNote note, double noteY, ScoreNoteLayout layout, double? stemEndY, StemDirection stemDirection)
    {
        double pointGlyphY = GrandStaffLayout.GetPointGlyphY(noteY, layout, stemEndY);
        if (stemDirection == StemDirection.Down && note.Articulation is { } articulation &&
            articulation.HasFlag(ScoreArticulation.Staccato))
        {
            double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(layout.Position.Staff);
            bool hasOtherMark = GetSetFlags(note.Articulation).Any(mark => mark != ScoreArticulation.Staccato) ||
                GetSetFlags(note.Ornament).Any();
            double firstMarkHeight = hasOtherMark ? NotationMarkHeightInStaffSpaces : AccidentalHeightInStaffSpaces;
            double clearance = (GrandStaffLayout.StaccatoHeightInStaffSpaces + firstMarkHeight) / 2 + 0.15;
            double dotY = GrandStaffLayout.GetStaccatoY(noteY, layout.Position.Staff, stemDirection);
            pointGlyphY = Math.Max(pointGlyphY, dotY + clearance * staffSpace);
        }

        return pointGlyphY;
    }

    /// <summary>A score's tie, with the staff it is on and the visible measures it spans, for the rows that must clear it.</summary>
    private readonly record struct ScoreTie(GrandStaffTie Tie, Staff Staff, int FirstMeasure, int LastMeasure);

    /// <summary>
    /// The ties of a score's visible notes. A tie joins a note to its continuation
    /// (<see cref="ScoreDerivation.FindTieContinuation"/>). When the continuation is outside the visible measures, the tie is
    /// a half tie running to the right edge; a continuation whose first note is outside the window gets a half tie from the
    /// left edge, which is the way the live view draws a tie that leaves its window.
    /// </summary>
    private static List<ScoreTie> BuildScoreTies(
        Score score,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        IReadOnlyDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        IReadOnlyDictionary<ScoreNote, ChordNoteOverride> chordOverrides)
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
                    : GetStemEndY(note, layout, stemDirection);
            noteheads[index] = new GrandStaffTieNotehead(
                layout.X + (float)chordOverride.XOffset,
                GrandStaffLayout.SeparateStaffY(layout.Position.Y, layout.Position.Staff),
                layout.X,
                layout.Position.Staff,
                stemDirection,
                stemEndY);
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
                GrandStaffTiePlacement.Create(start, end, GrandStaffLayout.ScoreX1, isActive: false, noteheads),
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
                            GrandStaffLayout.ScoreX0 - OpeningBarlineLead,
                            isActive: false,
                            noteheads),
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
        IReadOnlyList<int> keyFifthsByMeasure,
        IReadOnlyDictionary<int, ScoreNotationMeasureLayout> measureLayouts,
        bool drawRests)
    {
        // A head is 0.87 staff space high and a dot 0.4 to 0.55, so they meet when less than 0.75 apart: one half space. An
        // accidental and a rest are about three high.
        const int headReachInHalfSpaces = 1;
        const int tallGlyphReachInHalfSpaces = 3;
        const int middleLineOffset = 4;

        double GetHeadX((ScoreNote Note, ScoreNoteLayout Layout) item) =>
            chordOverrides.TryGetValue(item.Note, out var chordOverride)
                ? item.Layout.X + (float)chordOverride.XOffset
                : item.Layout.X;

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
                double headX = GetHeadX(later);
                LimitTo(headX, position, headReachInHalfSpaces);
                if (PrintsAccidental(later.Note, keyFifthsByMeasure[measureIndex]))
                {
                    LimitTo(
                        headX - AccidentalHorizontalOffset - StemDownAccidentalExtraOffset,
                        position,
                        tallGlyphReachInHalfSpaces);
                }
            }

            if (drawRests)
            {
                foreach (ScoreRest rest in score.Measures[measureIndex].Rests.Where(rest =>
                    !rest.IsMeasureRest && rest.Staff == staff && rest.BeatOffset > beatOffset))
                {
                    LimitTo(
                        MapScoreNotationBeatToX(measureLayouts[measureIndex], rest.BeatOffset),
                        middleLineOffset,
                        tallGlyphReachInHalfSpaces);
                }
            }

            double anchorX = moment.Max(GetHeadX);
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

    /// <summary>
    /// Draws visible rests at their written beats, except whole-measure rests, which are centered in the measure.
    /// </summary>
    private static void AddRestGlyphs(
        List<GrandStaffGlyph> glyphs,
        Score score,
        IReadOnlyDictionary<int, ScoreNotationMeasureLayout> notationMeasureLayouts,
        int firstMeasureIndex,
        int lastMeasureIndexExclusive)
    {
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

                double restHeightInStaffSpaces = denominator switch
                {
                    1 or 2 => 0.5,
                    8 => EighthRestHeightInStaffSpaces,
                    32 => 3.5,
                    64 => 4,
                    _ => RestHeightInStaffSpaces,
                };

                ScoreNotationMeasureLayout layout = notationMeasureLayouts[measureIndex];
                double x = rest.IsMeasureRest
                    ? (layout.NoteAreaStartX + layout.NoteAreaEndX) / 2
                    : MapScoreNotationBeatToX(layout, rest.BeatOffset);
                IReadOnlyList<float> staffLines = rest.Staff == Staff.Treble
                    ? GrandStaffLayout.TrebleLineYs
                    : GrandStaffLayout.BassLineYs;
                double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(rest.Staff);
                double centerY = GrandStaffLayout.SeparateStaffY(staffLines[RestStaffLineIndex], rest.Staff);
                double verticalOffset = denominator switch { 1 => 0.75, 2 => 0.25, _ => 0 };
                glyphs.Add(new GrandStaffGlyph(
                    restGlyph,
                    x,
                    centerY + (verticalOffset * staffSpace),
                    GrandStaffGlyphKind.Rest,
                    restHeightInStaffSpaces * staffSpace,
                    Dots: rest.IsMeasureRest ? 0 : rest.NoteValue.Dots));
            }
        }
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
    /// Matches slur-start notes to slur-stop notes by <see cref="ScoreSlur.Number"/> (not a
    /// sequential "next note that ends" scan — a staff can have multiple simultaneously-open,
    /// overlapping slurs) within the same notation staff, and resolves each matched pair to the
    /// two notes' already-finalized rendered positions (post chord-displacement X).
    /// </summary>
    private static IReadOnlyList<GrandStaffSlur> BuildSlurs(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> notes,
        IReadOnlyList<GrandStaffNote> renderedNotes)
    {
        var slurs = new List<GrandStaffSlur>();
        foreach (var (startIndex, stopIndex) in FindSlurSpans(notes))
        {
            slurs.Add(new GrandStaffSlur(
                renderedNotes[startIndex].X,
                renderedNotes[startIndex].Y,
                renderedNotes[stopIndex].X,
                renderedNotes[stopIndex].Y,
                GetSlurCurveDirection(notes, startIndex, stopIndex, notes[startIndex].Layout.Position.Staff)));
        }

        return slurs;
    }

    private static IEnumerable<(int StartIndex, int StopIndex)> FindSlurSpans(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> notes)
    {
        for (int startIndex = 0; startIndex < notes.Count; startIndex++)
        {
            Staff staff = notes[startIndex].Layout.Position.Staff;
            foreach (ScoreSlur start in (notes[startIndex].Note.Slur?.Chain() ?? []).Where(slur => slur.IsStart))
            {
                for (int stopIndex = startIndex + 1; stopIndex < notes.Count; stopIndex++)
                {
                    if (notes[stopIndex].Layout.Position.Staff != staff ||
                        !(notes[stopIndex].Note.Slur?.Chain() ?? [])
                            .Any(slur => !slur.IsStart && slur.Number == start.Number))
                    {
                        continue;
                    }

                    yield return (startIndex, stopIndex);
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Matches glissando/slide-start notes to their matching stop by <see cref="ScoreGlissando.Number"/>
    /// (same by-number matching as <see cref="BuildSlurs"/>, not a sequential "next note" scan),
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
        ICollection<GrandStaffLine> lines,
        ICollection<GrandStaffGlyph> glyphs)
    {
        foreach (Staff staff in Enum.GetValues<Staff>())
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

                // Start/stop boundary markers are intentionally not stored on ScoreNote. As a
                // result, immediately adjacent spans with the same shift merge into one visual run.
                int firstNoteIndex = orderedIndexes[orderedIndex];
                int lastNoteIndex = orderedIndexes[runEnd];
                double y = GetOctaveShiftY(staff, shift);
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
                orderedIndex = runEnd + 1;
            }
        }
    }

    private static double IncludeDownwardOctaveShiftInNotationBottom(
        Staff staff,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> notes,
        double notationBottomY)
    {
        if (!notes.Any(item =>
                item.Layout.Position.Staff == staff &&
                item.Note.SoundingOctavesAboveNotated < 0))
        {
            return notationBottomY;
        }

        double numeralBottomY = GetOctaveShiftY(staff, shift: -1) -
            (OctaveShiftNumeralHalfHeightInStaffSpaces * GrandStaffLayout.GetRenderedStaffSpace(staff));
        return Math.Min(notationBottomY, numeralBottomY);
    }

    // Only down to a tie's tips: its arc, at most 0.6 staff space more, hangs in the whole staff space kept between the
    // notation and the first note name, and counting it too would push a window's stacked names together for nothing.
    private static double IncludeDownwardTiesInNotationBottom(
        Staff staff,
        IReadOnlyList<ScoreTie> ties,
        double notationBottomY) =>
        ties
            .Where(item => item.Staff == staff && item.Tie.CurveDirection == StemDirection.Down)
            .Select(item => item.Tie.Y0 -
                (item.Tie.TipOffsetInStaffSpaces * GrandStaffLayout.GetRenderedStaffSpace(staff)))
            .Append(notationBottomY)
            .Min();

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
        IReadOnlyList<ScoreTie> ties)
    {
        IReadOnlyList<float> staffLines = staff == Staff.Treble ? GrandStaffLayout.TrebleLineYs : GrandStaffLayout.BassLineYs;
        double staffTopY = GrandStaffLayout.SeparateStaffY(staffLines[^1], staff);
        double renderedStaffSpace = GrandStaffLayout.GetRenderedStaffSpace(staff);
        double noteHeadHalfHeight = renderedStaffSpace * GrandStaffLayout.NoteHeadHalfHeightInStaffSpaces;
        double accidentalHalfHeight = renderedStaffSpace * AccidentalHeightInStaffSpaces / 2;
        double strokePadding = renderedStaffSpace * GrandStaffLayout.NotationStrokePaddingInStaffSpaces;
        var topYByMeasure = new Dictionary<int, double>();

        void Raise(int measureIndex, double y) =>
            topYByMeasure[measureIndex] = Math.Max(topYByMeasure.GetValueOrDefault(measureIndex, staffTopY), y);

        foreach (var (note, layout) in visibleNotes.Where(item => item.Layout.Position.Staff == staff))
        {
            int measureIndex = note.MeasureIndex;
            double noteY = GrandStaffLayout.SeparateStaffY(layout.Position.Y, staff);
            bool hasAccidental = PrintsAccidental(note, keyFifthsByMeasure[measureIndex]);
            Raise(measureIndex, noteY + (hasAccidental ? accidentalHalfHeight : noteHeadHalfHeight));
            foreach (float ledgerLineY in layout.Position.LedgerLineYs)
            {
                Raise(measureIndex, GrandStaffLayout.SeparateStaffY(ledgerLineY, staff));
            }

            double? stemEndY = null;
            if (layout.HasStem)
            {
                stemEndY = beamOverrides.TryGetValue(note, out var beamOverride)
                    ? beamOverride.StemEndY
                    : GetStemEndY(note, layout, layout.StemDirection);
                Raise(measureIndex, stemEndY.Value + strokePadding);
            }

            if (beamOverrides.TryGetValue(note, out var tupletBeam) &&
                tupletBeam.Direction == StemDirection.Up &&
                note.NoteValue.TupletActualNotes != note.NoteValue.TupletNormalNotes)
            {
                // The numeral of a beamed tuplet sits above its beam (AddTupletGlyph); the note's own stem end stands in
                // for the beam's midpoint, which is never higher.
                Raise(
                    measureIndex,
                    tupletBeam.StemEndY +
                        ((TupletGlyphClearanceInStaffSpaces + TupletNumeralHalfHeightInStaffSpaces) * renderedStaffSpace));
            }

            if (note.Fermata == ScoreFermata.Upright)
            {
                double fermataY = GrandStaffLayout.GetFermataY(note.Fermata.Value, noteY, layout, stemEndY);
                Raise(
                    measureIndex,
                    fermataY + (GrandStaffLayout.FermataHeightInStaffSpaces * renderedStaffSpace / 2) + strokePadding);
            }

            StemDirection markDirection = beamOverrides.TryGetValue(note, out var staccatoBeam)
                ? staccatoBeam.Direction : layout.StemDirection;
            if (note.Articulation is { } articulation && articulation.HasFlag(ScoreArticulation.Staccato))
            {
                double staccatoY = GrandStaffLayout.GetStaccatoY(noteY, staff, markDirection);
                Raise(measureIndex, staccatoY + (GrandStaffLayout.StaccatoHeightInStaffSpaces * renderedStaffSpace / 2) + strokePadding);
            }

            int stackedMarkCount = GetSetFlags(note.Articulation).Count(mark => mark != ScoreArticulation.Staccato) +
                GetSetFlags(note.Ornament).Count() +
                (note.AccidentalMark is null ? 0 : 1);
            if (stackedMarkCount > 0)
            {
                double topMarkY = GetPointGlyphY(note, noteY, layout, stemEndY, markDirection) +
                    ((stackedMarkCount - 1) * MarkStackStepInStaffSpaces * renderedStaffSpace);
                // The accidental mark is stacked last, and drawn at an accidental's size rather than a mark's.
                double topMarkHalfHeight = note.AccidentalMark is null
                    ? NotationMarkHeightInStaffSpaces * renderedStaffSpace / 2
                    : accidentalHalfHeight;
                Raise(measureIndex, topMarkY + topMarkHalfHeight + strokePadding);
            }
        }

        int[] shiftedMeasures = visibleNotes
            .Where(item => item.Layout.Position.Staff == staff && item.Note.SoundingOctavesAboveNotated > 0)
            .Select(item => item.Note.MeasureIndex)
            .ToArray();
        if (shiftedMeasures.Length > 0)
        {
            double guideTopY = GetOctaveShiftY(staff, shift: 1) +
                (Math.Max(OctaveShiftPeakRiseInStaffSpaces, OctaveShiftNumeralHalfHeightInStaffSpaces) * renderedStaffSpace);
            for (int measureIndex = shiftedMeasures.Min(); measureIndex <= shiftedMeasures.Max(); measureIndex++)
            {
                Raise(measureIndex, guideTopY);
            }
        }

        foreach (var (startIndex, stopIndex) in FindSlurSpans(visibleNotes))
        {
            if (visibleNotes[startIndex].Layout.Position.Staff != staff ||
                GetSlurCurveDirection(visibleNotes, startIndex, stopIndex, staff) != StemDirection.Up)
            {
                continue;
            }

            double chordTopY = Math.Max(
                GrandStaffLayout.SeparateStaffY(visibleNotes[startIndex].Layout.Position.Y, staff),
                GrandStaffLayout.SeparateStaffY(visibleNotes[stopIndex].Layout.Position.Y, staff));
            for (int measureIndex = visibleNotes[startIndex].Note.MeasureIndex;
                 measureIndex <= visibleNotes[stopIndex].Note.MeasureIndex;
                 measureIndex++)
            {
                Raise(measureIndex, chordTopY + (SlurMaximumApexInStaffSpaces * renderedStaffSpace));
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
        Func<int, double> getBarlineX,
        IReadOnlyDictionary<int, double> trebleNotationTopYByMeasure,
        IReadOnlyList<GrandStaffNote> notes)
    {
        double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble);
        double staffTopY = GrandStaffLayout.SeparateStaffY(GrandStaffLayout.TrebleLineYs[^1], Staff.Treble);
        var parts = new List<GrandStaffEndingBracket>(brackets.Count);
        foreach (ScoreEndingBracket bracket in brackets)
        {
            bool startsHere = bracket.FirstMeasure >= firstMeasureIndex;
            bool endsHere = bracket.LastMeasure < lastMeasureIndexExclusive;
            int firstMeasure = Math.Max(bracket.FirstMeasure, firstMeasureIndex);
            int lastMeasure = Math.Min(bracket.LastMeasure, lastMeasureIndexExclusive - 1);
            double x0 = getBarlineX(firstMeasure - firstMeasureIndex);
            double x1 = getBarlineX(lastMeasure + 1 - firstMeasureIndex);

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

    private static double GetOctaveShiftY(Staff staff, int shift)
    {
        IReadOnlyList<float> staffLineYs = staff == Staff.Treble
            ? GrandStaffLayout.TrebleLineYs
            : GrandStaffLayout.BassLineYs;
        double staffEdgeY = shift > 0 ? staffLineYs[^1] : staffLineYs[0];
        return GrandStaffLayout.SeparateStaffY(staffEdgeY, staff) +
            (Math.Sign(shift) * OctaveShiftClearanceInStaffSpaces *
                GrandStaffLayout.GetRenderedStaffSpace(staff));
    }

    /// <summary>
    /// A slur curves on the opposite side from where its spanned notes automatically sit relative
    /// to the staff's middle line — the same "opposite the notes' own stem direction" convention
    /// <see cref="GrandStaffSceneBuilder.Build"/> already uses for a live tie's curve direction.
    /// </summary>
    private static StemDirection GetSlurCurveDirection(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> notes,
        int startIndex,
        int stopIndex,
        Staff staff)
    {
        var staffLines = staff == Staff.Treble ? GrandStaffLayout.TrebleLineYs : GrandStaffLayout.BassLineYs;
        double averageY = Enumerable.Range(startIndex, (stopIndex - startIndex) + 1)
            .Where(index => notes[index].Layout.Position.Staff == staff)
            .Average(index => notes[index].Layout.Position.Y);
        var automaticDirection = averageY < staffLines[2] ? StemDirection.Up : StemDirection.Down;
        return automaticDirection == StemDirection.Up ? StemDirection.Down : StemDirection.Up;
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
    /// The fingering text each visible note draws, or <see langword="null"/> for none. Notes sounding together on one
    /// staff share a single label, lowest pitch first with the hand letter repeated only when it changes ("R135",
    /// "L531", "L4R3"; a finger number is one digit), carried by the highest of them: the lane above the staff is one row
    /// tall, and stacking a chord's numbers there would grow it up off the canvas or, for the bass staff, down onto the
    /// treble notation. Without separators a triad is about 37 px wide, narrower than the 45 px between the beats of
    /// five measures on the smallest canvas, so a chord on every beat does not run its labels together.
    /// </summary>
    private static string?[] BuildFingeringLabels(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        bool showFingerings)
    {
        var labels = new string?[visibleNotes.Count];
        if (!showFingerings)
        {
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
        bool drawTies = false)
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
            drawTies);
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
        bool drawTies = false)
    {
        int clampedMeasure = ClampFirstVisibleMeasure(score, firstVisibleMeasure);
        float? cursorX = GetVisibleScoreX(staticParts, cursorBeats, clampedMeasure, visibleMeasureCount);
        double? indicatorBeats = performedNoteBeats ?? cursorBeats;
        float? indicatorX = performedNoteBeats.HasValue
            ? GetVisibleScoreX(staticParts, performedNoteBeats, clampedMeasure, visibleMeasureCount)
            : cursorX;

        PerformedNote[] heldNotes = performedNotes?
            .Where(note => note.ReleaseTime is null)
            .ToArray() ?? [];
        bool canShowHeldNotes = !indicatorBeats.HasValue || indicatorX.HasValue;
        if (!cursorX.HasValue && (!canShowHeldNotes || heldNotes.Length == 0))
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
                var position = GrandStaffLayout.GetLivePosition(heldNote.Pitch);
                double indicatorY = staticParts.VerticalFit.Map(GrandStaffLayout.SeparateStaffY(position.Y, position.Staff));
                double? labelY = position.Staff == Staff.Treble
                    ? staticParts.TrebleAnnotationLabelY
                    : staticParts.BassAnnotationLabelY;
                overlayNotes.Add(new GrandStaffNote(
                    heldNote.Pitch.ToString(),
                    noteX,
                    indicatorY,
                    DurationSeconds: 0,
                    IsActive: true,
                    IsFilled: false,
                    LabelY: showNoteLabels
                        ? labelY ?? staticParts.VerticalFit.Map(GrandStaffLayout.GetStaffLabelY(position.Staff))
                        : null));
                overlayLedgerLines.AddRange(position.LedgerLineYs.Select(
                    y => new GrandStaffLine(
                        noteX - LedgerLineHalfWidth,
                        staticParts.VerticalFit.Map(GrandStaffLayout.SeparateStaffY(y, position.Staff)),
                        noteX + LedgerLineHalfWidth,
                        staticParts.VerticalFit.Map(GrandStaffLayout.SeparateStaffY(y, position.Staff)),
                        GrandStaffLineKind.Ledger)));
            }

            notes = overlayNotes;
            ledgerLines = overlayLedgerLines;
        }

        return new GrandStaffScoreOverlay(cursor, notes, ledgerLines);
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
            VerticalFitScale = staticParts.VerticalFit.Scale,
        };

    /// <summary>
    /// Exports the cached measure spacing to the browser cursor. This keeps its audio-clock
    /// animation aligned with notation that reserves room for chords, accidentals, and ties.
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
                layout.NoteAreaStartX,
                layout.NoteAreaEndX,
                layout.SpacingAnchors.Select(anchor => anchor.Beat).ToArray(),
                layout.SpacingAnchors.Select(anchor => anchor.Fraction).ToArray()));
        }

        return cursorLayouts;
    }

    private static float? GetVisibleScoreX(
        GrandStaffStaticScoreParts staticParts,
        double? beats,
        int firstVisibleMeasure,
        int visibleMeasureCount)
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
        return staticParts.NotationMeasureLayouts.TryGetValue(measureIndex, out var layout)
            ? MapScoreNotationBeatToX(layout, beatOffset)
            : null;
    }

    /// <summary>
    /// Precomputes the notation X geometry for a measure. All notes, rests, and cursor positions
    /// within this measure share it so dense-score spacing is calculated only once per window.
    /// </summary>
    private static ScoreNotationMeasureLayout CreateNotationMeasureLayout(
        Score score,
        ScoreMeasure measure,
        int measureIndex,
        TimeSignature timeSignature,
        int keyFifths,
        double keyChangeWidth,
        int firstVisibleMeasure,
        bool reserveArrivingTieRoom,
        bool startsWithAHeadLeftOfItsStem,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> measureNotes,
        bool drawRests,
        int visibleMeasureCount = GrandStaffLayout.DefaultVisibleMeasureCount)
    {
        double measureStartX = GrandStaffLayout.MapScoreOnsetToX(
            score,
            measureIndex,
            beatOffset: 0,
            firstVisibleMeasure: firstVisibleMeasure,
            visibleMeasureCount: visibleMeasureCount);
        double measureEndX = GrandStaffLayout.MapScoreOnsetToX(
            score,
            measureIndex + 1,
            beatOffset: 0,
            firstVisibleMeasure: firstVisibleMeasure,
            visibleMeasureCount: visibleMeasureCount);
        double leadingClearance = (HasLeadingAccidental(measure, keyFifths)
                ? LeadingAccidentalClearance
                : 0)
            + (reserveArrivingTieRoom && measureIndex == firstVisibleMeasure ? ArrivingTieClearance : 0)
            // That head then stands where a first head always stands, clear of the barline.
            + (startsWithAHeadLeftOfItsStem ? ChordNoteheadDisplacement : 0);
        double noteAreaStartX = (measureIndex == firstVisibleMeasure
            ? measureStartX
            : measureStartX + MeasureEdgeNoteClearance + keyChangeWidth) + leadingClearance;
        double noteAreaEndX = measureEndX - MeasureEdgeNoteClearance;
        var layout = new ScoreNotationMeasureLayout(
            measureStartX,
            noteAreaStartX,
            noteAreaEndX,
            BuildNotationSpacingAnchors(measure, timeSignature, keyFifths, noteAreaEndX - noteAreaStartX, drawRests));
        return MakeRoomForRepeatSigns(
            layout,
            score,
            measureIndex,
            measureEndX,
            keyFifths,
            firstVisibleMeasure,
            measureNotes,
            drawRests,
            visibleMeasureCount);
    }

    /// <summary>
    /// The layout with the notes clear of the repeat signs at the measure's barlines: they start further right by what the
    /// sign before them takes, and the last onset stands further left only by what it lacks to clear the sign after it. A
    /// measure without a sign keeps its layout.
    /// </summary>
    private static ScoreNotationMeasureLayout MakeRoomForRepeatSigns(
        ScoreNotationMeasureLayout layout,
        Score score,
        int measureIndex,
        double measureEndX,
        int keyFifths,
        int firstVisibleMeasure,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> measureNotes,
        bool drawRests,
        int visibleMeasureCount)
    {
        ScoreMeasure measure = score.Measures[measureIndex];
        int lastVisibleMeasureExclusive = Math.Min(score.Measures.Count, firstVisibleMeasure + visibleMeasureCount);
        double noteAreaWidth = Math.Max(0, layout.NoteAreaEndX - layout.NoteAreaStartX);
        ScoreNotationMeasureLayout roomyLayout = layout;

        // The same onsets in a narrower area.
        ScoreNotationMeasureLayout Shrink(double startRoom, double endRoom)
        {
            IReadOnlyList<(double Beat, double Fraction)> anchors = BuildNotationSpacingAnchors(
                measure, score.TimeSignature, keyFifths, noteAreaWidth - startRoom - endRoom, drawRests);
            bool shrinksEvenly = Enumerable.Range(1, anchors.Count - 1).Any(index =>
                anchors[index].Fraction - anchors[index - 1].Fraction < UnevenShrinkMinimumShare *
                    (roomyLayout.SpacingAnchors[index].Fraction - roomyLayout.SpacingAnchors[index - 1].Fraction));
            return new ScoreNotationMeasureLayout(
                roomyLayout.StartX + startRoom,
                roomyLayout.NoteAreaStartX + startRoom,
                roomyLayout.NoteAreaEndX - endRoom,
                shrinksEvenly ? roomyLayout.SpacingAnchors : anchors);
        }

        double startRoom = 0;
        if (GrandStaffBarlineSigns.GetRepeatSign(
            score, measureIndex, firstVisibleMeasure, lastVisibleMeasureExclusive) is { } signBefore)
        {
            double reach = GrandStaffBarlineSigns.GetReachAfter(signBefore, opensWindow: measureIndex == firstVisibleMeasure);
            startRoom = Math.Min(
                reach + RepeatSignNoteGap + NoteheadHalfWidth - MeasureEdgeNoteClearance,
                noteAreaWidth * RepeatSignMaxStartFraction);
            layout = Shrink(startRoom, endRoom: 0);
        }

        if (GrandStaffBarlineSigns.GetRepeatSign(
            score, measureIndex + 1, firstVisibleMeasure, lastVisibleMeasureExclusive) is { } signAfter)
        {
            double lastBeat = measure.Notes.Select(note => note.BeatOffset)
                .Concat(measure.Rests.Where(rest => drawRests && !rest.IsMeasureRest).Select(rest => rest.BeatOffset))
                .DefaultIfEmpty(0)
                .Max();
            double lastFraction = GetNotationBeatFraction(layout.SpacingAnchors, lastBeat);
            double lack = MapScoreNotationBeatToX(layout, lastBeat) + GetLastOnsetReach(measureNotes, lastBeat) +
                RepeatSignNoteGap +
                GrandStaffBarlineSigns.GetReachBefore(signAfter, measureEndX, StaffX1) -
                measureEndX;
            if (lack > 0 && lastFraction > 0)
            {
                // A shrink moves an onset by the fraction of it that the onset stands at.
                layout = Shrink(startRoom, Math.Min(lack / lastFraction, noteAreaWidth * RepeatSignMaxEndFraction));
            }
        }

        return layout;
    }

    /// <summary>How far right of its centre a measure's last onset draws: its heads, and their dot or flag.</summary>
    private static double GetLastOnsetReach(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> measureNotes,
        double lastBeat)
    {
        var beamOverrides = new Dictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)>();
        BuildBeams(measureNotes, beamOverrides, new List<GrandStaffGlyph>());
        var chordOverrides = new Dictionary<ScoreNote, ChordNoteOverride>();
        var lastNotes = measureNotes.Where(item => item.Note.BeatOffset == lastBeat).ToArray();
        ApplyChordLayout(lastNotes, chordOverrides, beamOverrides);
        double headReach = NoteheadHalfWidth + chordOverrides.Values.Select(item => item.XOffset).Append(0).Max();
        return lastNotes.Any(item => item.Layout.HasDot)
            ? headReach + DotReachPastNotehead
            : lastNotes.Any(item => item.Layout.FlagCount > 0 &&
                !beamOverrides.ContainsKey(item.Note) &&
                GetDrawnStemDirection(item.Note, item.Layout, beamOverrides, chordOverrides) == StemDirection.Up)
                ? headReach + FlagReachPastNotehead
                : headReach;
    }

    private static float MapScoreNotationBeatToX(ScoreNotationMeasureLayout layout, double beatOffset)
    {
        double noteAreaWidth = layout.NoteAreaEndX - layout.NoteAreaStartX;
        double fraction = GetNotationBeatFraction(layout.SpacingAnchors, beatOffset);
        return (float)Math.Clamp(
            layout.NoteAreaStartX + (fraction * noteAreaWidth),
            layout.NoteAreaStartX,
            layout.NoteAreaEndX);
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
    /// Whether a head of a measure's first onset is drawn left of its stem (the lower one of a stem-down 2nd, see
    /// <see cref="ApplyChordLayout"/>), where the barline is. Only the notes' pitches and stems matter here, not their X.
    /// </summary>
    private static bool StartsWithAHeadLeftOfItsStem(IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> measureNotes)
    {
        var beamOverrides = new Dictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)>();
        BuildBeams(measureNotes, beamOverrides, new List<GrandStaffGlyph>());
        var chordOverrides = new Dictionary<ScoreNote, ChordNoteOverride>();
        ApplyChordLayout(measureNotes.Where(item => item.Note.BeatOffset == 0).ToArray(), chordOverrides, beamOverrides);
        return chordOverrides.Values.Any(chordOverride => chordOverride.XOffset < 0);
    }

    private static bool HasLeadingAccidental(ScoreMeasure measure, int keyFifths) =>
        measure.Notes.Any(note => note.BeatOffset == 0 && PrintsAccidental(note, keyFifths));

    private static double GetNotationBeatFraction(
        IReadOnlyList<(double Beat, double Fraction)> anchors,
        double beatOffset)
    {
        for (int index = 1; index < anchors.Count; index++)
        {
            if (beatOffset <= anchors[index].Beat || index == anchors.Count - 1)
            {
                (double beat0, double fraction0) = anchors[index - 1];
                (double beat1, double fraction1) = anchors[index];
                double span = beat1 - beat0;
                double progress = span <= 0 ? 0 : (beatOffset - beat0) / span;
                return fraction0 + (progress * (fraction1 - fraction0));
            }
        }

        return anchors[^1].Fraction;
    }

    /// <summary>
    /// Piecewise-linear (beat, fraction-of-measure-width) anchors for one measure's notation
    /// spacing: beat-proportional by default, with extra fraction inserted before/after any onset
    /// that <see cref="RequiresExtraNotationWidth"/> flags, then rescaled back to [0, 1] if that
    /// widening would push the last anchor past the measure's own width.
    /// </summary>
    private static IReadOnlyList<(double Beat, double Fraction)> BuildNotationSpacingAnchors(
        ScoreMeasure measure,
        TimeSignature timeSignature,
        int keyFifths,
        double noteAreaWidth,
        bool drawRests)
    {
        double[] onsetBeats = measure.Notes
            .Select(note => note.BeatOffset)
            .Concat(measure.Rests.Select(rest => rest.BeatOffset))
            .Distinct()
            .OrderBy(beat => beat)
            .ToArray();
        if (onsetBeats.Length == 0)
        {
            return [(0, 0), (timeSignature.Numerator, 1)];
        }

        bool[] needsExtraWidth = onsetBeats
            .Select(beat => RequiresExtraNotationWidth(measure, beat, keyFifths) ||
                (drawRests && measure.Rests.Any(rest => !rest.IsMeasureRest && rest.BeatOffset == beat)))
            .ToArray();

        var beats = new List<double>(onsetBeats.Length + 2) { 0 };
        beats.AddRange(onsetBeats.Where(beat => beat > 0));
        if (beats[^1] < timeSignature.Numerator)
        {
            beats.Add(timeSignature.Numerator);
        }

        // Reserve more than exactly one displacement's worth of clearance per gap: a chord's
        // displaced member can move toward either neighbor, and reserving the same amount it
        // moves by leaves zero margin — floating-point rounding alone can then tip the displaced
        // notehead behind its neighbor instead of just touching it.
        bool[] intervalNeedsGap = new bool[beats.Count];
        for (int index = 1; index < beats.Count; index++)
        {
            int onsetIndex = Array.IndexOf(onsetBeats, beats[index]);
            int previousOnsetIndex = Array.IndexOf(onsetBeats, beats[index - 1]);
            intervalNeedsGap[index] = (onsetIndex >= 0 && needsExtraWidth[onsetIndex]) ||
                (previousOnsetIndex >= 0 && needsExtraWidth[previousOnsetIndex]);
        }

        double rawGapFraction = noteAreaWidth > 0
            ? ChordNoteheadDisplacement / noteAreaWidth
            : 0;
        int gapCount = intervalNeedsGap.Count(needsGap => needsGap);
        double totalRawExtra = gapCount * rawGapFraction;
        // Cap how much of the measure's total width chord/accidental clearance can consume: a
        // busy measure can have several dense onsets, each individually wanting close to a full
        // notehead-width of clearance on both sides, which — left uncapped — forces the
        // rescale-to-fit step below to crush every other (unrelated) note in the measure to
        // compensate. Scale every gap down proportionally instead once the combined ask exceeds
        // this budget, so a busy measure degrades toward plain proportional spacing rather than
        // toward a compressed mess.
        double gapFraction = totalRawExtra > MaxMeasureSpacingBudgetFraction && totalRawExtra > 0
            ? rawGapFraction * (MaxMeasureSpacingBudgetFraction / totalRawExtra)
            : rawGapFraction;

        // Accumulate each interval's own proportional share plus any extra clearance — never
        // compare against an absolute baseline fraction. Comparing against baseline let one
        // widened gap permanently outrun every later onset's baseline for the rest of the
        // measure once accumulated, collapsing them onto the same X (see the "foo1" bug report:
        // a single dense chord early in a measure pulled every subsequent note onto one X).
        var fractions = new double[beats.Count];
        for (int index = 1; index < beats.Count; index++)
        {
            double naturalGap = (beats[index] - beats[index - 1]) / timeSignature.Numerator;
            fractions[index] = fractions[index - 1] + naturalGap + (intervalNeedsGap[index] ? gapFraction : 0);
        }

        double lastFraction = fractions[^1];
        if (lastFraction > 1)
        {
            double scale = 1 / lastFraction;
            for (int index = 0; index < fractions.Length; index++)
            {
                fractions[index] *= scale;
            }
        }

        EnsureRoom(measure, timeSignature, keyFifths, onsetBeats, beats, fractions, noteAreaWidth);

        var anchors = new List<(double Beat, double Fraction)>(beats.Count);
        for (int index = 0; index < beats.Count; index++)
        {
            anchors.Add((beats[index], fractions[index]));
        }

        return anchors;
    }

    /// <summary>
    /// Makes a note that prints an accidental sit at least <see cref="MinimumGapBeforeAccidentalNote"/> right of the note
    /// before it, so its glyph is not drawn on that note's stem or head, and a note that follows a dotted one at nearly its
    /// height sit at least <see cref="MinimumGapAfterDottedNote"/> right of it, so the dot fits between them, unless that
    /// is more than the dotted note's own share of the measure, which the other notes cannot spare. The extra gap that
    /// <see cref="RequiresExtraNotationWidth"/> reserves is capped and then rescaled with the rest of a busy measure, which
    /// left accidentals on consecutive eighths too close to the note before them. What is still missing is taken from the
    /// other gaps of the measure, so the measure still ends on its own barline; a measure too crowded for all of them to get
    /// their room (more than it can hold) shrinks all its gaps alike instead.
    /// </summary>
    private static void EnsureRoom(
        ScoreMeasure measure,
        TimeSignature timeSignature,
        int keyFifths,
        double[] onsetBeats,
        List<double> beats,
        double[] fractions,
        double noteAreaWidth)
    {
        if (noteAreaWidth <= 0)
        {
            return;
        }

        double minimumFraction = MinimumGapBeforeAccidentalNote / noteAreaWidth;
        var gaps = new double[fractions.Length];
        var isPinned = new bool[fractions.Length];
        for (int index = 1; index < fractions.Length; index++)
        {
            gaps[index] = fractions[index] - fractions[index - 1];
            bool followsANote = Array.IndexOf(onsetBeats, beats[index - 1]) >= 0;
            if (followsANote && HasAccidentalAt(measure, keyFifths, beats[index]) && gaps[index] < minimumFraction)
            {
                gaps[index] = minimumFraction;
                isPinned[index] = true;
            }
        }

        foreach (var (beat, nextBeat) in GetDottedSpans(measure))
        {
            double minimumDottedFraction = Math.Min(
                MinimumGapAfterDottedNote / noteAreaWidth,
                (nextBeat - beat) / timeSignature.Numerator);
            int first = beats.IndexOf(beat) + 1;
            int last = beats.IndexOf(nextBeat);
            double span = Enumerable.Range(first, last - first + 1).Sum(index => gaps[index]);
            if (span <= 0 || span >= minimumDottedFraction)
            {
                continue;
            }

            for (int index = first; index <= last; index++)
            {
                gaps[index] *= minimumDottedFraction / span;
                isPinned[index] = true;
            }
        }

        double total = gaps.Sum();
        if (!isPinned.Contains(true))
        {
            return;
        }

        if (total > 1)
        {
            double unpinned = Enumerable.Range(1, gaps.Length - 1).Where(index => !isPinned[index]).Sum(index => gaps[index]);
            double unpinnedScale = unpinned <= 0 ? 0 : Math.Max(0, (unpinned - (total - 1)) / unpinned);
            for (int index = 1; index < gaps.Length; index++)
            {
                if (!isPinned[index])
                {
                    gaps[index] *= unpinnedScale;
                }
            }

            double fitted = gaps.Sum();
            if (fitted > 1)
            {
                for (int index = 1; index < gaps.Length; index++)
                {
                    gaps[index] /= fitted;
                }
            }
        }

        for (int index = 1; index < fractions.Length; index++)
        {
            fractions[index] = fractions[index - 1] + gaps[index];
        }
    }

    /// <summary>The spans from a dotted note to the next onset of its staff that its dot could run into.</summary>
    private static IEnumerable<(double Beat, double NextBeat)> GetDottedSpans(ScoreMeasure measure)
    {
        // A dot is at most one step from its note, and a head one step from the dot still touches its height.
        const int reachInSteps = 2;
        foreach (var dotted in measure.Notes.Where(note => note.NoteValue.Dots > 0))
        {
            ScoreNote[] later = measure.Notes
                .Where(note => note.Staff == dotted.Staff && note.BeatOffset > dotted.BeatOffset)
                .ToArray();
            if (later.Length == 0)
            {
                continue;
            }

            double nextBeat = later.Min(note => note.BeatOffset);
            if (later.Any(note => note.BeatOffset == nextBeat &&
                Math.Abs(note.Pitch.DiatonicIndex - dotted.Pitch.DiatonicIndex) <= reachInSteps))
            {
                yield return (dotted.BeatOffset, nextBeat);
            }
        }
    }

    private static bool HasAccidentalAt(ScoreMeasure measure, int keyFifths, double beatOffset) =>
        measure.Notes.Any(note => note.BeatOffset == beatOffset && PrintsAccidental(note, keyFifths));

    /// <summary>
    /// Whether the note is drawn with an accidental glyph: one the score states, or one the renderer derives because the
    /// pitch's alteration differs from the key signature. Spacing reserves room for exactly the glyphs that are drawn.
    /// </summary>
    private static bool PrintsAccidental(ScoreNote note, int keyFifths) =>
        GetNoteAccidentalGlyph(note, keyFifths) is not null;

    /// <summary>
    /// Whether the notation at this onset (a printed accidental, or two same-staff notes a 2nd
    /// apart that <see cref="ApplyChordLayout"/> will displace — whether they're one real chord or
    /// independent voices sharing the onset, see <see cref="ApplyVoiceOverlapDisplacement"/>) needs
    /// more than the default beat-proportional gap from its neighboring onset to avoid visually
    /// overlapping it.
    /// </summary>
    private static bool RequiresExtraNotationWidth(ScoreMeasure measure, double beatOffset, int keyFifths)
    {
        ScoreNote[] notesAtOnset = measure.Notes.Where(note => note.BeatOffset == beatOffset).ToArray();
        if (notesAtOnset.Any(note => PrintsAccidental(note, keyFifths)))
        {
            return true;
        }

        foreach (var staffNotes in notesAtOnset.GroupBy(note => note.Staff))
        {
            ScoreNote[] notesOnStaff = staffNotes.ToArray();
            for (int i = 0; i < notesOnStaff.Length; i++)
            {
                for (int j = i + 1; j < notesOnStaff.Length; j++)
                {
                    if (Math.Abs(notesOnStaff[i].Pitch.DiatonicIndex - notesOnStaff[j].Pitch.DiatonicIndex) == 1)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary>
    /// The Y span (in scene coordinates) that barlines and the playback cursor line run through.
    /// Also used by JS to draw the score-playback cursor on its own, off the C# tick loop.
    /// </summary>
    internal static (double Y0, double Y1) GetCursorLineYBounds() =>
        (GrandStaffLayout.SeparateStaffY(GrandStaffLayout.BassLineYs[0], Staff.Bass),
            GrandStaffLayout.SeparateStaffY(GrandStaffLayout.TrebleLineYs[^1], Staff.Treble));

    /// <summary>
    /// The same span on a score window's own canvas: <see cref="GetCursorLineYBounds()"/> placed by the window's fit.
    /// </summary>
    internal static (double Y0, double Y1) GetCursorLineYBounds(GrandStaffStaticScoreParts staticParts)
    {
        var (y0, y1) = GetCursorLineYBounds();
        return (staticParts.VerticalFit.Map(y0), staticParts.VerticalFit.Map(y1));
    }

    internal static GrandStaffScene Build(
        IReadOnlyList<PerformedNote> notes,
        TimeSpan currentTime,
        int? selectedOctave = null,
        bool showNoteLabels = true) =>
        Build(
            notes,
            currentTime,
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            selectedOctave,
            showNoteLabels);

    internal static GrandStaffScene Build(
        IReadOnlyList<PerformedNote> notes,
        TimeSpan currentTime,
        TimeSignature timeSignature,
        Tempo tempo,
        int? selectedOctave = null,
        bool showNoteLabels = true)
    {
        var scene = BuildLiveRow(
            notes,
            currentTime,
            timeSignature,
            tempo,
            GrandStaffLayout.GetLiveFirstVisibleMeasure(currentTime, timeSignature, tempo),
            showNoteLabels);
        return selectedOctave.HasValue
            ? FitToSelectedOctave(scene, selectedOctave.Value)
            : scene;
    }

    internal static (GrandStaffScene Upper, GrandStaffScene Lower) BuildLivePair(
        IReadOnlyList<PerformedNote> notes,
        TimeSpan currentTime,
        int? selectedOctave = null,
        bool showNoteLabels = true) =>
        BuildLivePair(
            notes,
            currentTime,
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            selectedOctave,
            showNoteLabels);

    /// <summary>
    /// Builds the two rows of the live grand staff: the pair of five-measure pages chosen by
    /// <see cref="ScoreGrandStaffWindowPair.FromLivePageIndex"/>, so the cursor crosses the upper row, then the lower
    /// one, then the upper one again. Only the row holding the current beat carries a cursor line. When fitting to the
    /// selected octave both rows share one vertical mapping, so the staves stay the same size and in step. With
    /// <paramref name="growsActiveNotesInBrowser"/> a held note's tail is left to the browser to grow from the audio
    /// clock (see <see cref="GrandStaffNote.DurationGrowthLimitX"/>), so the scene stays the same for as long as the
    /// clock stays in one measure.
    /// </summary>
    internal static (GrandStaffScene Upper, GrandStaffScene Lower) BuildLivePair(
        IReadOnlyList<PerformedNote> notes,
        TimeSpan currentTime,
        TimeSignature timeSignature,
        Tempo tempo,
        int? selectedOctave = null,
        bool showNoteLabels = true,
        bool growsActiveNotesInBrowser = false)
    {
        int activePageIndex =
            GrandStaffLayout.GetLiveFirstVisibleMeasure(currentTime, timeSignature, tempo)
            / GrandStaffLayout.DefaultVisibleMeasureCount;
        // Unlike a score's pairing, the live pairing always fills both rows.
        var pair = ScoreGrandStaffWindowPair.FromLivePageIndex(activePageIndex);
        var upper = BuildLiveRow(
            notes,
            currentTime,
            timeSignature,
            tempo,
            pair.UpperFirstMeasure,
            showNoteLabels,
            growsActiveNotesInBrowser);
        var lower = BuildLiveRow(
            notes,
            currentTime,
            timeSignature,
            tempo,
            pair.LowerFirstMeasure!.Value,
            showNoteLabels,
            growsActiveNotesInBrowser);
        if (!selectedOctave.HasValue)
        {
            return (upper, lower);
        }

        var fitted = FitToSelectedOctave([upper, lower], selectedOctave.Value);
        return (fitted[0], fitted[1]);
    }

    private static GrandStaffScene BuildLiveRow(
        IReadOnlyList<PerformedNote> notes,
        TimeSpan currentTime,
        TimeSignature timeSignature,
        Tempo tempo,
        int firstVisibleMeasure,
        bool showNoteLabels,
        bool growsActiveNotesInBrowser = false)
    {
        var lines = CreateStaffLines();
        var glyphs = CreateClefGlyphs();
        AddTimeSignatureGlyphs(glyphs, timeSignature, TimeSignatureX);
        AddLiveMeasureGrid(lines, currentTime, timeSignature, tempo, firstVisibleMeasure);

        var renderedNotes = new List<GrandStaffNote>(notes.Count);
        var tieNoteheads = new List<GrandStaffTieNotehead>(notes.Count);
        var tiedNotes = new List<(GrandStaffTieNotehead? Start, GrandStaffTieNotehead? End, double EdgeX, bool IsActive)>();
        var staffHasVisibleNotes = new HashSet<Staff>();
        foreach (var note in notes)
        {
            TimeSpan endTime = note.ReleaseTime ?? currentTime;
            var segments = GrandStaffLayout.GetLiveNoteSegmentLayouts(
                note.Pitch,
                note.StartTime,
                endTime,
                firstVisibleMeasure,
                timeSignature,
                tempo);
            if (segments.Count == 0)
            {
                continue;
            }

            var position = segments[0].Position;
            staffHasVisibleNotes.Add(position.Staff);
            double noteY = GrandStaffLayout.SeparateStaffY(position.Y, position.Staff);
            var stemDirection = GrandStaffLayout.GetStemDirection(position);
            bool isPerformedNoteActive = note.ReleaseTime is null;
            GrandStaffTieNotehead? previousNotehead = null;
            for (int segmentIndex = 0; segmentIndex < segments.Count; segmentIndex++)
            {
                LiveNoteSegmentLayout segment = segments[segmentIndex];
                int measureIndex = (int)Math.Floor(segment.StartBeat / timeSignature.Numerator);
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
                TimeSpan segmentDuration = MusicalTime.BeatsToDuration(segment.EndBeat - segment.StartBeat, tempo);
                // A held note that runs on into the other row is still sounding there, not in this row's last segment.
                bool isActiveSegment = isPerformedNoteActive
                    && segmentIndex == segments.Count - 1
                    && !segment.HasOutgoingTie;
                bool growsInBrowser = growsActiveNotesInBrowser && isActiveSegment;
                NoteValue? noteValue = isActiveSegment
                    ? null
                    : GetNearestLiveNoteValue(segmentDuration, timeSignature, tempo);
                bool isFilled = !noteValue.HasValue || noteValue.Value.Denominator >= 4;
                bool hasStem = noteValue.HasValue && noteValue.Value.Denominator != 1;
                int flagCount = noteValue?.Denominator switch
                {
                    8 => 1,
                    16 => 2,
                    _ => 0,
                };
                renderedNotes.Add(new GrandStaffNote(
                    note.Pitch.ToString(),
                    renderedX,
                    noteY,
                    growsInBrowser ? 0 : segmentDuration.TotalSeconds,
                    IsActive: isActiveSegment,
                    IsFilled: isFilled,
                    HasStem: hasStem,
                    StemDirection: stemDirection,
                    HasDot: noteValue?.Dots > 0,
                    FlagCount: flagCount,
                    DurationEndX: isActiveSegment && !growsInBrowser
                        ? Math.Max(renderedX, segment.DurationEndX)
                        : null,
                    LabelY: showNoteLabels ? GrandStaffLayout.GetStaffLabelY(position.Staff) : null,
                    DurationGrowthLimitX: growsInBrowser ? measureEndX : null,
                    DotOffsetInHalfSpaces: noteValue?.Dots > 0 && GrandStaffLayout.IsOnLine(position) ? 1 : 0));
                lines.AddRange(position.LedgerLineYs.Select(
                    y => new GrandStaffLine(
                        renderedX - LedgerLineHalfWidth,
                        GrandStaffLayout.SeparateStaffY(y, position.Staff),
                        renderedX + LedgerLineHalfWidth,
                        GrandStaffLayout.SeparateStaffY(y, position.Staff),
                        GrandStaffLineKind.Ledger)));
                if (position.NeedsAccidental && !segment.HasIncomingTie)
                {
                    glyphs.Add(new GrandStaffGlyph(
                        GetAccidentalGlyph(note.Pitch.Alter),
                        renderedX - AccidentalHorizontalOffset,
                        noteY,
                        GrandStaffGlyphKind.Accidental,
                        AccidentalHeightInStaffSpaces * GrandStaffLayout.GetRenderedStaffSpace(position.Staff),
                        IsActive: isActiveSegment));
                }

                var notehead = new GrandStaffTieNotehead(
                    renderedX,
                    noteY,
                    renderedX,
                    position.Staff,
                    stemDirection,
                    hasStem
                        ? noteY + (stemDirection == StemDirection.Up ? GrandStaffLayout.StemLength : -GrandStaffLayout.StemLength)
                        : null);
                tieNoteheads.Add(notehead);
                if (segment.HasIncomingTie)
                {
                    tiedNotes.Add((previousNotehead, notehead, GrandStaffLayout.ScoreX0, isPerformedNoteActive));
                }

                if (segmentIndex == segments.Count - 1 && segment.HasOutgoingTie)
                {
                    tiedNotes.Add((notehead, null, GrandStaffLayout.ScoreX1, isPerformedNoteActive));
                }

                previousNotehead = notehead;
            }
        }

        GrandStaffTie[] ties = tiedNotes
            .Select(tied => GrandStaffTiePlacement.Create(tied.Start, tied.End, tied.EdgeX, tied.IsActive, tieNoteheads))
            .ToArray();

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
        return new GrandStaffScene(lines, glyphs, renderedNotes, ShouldClipNotesAtClefs: true)
        {
            Ties = ties,
            Bands = bands,
        };
    }

    // These two templates depend on no per-call inputs at all (no score, no notes, no time) —
    // they are the same on every single call, forever. Computing them once and handing out a
    // shallow List copy (mutated further by callers via AddRange/Add) avoids repeating the same
    // LINQ/allocation work on every 16ms tick of the practice and live-keyboard refresh loops.
    // This is a memoized constant, not caller-visible mutable state: nothing ever assigns into
    // it based on a per-call input, and nothing outside this class can observe or mutate it.
    private static readonly IReadOnlyList<GrandStaffLine> baseStaffLines = BuildStaffLines();
    private static readonly IReadOnlyList<GrandStaffGlyph> baseClefGlyphs = BuildClefGlyphs();

    private static List<GrandStaffLine> CreateStaffLines() => new(baseStaffLines);

    private static List<GrandStaffGlyph> CreateClefGlyphs() => new(baseClefGlyphs);

    private static List<GrandStaffLine> BuildStaffLines()
    {
        var lines = GrandStaffLayout.TrebleLineYs
            .Select(y => GrandStaffLayout.SeparateStaffY(y, Staff.Treble))
            .Concat(GrandStaffLayout.BassLineYs.Select(y => GrandStaffLayout.SeparateStaffY(y, Staff.Bass)))
            .Select(y => new GrandStaffLine(StaffX0, y, StaffX1, y, GrandStaffLineKind.Staff))
            .ToList();
        var (barlineY0, barlineY1) = GetCursorLineYBounds();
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

    private static List<GrandStaffGlyph> BuildClefGlyphs() =>
    [
        new(
            "𝄞",
            ClefX,
            GrandStaffLayout.SeparateStaffY(GrandStaffLayout.TrebleLineYs[2], Staff.Treble),
            GrandStaffGlyphKind.Clef,
            TrebleClefHeightInStaffSpaces
                * GrandStaffLayout.GrandStaffVerticalScale
                * (GrandStaffLayout.TrebleLineYs[1] - GrandStaffLayout.TrebleLineYs[0])),
        new(
            "𝄢",
            ClefX,
            GrandStaffLayout.SeparateStaffY(
                (GrandStaffLayout.BassLineYs[2] + GrandStaffLayout.BassLineYs[3]) / 2,
                Staff.Bass),
            GrandStaffGlyphKind.Clef,
            BassClefHeightInStaffSpaces
                * GrandStaffLayout.GrandStaffVerticalScale
                * (GrandStaffLayout.BassLineYs[1] - GrandStaffLayout.BassLineYs[0])),
    ];

    private static IReadOnlyList<GrandStaffBeam> BuildBeams(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> notes,
        IDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        ICollection<GrandStaffGlyph> glyphs)
    {
        var beams = new List<GrandStaffBeam>();
        foreach (var measureStaff in notes.GroupBy(item => (item.Note.MeasureIndex, item.Note.Staff)))
        {
            IReadOnlyList<BeamStem> stems = BuildChordGroups(measureStaff.OrderBy(item => item.Note.BeatOffset).ToArray());
            if (stems.Any(stem => stem[0].Note.Beams.Count > 0))
            {
                BuildExplicitBeams(stems, beams, beamOverrides, glyphs);
            }
            else
            {
                BuildLegacyBeams(stems, beams, beamOverrides, glyphs);
            }
        }

        return beams;
    }

    private static void BuildLegacyBeams(
        IReadOnlyList<BeamStem> stems,
        ICollection<GrandStaffBeam> beams,
        IDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        ICollection<GrandStaffGlyph> glyphs)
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
                    AddPrimaryBeam(currentGroup, beamCount, beams, beamOverrides, glyphs);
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
        ICollection<GrandStaffBeam> beams,
        IDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        ICollection<GrandStaffGlyph> glyphs)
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
                            AddPrimaryBeam(currentGroup, 1, beams, beamOverrides, glyphs);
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
        ICollection<GrandStaffBeam> beams,
        IDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        ICollection<GrandStaffGlyph> glyphs)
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
        Staff staff = notes[0].Layout.Position.Staff;
        StemDirection direction = ResolveBeamDirection(notes);
        double x0 = group[0][0].Layout.X;
        double x1 = group[^1][0].Layout.X;
        double y0 = GetStemEndY(group[0], direction);
        double y1 = GetStemEndY(group[^1], direction);
        beams.Add(new GrandStaffBeam(x0, y0, x1, y1, beamCount, direction));

        foreach (var item in notes)
        {
            double progress = x1 == x0 ? 0 : (item.Layout.X - x0) / (x1 - x0);
            double stemEndY = y0 + ((y1 - y0) * progress);
            beamOverrides[item.Note] = (direction, stemEndY, beamCount);
        }

        AddTupletGlyph(notes, staff, x0, x1, y0, y1, direction, glyphs);
    }

    private static void AddSecondaryBeam(
        IReadOnlyList<BeamStem> group,
        int beamLevel,
        ICollection<GrandStaffBeam> beams,
        IDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides)
    {
        if (group.Count < 2 || group.Any(stem => !beamOverrides.ContainsKey(stem[0].Note)))
        {
            return;
        }

        var firstOverride = beamOverrides[group[0][0].Note];
        var lastOverride = beamOverrides[group[^1][0].Note];
        beams.Add(new GrandStaffBeam(
            X0: group[0][0].Layout.X,
            Y0: firstOverride.StemEndY,
            X1: group[^1][0].Layout.X,
            Y1: lastOverride.StemEndY,
            Count: 1,
            StemDirection: firstOverride.Direction,
            Level: beamLevel - 1));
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
        ICollection<GrandStaffBeam> beams,
        IDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides)
    {
        if (!primaryGroups.TryGetValue(stem, out IReadOnlyList<BeamStem>? group))
        {
            return;
        }

        double stemX = stem[0].Layout.X;
        var beamOverride = beamOverrides[stem[0].Note];
        double hookX = GetBeamHookRoomEndX(stemX, kind, group);
        beams.Add(new GrandStaffBeam(
            X0: stemX,
            Y0: beamOverride.StemEndY,
            X1: hookX,
            Y1: beamOverride.StemEndY + ((hookX - stemX) * GetBeamSlope(group, beamOverrides)),
            Count: 1,
            StemDirection: beamOverride.Direction,
            Level: beamLevel - 1,
            IsHook: true));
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

    // A chord's stem is measured from its note nearest the beam.
    private static double GetStemEndY(BeamStem stem, StemDirection direction)
    {
        var (note, layout) = direction == StemDirection.Up
            ? stem.MaxBy(item => item.Layout.Position.Y)
            : stem.MinBy(item => item.Layout.Position.Y);
        return GetStemEndY(note, layout, direction);
    }

    private static double GetStemEndY(ScoreNote note, ScoreNoteLayout layout, StemDirection direction) =>
        GrandStaffLayout.GetImportedStemEndY(note, layout.Position.Staff) ??
        GrandStaffLayout.SeparateStaffY(layout.Position.Y, layout.Position.Staff) +
            (direction == StemDirection.Up ? GrandStaffLayout.StemLength : -GrandStaffLayout.StemLength);

    /// <summary>
    /// A beamed group whose members share one non-identity tuplet ratio (e.g. a triplet) gets a
    /// single numeral, positioned outside the beam like a fermata sits outside its note. v1 only
    /// labels beamed tuplets — an unbeamed tuplet note still imports and plays back correctly
    /// (see <see cref="MusicXmlScoreReader"/>/<see cref="MusicalTime"/>), it just has no numeral yet.
    /// </summary>
    private static void AddTupletGlyph(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> group,
        Staff staff,
        double x0,
        double x1,
        double y0,
        double y1,
        StemDirection direction,
        ICollection<GrandStaffGlyph> glyphs)
    {
        NoteValue firstValue = group[0].Note.NoteValue;
        if (firstValue.TupletActualNotes == firstValue.TupletNormalNotes ||
            group.Any(item =>
                item.Note.NoteValue.TupletActualNotes != firstValue.TupletActualNotes ||
                item.Note.NoteValue.TupletNormalNotes != firstValue.TupletNormalNotes))
        {
            return;
        }

        double clearance = TupletGlyphClearanceInStaffSpaces * GrandStaffLayout.GetRenderedStaffSpace(staff);
        double beamMidY = (y0 + y1) / 2;
        double glyphY = direction == StemDirection.Up ? beamMidY + clearance : beamMidY - clearance;
        glyphs.Add(new GrandStaffGlyph(
            firstValue.TupletActualNotes.ToString(CultureInfo.InvariantCulture),
            (x0 + x1) / 2,
            glyphY,
            GrandStaffGlyphKind.Tuplet));
    }

    /// <summary>
    /// Per-note adjustments produced by <see cref="ApplyChordLayout"/>: how far a chord member's
    /// notehead (and everything anchored to it — ledger lines, accidental, fermata) is displaced
    /// to the side of the shared stem, and whether this member draws its own stem/flags at all
    /// (only the chord's stem-owning member does; the rest share its stem visually).
    /// </summary>
    private readonly record struct ChordNoteOverride(
        double XOffset,
        bool SuppressStem,
        StemDirection? DirectionOverride = null);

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
        IDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides)
    {
        IReadOnlyList<IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)>> chordGroups = BuildChordGroups(notes);
        foreach (var group in chordGroups)
        {
            if (group.Count < 2 || beamOverrides.ContainsKey(group[0].Note))
            {
                continue;
            }

            StemDirection direction = ResolveChordStemDirection(group);
            var ordered = (direction == StemDirection.Up
                    ? group.OrderBy(item => item.Layout.Position.DiatonicPosition.DiatonicOffset)
                    : group.OrderByDescending(item => item.Layout.Position.DiatonicPosition.DiatonicOffset))
                .ToArray();

            var displaced = new bool[ordered.Length];
            for (int index = 1; index < ordered.Length; index++)
            {
                int step = Math.Abs(
                    ordered[index].Layout.Position.DiatonicPosition.DiatonicOffset -
                    ordered[index - 1].Layout.Position.DiatonicPosition.DiatonicOffset);
                displaced[index] = step == 1 && !displaced[index - 1];
            }

            double displacementSign = direction == StemDirection.Up ? 1 : -1;
            double maxDisplacement = ClampDisplacementToNeighbor(
                notes,
                ordered[0].Note,
                ordered[0].Layout.Position.Staff,
                ordered[0].Layout.X,
                displacementSign,
                ChordNoteheadDisplacement);

            for (int index = 0; index < ordered.Length; index++)
            {
                chordOverrides[ordered[index].Note] = new ChordNoteOverride(
                    displaced[index] ? displacementSign * maxDisplacement : 0,
                    SuppressStem: index > 0);
            }

            Staff staff = ordered[0].Layout.Position.Staff;
            double stemOffset = direction == StemDirection.Up ? GrandStaffLayout.StemLength : -GrandStaffLayout.StemLength;
            double stemEndY = GrandStaffLayout.SeparateStaffY(ordered[^1].Layout.Position.Y, staff) + stemOffset;
            beamOverrides[ordered[0].Note] = (direction, stemEndY, BeamCount: 0);
        }

        ApplyVoiceOverlapDisplacement(notes, chordGroups, chordOverrides);
    }

    /// <summary>
    /// Clamps a requested chord-notehead displacement so it can never cross past the nearest
    /// same-staff neighbor at a different onset in this measure. Cosmetic spacing
    /// (<see cref="BuildNotationSpacingAnchors"/>) tries to leave room for this, but its
    /// reservation is capped for busy measures (see <see cref="MaxMeasureSpacingBudgetFraction"/>)
    /// and must never be the only thing preventing a displaced notehead from visually landing
    /// behind — or on top of — its neighbor.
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
            // a general rule here.)
            var directionOverrides = new StemDirection?[ordered.Length];
            directionOverrides[0] = StemDirection.Down;
            directionOverrides[^1] = StemDirection.Up;

            for (int index = 0; index < ordered.Length; index++)
            {
                double shift = 0;
                if (displaced[index])
                {
                    StemDirection ownDirection = directionOverrides[index] ?? ResolveChordStemDirection(ordered[index]);
                    double displacementSign = ownDirection == StemDirection.Up ? 1 : -1;
                    var anchor = ordered[index][0];
                    shift = ClampDisplacementToNeighbor(
                        notes,
                        anchor.Note,
                        anchor.Layout.Position.Staff,
                        anchor.Layout.X,
                        displacementSign,
                        ChordNoteheadDisplacement) * displacementSign;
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

    private static StemDirection ResolveChordStemDirection(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> group)
    {
        Staff staff = group[0].Layout.Position.Staff;
        var staffLines = staff == Staff.Treble ? GrandStaffLayout.TrebleLineYs : GrandStaffLayout.BassLineYs;
        double averageY = group.Average(item => item.Layout.Position.Y);
        var automaticDirection = averageY < staffLines[2] ? StemDirection.Up : StemDirection.Down;
        var explicitDirections = group
            .Select(item => item.Note.StemDirection)
            .OfType<ScoreStemDirection>()
            .Distinct()
            .ToArray();
        return explicitDirections.Length == 1
            ? group.First(item => item.Note.StemDirection == explicitDirections[0]).Layout.StemDirection
            : automaticDirection;
    }

    // The signatures the window opens with: the key in effect at its first measure (a change in that very measure
    // included), so scrolling to a later part of the piece never shows a stale key.
    private static void AddScoreSignatures(
        ICollection<GrandStaffGlyph> glyphs,
        Score score,
        IReadOnlyList<int> keyFifthsByMeasure,
        int firstVisibleMeasure)
    {
        int keyFifths = firstVisibleMeasure < keyFifthsByMeasure.Count
            ? keyFifthsByMeasure[firstVisibleMeasure]
            : score.KeyFifths;
        AddKeySignatureGlyphs(glyphs, keyFifths);
        int accidentalCount = Math.Abs(keyFifths);
        double timeSignatureX = accidentalCount == 0
            ? TimeSignatureX - OpeningBarlineLead
            : KeySignatureX0
                + ((accidentalCount - 1) * KeySignatureXSpacing)
                + TimeSignatureGapAfterKeySignature;
        AddTimeSignatureGlyphs(glyphs, score.TimeSignature, timeSignatureX);
    }

    /// <summary>
    /// How much room (scene-X) the key change that starts <paramref name="measureIndex"/> takes at that measure's left
    /// edge, or 0 when it has none, or when it is the window's first measure (that key is in the opening signature).
    /// </summary>
    private static double GetKeyChangeWidth(
        ScoreMeasure measure,
        int previousKeyFifths,
        int measureIndex,
        int firstVisibleMeasure,
        int visibleMeasureCount)
    {
        if (measureIndex <= firstVisibleMeasure ||
            measure.KeyFifths is not { } newFifths)
        {
            return 0;
        }

        int glyphCount = GetKeyChangeGlyphs(previousKeyFifths, newFifths).Count;
        return KeyChangeLeftMargin + (glyphCount * GetKeyChangeSpacing(glyphCount, visibleMeasureCount)) + KeyChangeRightGap;
    }

    private static double GetKeyChangeSpacing(int glyphCount, int visibleMeasureCount)
    {
        double measureWidth = (GrandStaffLayout.ScoreX1 - GrandStaffLayout.ScoreX0) / visibleMeasureCount;
        double availableWidth = (measureWidth * KeyChangeMaxMeasureFraction) - KeyChangeLeftMargin - KeyChangeRightGap;
        return glyphCount == 0 ? KeySignatureXSpacing : Math.Min(KeySignatureXSpacing, availableWidth / glyphCount);
    }

    /// <summary>
    /// The new signature's glyphs at each visible measure that changes the key (never the window's first measure, whose
    /// key opens the system): naturals cancelling what the old key no longer carries, then the new accidentals.
    /// </summary>
    private static void AddKeyChangeGlyphs(
        ICollection<GrandStaffGlyph> glyphs,
        Score score,
        IReadOnlyList<int> keyFifthsByMeasure,
        IReadOnlyDictionary<int, ScoreNotationMeasureLayout> notationMeasureLayouts,
        int firstVisibleMeasure,
        int lastMeasureIndexExclusive,
        int visibleMeasureCount)
    {
        for (int measureIndex = firstVisibleMeasure + 1; measureIndex < lastMeasureIndexExclusive; measureIndex++)
        {
            if (score.Measures[measureIndex].KeyFifths is not { } newFifths)
            {
                continue;
            }

            var changeGlyphs = GetKeyChangeGlyphs(keyFifthsByMeasure[measureIndex - 1], newFifths);
            double spacing = GetKeyChangeSpacing(changeGlyphs.Count, visibleMeasureCount);
            double measureStartX = notationMeasureLayouts[measureIndex].StartX;
            for (int glyphIndex = 0; glyphIndex < changeGlyphs.Count; glyphIndex++)
            {
                var (text, isSharp, orderIndex) = changeGlyphs[glyphIndex];
                AddKeySignatureAccidental(
                    glyphs,
                    text,
                    isSharp,
                    orderIndex,
                    measureStartX + KeyChangeLeftMargin + (glyphIndex * spacing));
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

    private static void AddKeySignatureGlyphs(ICollection<GrandStaffGlyph> glyphs, int keyFifths)
    {
        bool isSharp = keyFifths > 0;
        for (int index = 0; index < Math.Abs(keyFifths); index++)
        {
            AddKeySignatureAccidental(glyphs, isSharp ? "♯" : "♭", isSharp, index, KeySignatureX0 + (index * KeySignatureXSpacing));
        }
    }

    private static void AddKeySignatureAccidental(
        ICollection<GrandStaffGlyph> glyphs,
        string text,
        bool isSharp,
        int orderIndex,
        double x)
    {
        foreach (Staff staff in signatureStaves)
        {
            var offsets = (staff, isSharp) switch
            {
                (Staff.Treble, true) => trebleSharpOffsets,
                (Staff.Bass, true) => bassSharpOffsets,
                (Staff.Treble, false) => trebleFlatOffsets,
                _ => bassFlatOffsets,
            };
            double bottomLineY = staff == Staff.Treble
                ? GrandStaffLayout.TrebleLineYs[0]
                : GrandStaffLayout.BassLineYs[0];
            glyphs.Add(new GrandStaffGlyph(
                text,
                x,
                GrandStaffLayout.SeparateStaffY(
                    bottomLineY + (offsets[orderIndex] * GrandStaffLayout.DiatonicStep),
                    staff),
                GrandStaffGlyphKind.KeySignature,
                KeySignatureHeightInStaffSpaces
                    * GrandStaffLayout.GrandStaffVerticalScale
                    * (GrandStaffLayout.TrebleLineYs[1] - GrandStaffLayout.TrebleLineYs[0])));
        }
    }

    private static void AddTimeSignatureGlyphs(
        ICollection<GrandStaffGlyph> glyphs,
        TimeSignature timeSignature,
        double x)
    {
        foreach (Staff staff in signatureStaves)
        {
            var staffLines = staff == Staff.Treble ? GrandStaffLayout.TrebleLineYs : GrandStaffLayout.BassLineYs;
            glyphs.Add(new GrandStaffGlyph(
                timeSignature.Numerator.ToString(CultureInfo.InvariantCulture),
                x,
                GrandStaffLayout.SeparateStaffY(staffLines[3], staff),
                GrandStaffGlyphKind.TimeSignature,
                TimeSignatureHeightInStaffSpaces * GrandStaffLayout.GrandStaffVerticalScale * (staffLines[1] - staffLines[0])));
            glyphs.Add(new GrandStaffGlyph(
                timeSignature.BeatNoteValue.Denominator.ToString(CultureInfo.InvariantCulture),
                x,
                GrandStaffLayout.SeparateStaffY(staffLines[1], staff),
                GrandStaffGlyphKind.TimeSignature,
                TimeSignatureHeightInStaffSpaces * GrandStaffLayout.GrandStaffVerticalScale * (staffLines[1] - staffLines[0])));
        }
    }

    internal static GrandStaffScene FitToSelectedOctave(GrandStaffScene scene, int selectedOctave) =>
        FitToSelectedOctave([scene], selectedOctave)[0];

    /// <summary>
    /// Fits several scenes to one shared vertical range: the staves plus every note, label, tie and selected-octave C
    /// of all of them, so scenes shown together (the live grand staff's two rows) are scaled and placed identically.
    /// The scale is capped at <see cref="MaximumFitScale"/> so a fitted staff is never larger than an unfitted score row's;
    /// the content stays centered in the view, so a smaller scale leaves its slack evenly above and below.
    /// </summary>
    internal static GrandStaffScene[] FitToSelectedOctave(IReadOnlyList<GrandStaffScene> scenes, int selectedOctave)
    {
        var yValues = new List<double>();
        foreach (var scene in scenes)
        {
            foreach (var line in scene.Lines)
            {
                yValues.Add(line.Y0);
                yValues.Add(line.Y1);
            }

            yValues.AddRange(scene.Glyphs.Select(glyph => glyph.Y));
            yValues.AddRange(scene.Notes.Select(note => note.Y));
            yValues.AddRange(scene.Notes.Select(note => note.LabelY).OfType<double>());
            foreach (var band in scene.Bands)
            {
                yValues.Add(band.Y0);
                yValues.Add(band.Y1);
            }

            foreach (var tie in scene.Ties)
            {
                yValues.Add(tie.Y0);
                yValues.Add(tie.Y1);
            }

            foreach (var slur in scene.Slurs)
            {
                yValues.Add(slur.Y0);
                yValues.Add(slur.Y1);
            }

            foreach (var arpeggioMark in scene.ArpeggioMarks)
            {
                yValues.Add(arpeggioMark.Y0);
                yValues.Add(arpeggioMark.Y1);
            }
        }

        for (int octave = selectedOctave; octave <= selectedOctave + 1; octave++)
        {
            var position = GrandStaffLayout.GetLivePosition(new Pitch(NoteLetter.C, 0, octave));
            yValues.Add(GrandStaffLayout.SeparateStaffY(position.Y, position.Staff));
            yValues.AddRange(position.LedgerLineYs.Select(y => GrandStaffLayout.SeparateStaffY(y, position.Staff)));
        }

        double margin = GrandStaffLayout.DiatonicStep * 2;
        double sourceY0 = yValues.Min() - margin;
        double sourceY1 = yValues.Max() + margin;
        double yScale = Math.Min((ViewY1 - ViewY0) / (sourceY1 - sourceY0), MaximumFitScale);
        double sourceCenterY = (sourceY0 + sourceY1) / 2;
        double viewCenterY = (ViewY0 + ViewY1) / 2;
        double MapY(double y) =>
            viewCenterY + ((y - sourceCenterY) * yScale);

        return scenes
            .Select(scene => new GrandStaffScene(
                scene.Lines.Select(line => line with { Y0 = MapY(line.Y0), Y1 = MapY(line.Y1) }).ToArray(),
                scene.Glyphs.Select(glyph => glyph with
                {
                    Y = MapY(glyph.Y),
                    Height = glyph.Height * yScale,
                }).ToArray(),
                scene.Notes.Select(note => note with
                {
                    Y = MapY(note.Y),
                    StemEndY = note.StemEndY.HasValue ? MapY(note.StemEndY.Value) : null,
                    LabelY = note.LabelY.HasValue ? MapY(note.LabelY.Value) : null,
                }).ToArray(),
                scene.ShouldClipNotesAtClefs)
            {
                Beams = scene.Beams.Select(beam => beam with { Y0 = MapY(beam.Y0), Y1 = MapY(beam.Y1) }).ToArray(),
                Ties = scene.Ties.Select(tie => tie with { Y0 = MapY(tie.Y0), Y1 = MapY(tie.Y1) }).ToArray(),
                Bands = scene.Bands.Select(band => band with { Y0 = MapY(band.Y0), Y1 = MapY(band.Y1) }).ToArray(),
                Slurs = scene.Slurs.Select(slur => slur with { Y0 = MapY(slur.Y0), Y1 = MapY(slur.Y1) }).ToArray(),
                ArpeggioMarks = scene.ArpeggioMarks
                    .Select(mark => mark with { Y0 = MapY(mark.Y0), Y1 = MapY(mark.Y1) })
                    .ToArray(),
                VerticalFitScale = scene.VerticalFitScale * yScale,
            })
            .ToArray();
    }

    private static NoteValue GetNearestLiveNoteValue(
        TimeSpan duration,
        TimeSignature timeSignature,
        Tempo tempo) =>
        supportedLiveNoteValues.MinBy(noteValue =>
            Math.Abs((MusicalTime.ToDuration(noteValue, timeSignature, tempo) - duration).Ticks));

    private static string GetAccidentalGlyph(int alter) => alter switch
    {
        -2 => "𝄫",
        -1 => "♭",
        1 => "♯",
        2 => "𝄪",
        _ => string.Empty,
    };

    // "●" (not the visually lighter "•") and ">" both measure a normal, letter-like bounding
    // box height in canvas.js's dynamic glyph-sizing math, unlike "–" (an en dash, tenuto's mark)
    // — see the minimumMeasuredHeight comment in canvas.js's drawGlyph for why that still needs a
    // defensive clamp rather than a "just pick a well-behaved character" fix alone.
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
        ScoreOrnament.Mordent => "𝆜",
        ScoreOrnament.InvertedMordent => "𝆝",
        ScoreOrnament.Shake => "𝆖",
        _ => throw new ArgumentOutOfRangeException(nameof(ornament), ornament, message: null),
    };

    /// <summary>The individual values set in a flags enum, lowest first; none when it is null.</summary>
    private static IEnumerable<TFlags> GetSetFlags<TFlags>(TFlags? flags)
        where TFlags : struct, Enum =>
        flags is { } value
            ? Enum.GetValues<TFlags>().Where(flag => value.HasFlag(flag))
            : [];

    private static string GetAccidentalGlyph(ScoreAccidental accidental) => accidental switch
    {
        ScoreAccidental.Natural => "♮",
        ScoreAccidental.Sharp => "♯",
        ScoreAccidental.Flat => "♭",
        ScoreAccidental.DoubleSharp => "𝄪",
        ScoreAccidental.SharpSharp => "♯♯",
        ScoreAccidental.DoubleFlat => "𝄫",
        _ => throw new ArgumentOutOfRangeException(nameof(accidental), accidental, message: null),
    };

    /// <summary>The glyph drawn left of a note, or <see langword="null"/> for none: the score's own accidental if it states
    /// one, else the one the pitch needs against the key signature.</summary>
    private static string? GetNoteAccidentalGlyph(ScoreNote note, int keyFifths) =>
        note.Accidental is { } accidental
            ? GetAccidentalGlyph(accidental)
            : GetScoreAccidentalGlyph(note.Pitch, keyFifths);

    private static string? GetScoreAccidentalGlyph(Pitch pitch, int keyFifths)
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
