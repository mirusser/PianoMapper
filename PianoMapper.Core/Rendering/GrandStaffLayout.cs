using PianoMapper.Music;

namespace PianoMapper.Rendering;

public static class GrandStaffLayout
{
    private const double BeatComparisonTolerance = 0.000000001;

    public const float DiatonicStep = 0.045f;
    public const float MiddleCY = (PianoRollLayout.BandY0 + PianoRollLayout.BandY1) / 2f;
    // The first measure starts here: left of it are the clef, the key signature and the time signature, which took twice
    // this room (0.36) until it was halved; mostly empty space, since that room grows with the canvas width and they do not.
    public const float ScoreX0 = -0.74f;
    public const float ScoreX1 = 0.96f;
    public const int DefaultVisibleMeasureCount = 5;

    // Grand-staff annotation/notation geometry policy. These match the Canvas 2D notehead and
    // beam/stem proportions in wwwroot/js/canvas.js.
    public const double GrandStaffVerticalScale = 0.82;
    // Canvas scene Y grows upward. Move the full grand-staff system down to reserve headroom for
    // notation above the treble staff, including octave-shift guides and high ledger notes. That fits about three
    // ledger lines; a score window that reaches further (a C7 has five) is moved, or shrunk, to fit by the web
    // project's GrandStaffVerticalFit, which leaves every window that already fits exactly as placed here.
    private const double GrandStaffVerticalOffset = -0.12;
    // An octave (3.5 staff spaces), as in the music-theory book (figure 4.2.1, p. 18).
    public const double StemLength = DiatonicStep * GrandStaffVerticalScale * 7;
    // The gap between the staves holds the treble staff's low notes and note names and, since fingering moved above
    // each staff, the bass fingering lane too. Each staff sits one diatonic step further from the centre than it did
    // (6 steps before): 3.8 px each, so 7.5 px more gap, at the 240 px minimum score canvas. That keeps a high bass
    // note's lane off a low treble note's name; the treble top stays inside the headroom reserved above it.
    public const double StaffSeparationOffset = DiatonicStep * 7;
    public const double NoteLabelOffsetBelowStaff = DiatonicStep * 5;
    // Five rendered diatonic steps keep 16 px labels separate at the minimum 15 rem score-canvas height.
    public const double LabelRowSeparation = DiatonicStep * GrandStaffVerticalScale * 5;
    // Fingering numbers sit in one row above their staff's notation (see GrandStaffSceneBuilder), centred on the row in a
    // 15 px font. The row is 2.5 rendered steps (9.4 px at the 240 px minimum score canvas) above the highest notation of
    // its measure: half a digit's ink height (about 6 px) plus air.
    public const double FingeringRowClearance = DiatonicStep * GrandStaffVerticalScale * 2.5;
    public const double AnnotationBandPadding = DiatonicStep * GrandStaffVerticalScale;
    public const double AnnotationNotationGap = DiatonicStep * GrandStaffVerticalScale;
    // Below this fraction of LabelRowSeparation, compressed stacked label rows (e.g. a 3-note chord) are
    // considered too tight to render at full size — see GetAnnotationRows and GrandStaffSceneBuilder.IsLabelStackSevere.
    public const double MinimumLegibleLabelRowSeparationRatio = 0.75;
    // The smallest a note name may get, as canvas.js's noteLabelMinimumFitScale: below it the staves move apart instead.
    public const double MinimumLabelScale = 0.5;
    public const double NoteHeadHalfHeightInStaffSpaces = 0.4;
    // Engraved stems are 2.5 staff spaces or longer, and a little shorter at most under a slanted beam.
    public const double MinimumStemLengthInStaffSpaces = 2;
    // One without a beam is 3.5 long, longer to keep clear of other notation, or as long as it takes to reach the middle line.
    private const double MaximumOrdinaryStemLengthInStaffSpaces = 8;
    public const double NotationStrokePaddingInStaffSpaces = 0.25;
    public const double FermataHeightInStaffSpaces = 1.6;
    public const double FermataClearanceInStaffSpaces = 0.75;
    public const double PointGlyphClearanceInStaffSpaces = 0.75;

    public const double StaccatoHeightInStaffSpaces = 0.4;

    private const int TrebleBottomDiatonicIndex = 30; // E4
    private const int BassBottomDiatonicIndex = 18; // G2
    private const float TrebleBottomY = MiddleCY + (2 * DiatonicStep);
    private const float BassBottomY = MiddleCY - (10 * DiatonicStep);

    public static IReadOnlyList<float> TrebleLineYs { get; } = BuildLineYs(TrebleBottomY);

    public static IReadOnlyList<float> BassLineYs { get; } = BuildLineYs(BassBottomY);

    public static StaffPlacement GetLivePosition(Pitch pitch) =>
        GetPosition(pitch, pitch.MidiNumber >= 60 ? Staff.Treble : Staff.Bass);

    public static Pitch GetNotatedPitch(ScoreNote note) =>
        note.SoundingOctavesAboveNotated == 0
            ? note.Pitch
            : new Pitch(
                note.Pitch.Letter,
                note.Pitch.Alter,
                note.Pitch.Octave - note.SoundingOctavesAboveNotated);

    public static float MapTimeToX(TimeSpan time, TimeSpan now) =>
        PianoRollLayout.MapTimeToX(time.TotalSeconds, now.TotalSeconds);

    public static float? GetLiveNoteX(TimeSpan startTime, TimeSpan endTime, TimeSpan now)
    {
        var windowStart = now - TimeSpan.FromSeconds(PianoRollLayout.RollingWindowSeconds);
        return endTime < windowStart ? null : MapTimeToX(startTime, now);
    }

    public static float MapScoreOnsetToX(
        int measureIndex,
        double beatOffset,
        TimeSignature timeSignature,
        int firstVisibleMeasure,
        int visibleMeasureCount = DefaultVisibleMeasureCount)
    {
        double relativeMeasure = measureIndex - firstVisibleMeasure + (beatOffset / timeSignature.Numerator);
        return ScoreX0 + (float)(relativeMeasure / visibleMeasureCount * (ScoreX1 - ScoreX0));
    }

    /// <summary>
    /// Maps an imported score onset into a displayed window. An implicit pickup consumes only its actual fraction of a
    /// normal measure, leaving the rest of the system width available to the following full measures. A stored measure
    /// longer than the score's notated measure is compressed into one normal measure width, so every selected measure
    /// still fits the configured score window.
    /// </summary>
    public static float MapScoreOnsetToX(
        Score score,
        int measureIndex,
        double beatOffset,
        int firstVisibleMeasure,
        int visibleMeasureCount = DefaultVisibleMeasureCount)
    {
        ArgumentNullException.ThrowIfNull(score);
        ArgumentOutOfRangeException.ThrowIfNegative(measureIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(firstVisibleMeasure);
        if (measureIndex > score.Measures.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(measureIndex));
        }

        if (firstVisibleMeasure > score.Measures.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(firstVisibleMeasure));
        }

        int beatsPerMeasure = score.TimeSignature.Numerator;
        double relativeBeats = GetDisplayedMeasureStartBeats(score, measureIndex, beatsPerMeasure) -
            GetDisplayedMeasureStartBeats(score, firstVisibleMeasure, beatsPerMeasure);

        if (measureIndex < score.Measures.Count)
        {
            ScoreMeasure measure = score.Measures[measureIndex];
            relativeBeats += GetDisplayedBeatOffset(measure, beatOffset, beatsPerMeasure);
        }

        return ScoreX0 + (float)(relativeBeats / score.TimeSignature.Numerator / visibleMeasureCount * (ScoreX1 - ScoreX0));
    }

    private static double GetDisplayedMeasureLengthInBeats(ScoreMeasure measure, int beatsPerMeasure) =>
        Math.Min(measure.LengthInBeats ?? beatsPerMeasure, beatsPerMeasure);

    private static double GetDisplayedMeasureStartBeats(Score score, int measureIndex, int beatsPerMeasure)
    {
        double startBeats = 0;
        for (int index = 0; index < measureIndex; index++)
        {
            startBeats += GetDisplayedMeasureLengthInBeats(score.Measures[index], beatsPerMeasure);
        }

        return startBeats;
    }

    private static double GetDisplayedBeatOffset(ScoreMeasure measure, double beatOffset, int beatsPerMeasure)
    {
        double actualLength = measure.LengthInBeats ?? beatsPerMeasure;
        double displayedLength = GetDisplayedMeasureLengthInBeats(measure, beatsPerMeasure);
        return actualLength > beatsPerMeasure
            ? Math.Clamp(beatOffset, 0, actualLength) * displayedLength / actualLength
            : beatOffset;
    }

    public static int GetLiveCurrentMeasure(
        TimeSpan currentTime,
        TimeSignature timeSignature,
        Tempo tempo)
    {
        double currentBeat = MusicalTime.DurationToBeats(currentTime, tempo);
        return Math.Max(0, (int)Math.Floor(currentBeat / timeSignature.Numerator));
    }

    public static int GetLiveFirstVisibleMeasure(
        TimeSpan currentTime,
        TimeSignature timeSignature,
        Tempo tempo) =>
        GetLiveCurrentMeasure(currentTime, timeSignature, tempo)
        / DefaultVisibleMeasureCount * DefaultVisibleMeasureCount;

    public static LiveNoteLayout? GetLiveNoteLayout(
        Pitch pitch,
        TimeSpan startTime,
        TimeSpan endTime,
        TimeSpan currentTime,
        TimeSignature timeSignature,
        Tempo tempo)
    {
        var segments = GetLiveNoteSegmentLayouts(
            pitch,
            startTime,
            endTime,
            currentTime,
            timeSignature,
            tempo);
        if (segments.Count == 0)
        {
            return null;
        }

        return new LiveNoteLayout(
            segments[0].X,
            segments[^1].DurationEndX,
            segments[0].Position);
    }

    public static IReadOnlyList<LiveNoteSegmentLayout> GetLiveNoteSegmentLayouts(
        Pitch pitch,
        TimeSpan startTime,
        TimeSpan endTime,
        TimeSpan currentTime,
        TimeSignature timeSignature,
        Tempo tempo) =>
        GetLiveNoteSegmentLayouts(
            pitch,
            startTime,
            endTime,
            GetLiveFirstVisibleMeasure(currentTime, timeSignature, tempo),
            timeSignature,
            tempo);

    /// <summary>
    /// The part of a live note that falls inside the window starting at <paramref name="firstVisibleMeasure"/>, which a
    /// two-row live grand staff chooses per row instead of following the current time.
    /// </summary>
    public static IReadOnlyList<LiveNoteSegmentLayout> GetLiveNoteSegmentLayouts(
        Pitch pitch,
        TimeSpan startTime,
        TimeSpan endTime,
        int firstVisibleMeasure,
        TimeSignature timeSignature,
        Tempo tempo)
    {
        double windowStartBeat = firstVisibleMeasure * timeSignature.Numerator;
        double windowEndBeat = (firstVisibleMeasure + DefaultVisibleMeasureCount) * timeSignature.Numerator;
        double startBeat = MusicalTime.DurationToBeats(startTime, tempo);
        double endBeat = Math.Max(startBeat, MusicalTime.DurationToBeats(endTime, tempo));
        double visibleStartBeat = Math.Max(startBeat, windowStartBeat);
        double visibleEndBeat = Math.Min(endBeat, windowEndBeat);
        if (visibleEndBeat - visibleStartBeat <= BeatComparisonTolerance)
        {
            return [];
        }

        var position = GetLivePosition(pitch);
        var segments = new List<LiveNoteSegmentLayout>();
        double segmentStartBeat = visibleStartBeat;
        while (visibleEndBeat - segmentStartBeat > BeatComparisonTolerance)
        {
            int measureIndex = (int)Math.Floor(segmentStartBeat / timeSignature.Numerator);
            double measureEndBeat = (measureIndex + 1) * timeSignature.Numerator;
            double segmentEndBeat = Math.Min(visibleEndBeat, measureEndBeat);
            segments.Add(new LiveNoteSegmentLayout(
                MapAbsoluteBeatToScoreX(segmentStartBeat, timeSignature, firstVisibleMeasure),
                MapAbsoluteBeatToScoreX(segmentEndBeat, timeSignature, firstVisibleMeasure),
                segmentStartBeat,
                segmentEndBeat,
                position,
                HasIncomingTie: startBeat < segmentStartBeat - BeatComparisonTolerance,
                HasOutgoingTie: endBeat > segmentEndBeat + BeatComparisonTolerance));
            segmentStartBeat = segmentEndBeat;
        }

        return segments;
    }

    public static IReadOnlyList<GridLine> GetLiveMeasureGridLines(
        TimeSpan now,
        TimeSignature timeSignature,
        Tempo tempo) =>
        GetLiveMeasureGridLines(
            now,
            timeSignature,
            tempo,
            GetLiveFirstVisibleMeasure(now, timeSignature, tempo));

    /// <summary>
    /// The grid of the window starting at <paramref name="firstVisibleMeasure"/>. The cursor line is included only
    /// while the current beat lies inside that window, so of two live rows only one carries it.
    /// </summary>
    public static IReadOnlyList<GridLine> GetLiveMeasureGridLines(
        TimeSpan now,
        TimeSignature timeSignature,
        Tempo tempo,
        int firstVisibleMeasure)
    {
        var lines = new List<GridLine>();

        foreach (float barlineX in GetScoreBarlineXs(firstVisibleMeasure, firstVisibleMeasure + DefaultVisibleMeasureCount))
        {
            lines.Add(new GridLine(barlineX, GridLineKind.Barline));
        }

        int visibleBeatCount = DefaultVisibleMeasureCount * timeSignature.Numerator;
        for (int beatIndex = 1; beatIndex < visibleBeatCount; beatIndex++)
        {
            if (beatIndex % timeSignature.Numerator == 0)
            {
                continue;
            }

            double absoluteBeat = (firstVisibleMeasure * timeSignature.Numerator) + beatIndex;
            float beatX = MapAbsoluteBeatToScoreX(absoluteBeat, timeSignature, firstVisibleMeasure);
            lines.Add(new GridLine(beatX, GridLineKind.Beat));
        }

        double currentBeat = MusicalTime.DurationToBeats(now, tempo);
        double windowStartBeat = firstVisibleMeasure * timeSignature.Numerator;
        double windowEndBeat = windowStartBeat + (DefaultVisibleMeasureCount * timeSignature.Numerator);
        if (currentBeat >= windowStartBeat && currentBeat < windowEndBeat)
        {
            lines.Add(new GridLine(
                MapAbsoluteBeatToScoreX(currentBeat, timeSignature, firstVisibleMeasure),
                GridLineKind.Cursor));
        }

        return lines;
    }

    public static ScoreNoteLayout? GetScoreNoteLayout(
        ScoreNote note,
        TimeSignature timeSignature,
        int firstVisibleMeasure,
        int visibleMeasureCount = DefaultVisibleMeasureCount)
    {
        if (note.MeasureIndex < firstVisibleMeasure || note.MeasureIndex >= firstVisibleMeasure + visibleMeasureCount)
        {
            return null;
        }

        var position = GetPosition(GetNotatedPitch(note), note.Staff);
        var stemDirection = ResolveStemDirection(note.StemDirection, position);
        return new ScoreNoteLayout(
            MapScoreOnsetToX(note.MeasureIndex, note.BeatOffset, timeSignature, firstVisibleMeasure, visibleMeasureCount),
            position,
            note.NoteValue.Denominator <= 2 ? NoteHeadStyle.Hollow : NoteHeadStyle.Filled,
            stemDirection,
            HasStem: note.NoteValue.Denominator != 1,
            HasDot: note.NoteValue.Dots > 0,
            FlagCount: note.NoteValue.Denominator switch
            {
                8 => 1,
                16 => 2,
                32 => 3,
                64 => 4,
                128 => 5,
                _ => 0,
            });
    }

    public static ScoreNoteLayout? GetScoreNoteLayout(
        Score score,
        ScoreNote note,
        int firstVisibleMeasure,
        int visibleMeasureCount = DefaultVisibleMeasureCount)
    {
        ArgumentNullException.ThrowIfNull(score);
        ArgumentNullException.ThrowIfNull(note);
        if (note.MeasureIndex < firstVisibleMeasure || note.MeasureIndex >= firstVisibleMeasure + visibleMeasureCount)
        {
            return null;
        }

        var position = GetPosition(GetNotatedPitch(note), note.Staff);
        var stemDirection = ResolveStemDirection(note.StemDirection, position);
        return new ScoreNoteLayout(
            MapScoreOnsetToX(score, note.MeasureIndex, note.BeatOffset, firstVisibleMeasure, visibleMeasureCount),
            position,
            note.NoteValue.Denominator <= 2 ? NoteHeadStyle.Hollow : NoteHeadStyle.Filled,
            stemDirection,
            HasStem: note.NoteValue.Denominator != 1,
            HasDot: note.NoteValue.Dots > 0,
            FlagCount: note.NoteValue.Denominator switch
            {
                8 => 1,
                16 => 2,
                32 => 3,
                64 => 4,
                128 => 5,
                _ => 0,
            });
    }

    public static IReadOnlyList<float> GetScoreBarlineXs(
        int firstVisibleMeasure,
        int measureCount,
        int visibleMeasureCount = DefaultVisibleMeasureCount)
    {
        int visibleMeasures = Math.Min(visibleMeasureCount, Math.Max(0, measureCount - firstVisibleMeasure));
        return Enumerable.Range(0, visibleMeasures + 1)
            .Select(boundary => boundary == visibleMeasureCount
                ? ScoreX1
                : ScoreX0 + (boundary * (ScoreX1 - ScoreX0) / visibleMeasureCount))
            .ToArray();
    }

    public static IReadOnlyList<float> GetScoreBarlineXs(
        Score score,
        int firstVisibleMeasure,
        int visibleMeasureCount = DefaultVisibleMeasureCount)
    {
        ArgumentNullException.ThrowIfNull(score);

        int visibleMeasures = Math.Min(visibleMeasureCount, Math.Max(0, score.Measures.Count - firstVisibleMeasure));
        return Enumerable.Range(0, visibleMeasures + 1)
            .Select(boundary => MapScoreOnsetToX(
                score,
                firstVisibleMeasure + boundary,
                beatOffset: 0,
                firstVisibleMeasure,
                visibleMeasureCount))
            .ToArray();
    }

    public static float MapAbsoluteBeatToScoreX(
        double absoluteBeat,
        TimeSignature timeSignature,
        int firstVisibleMeasure)
    {
        int measureIndex = (int)Math.Floor(absoluteBeat / timeSignature.Numerator);
        double beatOffset = absoluteBeat - (measureIndex * timeSignature.Numerator);
        return MapScoreOnsetToX(measureIndex, beatOffset, timeSignature, firstVisibleMeasure);
    }

    public static StaffPosition GetStaffPosition(Pitch pitch, Staff staff)
    {
        int bottomIndex = staff == Staff.Treble ? TrebleBottomDiatonicIndex : BassBottomDiatonicIndex;
        int diatonicOffset = pitch.DiatonicIndex - bottomIndex;
        return new StaffPosition(staff, diatonicOffset, BuildLedgerLineOffsets(diatonicOffset));
    }

    public static StaffPlacement GetPosition(Pitch pitch, Staff staff)
    {
        float bottomY = staff == Staff.Treble ? TrebleBottomY : BassBottomY;
        var position = GetStaffPosition(pitch, staff);
        float y = bottomY + (position.DiatonicOffset * DiatonicStep);
        var ledgerLineYs = position.LedgerLineOffsets
            .Select(offset => bottomY + (offset * DiatonicStep))
            .ToArray();
        return new StaffPlacement(position, y, ledgerLineYs, pitch.Alter != 0);
    }

    public static StemDirection GetStemDirection(StaffPlacement position)
    {
        var staffLines = position.Staff == Staff.Treble ? TrebleLineYs : BassLineYs;
        return position.Y < staffLines[2] ? StemDirection.Up : StemDirection.Down;
    }

    private static StemDirection ResolveStemDirection(
        ScoreStemDirection? scoreDirection,
        StaffPlacement position) =>
        scoreDirection switch
        {
            ScoreStemDirection.Up => StemDirection.Up,
            ScoreStemDirection.Down => StemDirection.Down,
            null => GetStemDirection(position),
            _ => throw new ArgumentOutOfRangeException(nameof(scoreDirection), scoreDirection, message: null),
        };

    private static IReadOnlyList<float> BuildLineYs(float bottomY) =>
        Enumerable.Range(0, 5)
            .Select(line => bottomY + (line * 2 * DiatonicStep))
            .ToArray();

    private static IReadOnlyList<int> BuildLedgerLineOffsets(int pitchOffset)
    {
        const int topLineOffset = 8;
        var ledgerLineOffsets = new List<int>();

        for (int ledgerOffset = -2; ledgerOffset >= pitchOffset; ledgerOffset -= 2)
        {
            ledgerLineOffsets.Add(ledgerOffset);
        }

        for (int ledgerOffset = topLineOffset + 2; ledgerOffset <= pitchOffset; ledgerOffset += 2)
        {
            ledgerLineOffsets.Add(ledgerOffset);
        }

        return ledgerLineOffsets;
    }

    /// <summary>
    /// Offsets a single-staff Y (from <see cref="GetPosition"/>, where treble and bass overlap
    /// around <see cref="MiddleCY"/>) into grand-staff scene space, where the two staves are
    /// pulled apart by <see cref="StaffSeparationOffset"/> and the whole system is scaled by
    /// <see cref="GrandStaffVerticalScale"/>. A score window can raise its treble staff
    /// <paramref name="trebleLift"/> scene units higher still, to widen the gap between the staves.
    /// </summary>
    public static double SeparateStaffY(double y, Staff staff, double trebleLift = 0) =>
        ((y + (staff == Staff.Treble ? StaffSeparationOffset : -StaffSeparationOffset))
        * GrandStaffVerticalScale) + GrandStaffVerticalOffset + (staff == Staff.Treble ? trebleLift : 0);

    public static double GetRenderedStaffSpace(Staff staff)
    {
        IReadOnlyList<float> staffLines = staff == Staff.Treble ? TrebleLineYs : BassLineYs;
        return GrandStaffVerticalScale * (staffLines[1] - staffLines[0]);
    }

    /// <summary>
    /// Converts MusicXML's <c>stem/@default-y</c>, measured in tenths of an interline space from
    /// the top staff line, into this renderer's separated grand-staff coordinate system. Null when the end was measured from
    /// another staff or clef than the drawn one: the note is drawn on the other staff, or its stem would end at its own head,
    /// on the wrong side of it or far past where an unbeamed stem ends.
    /// </summary>
    public static double? GetImportedStemEndY(ScoreNote note, Staff staff, double trebleLift = 0)
    {
        ArgumentNullException.ThrowIfNull(note);
        if (note.StemEndYInTenths is not { } endYInTenths || note.Staff != staff)
        {
            return null;
        }

        IReadOnlyList<float> staffLines = staff == Staff.Treble ? TrebleLineYs : BassLineYs;
        double staffSpace = staffLines[1] - staffLines[0];
        double y = staffLines[^1] + ((endYInTenths / 10) * staffSpace);
        double rise = y - GetPosition(GetNotatedPitch(note), staff).Y;
        double? length = note.StemDirection switch
        {
            ScoreStemDirection.Up => rise,
            ScoreStemDirection.Down => -rise,
            _ => null,
        };
        double lengthToMiddleLine = Math.Abs(y - rise - staffLines[2]);
        double longestLength = Math.Max(
            MaximumOrdinaryStemLengthInStaffSpaces * staffSpace,
            lengthToMiddleLine + staffSpace);
        bool isBeamed = note.Beams.Count > 0 || note.BeamState != BeamState.None;
        if (length < MinimumStemLengthInStaffSpaces * staffSpace || (!isBeamed && length > longestLength))
        {
            return null;
        }

        return SeparateStaffY(y, staff, trebleLift);
    }

    public static double GetStaffBottomLineY(Staff staff) =>
        staff == Staff.Treble ? TrebleLineYs[0] : BassLineYs[0];

    public static double GetStaffLabelY(Staff staff, double trebleLift = 0) =>
        SeparateStaffY(GetStaffBottomLineY(staff) - NoteLabelOffsetBelowStaff, staff, trebleLift);

    public static double GetFermataY(
        ScoreFermata fermata,
        double noteY,
        ScoreNoteLayout layout,
        double? beamStemEndY,
        double trebleLift = 0) =>
        GetOuterGlyphY(
            fermata == ScoreFermata.Upright,
            noteY,
            layout,
            beamStemEndY,
            FermataClearanceInStaffSpaces,
            trebleLift);

    /// <summary>
    /// Y for a point-glyph notation (articulation, ornament, accidental-mark) that has no
    /// MusicXML orientation of its own (unlike <see cref="ScoreFermata"/>'s explicit
    /// upright/inverted type) — always placed above the note, outside its stem/beam, using the
    /// same outer-clearance placement as <see cref="GetFermataY"/>.
    /// </summary>
    public static double GetPointGlyphY(
        double noteY,
        ScoreNoteLayout layout,
        double? beamStemEndY,
        double trebleLift = 0) =>
        GetOuterGlyphY(isUpright: true, noteY, layout, beamStemEndY, PointGlyphClearanceInStaffSpaces, trebleLift);

    /// <summary>
    /// Places a staccato dot on the notehead side of the stem, one staff space from its note, or half a space further when a
    /// line (one of the staff's or one of the note's ledger lines) is there.
    /// </summary>
    public static double GetStaccatoY(double noteY, Staff staff, StemDirection direction, double trebleLift = 0)
    {
        IReadOnlyList<float> staffLines = staff == Staff.Treble ? TrebleLineYs : BassLineYs;
        double staffSpace = GetRenderedStaffSpace(staff);
        double topLine = SeparateStaffY(staffLines[^1], staff, trebleLift);
        int halfSpacesFromTop = (int)Math.Round((noteY - topLine) / (staffSpace / 2));
        int sign = direction == StemDirection.Up ? -1 : 1;
        int dotHalfSpacesFromTop = halfSpacesFromTop + (2 * sign);
        int bottomLine = -2 * (staffLines.Count - 1);
        bool isOnLine = dotHalfSpacesFromTop % 2 == 0 &&
            dotHalfSpacesFromTop >= Math.Min(bottomLine, halfSpacesFromTop) &&
            dotHalfSpacesFromTop <= Math.Max(0, halfSpacesFromTop);
        return noteY + (sign * (isOnLine ? 1.5 : 1.0) * staffSpace);
    }

    /// <summary>
    /// Where a stem without a written end ends: an octave from its note, or at the staff's middle line when its note is further
    /// off the staff than that.
    /// </summary>
    public static double GetUsualStemEndY(double noteY, Staff staff, StemDirection direction, double trebleLift = 0)
    {
        double middleY = SeparateStaffY((staff == Staff.Treble ? TrebleLineYs : BassLineYs)[2], staff, trebleLift);
        return direction == StemDirection.Up
            ? Math.Max(noteY + StemLength, middleY)
            : Math.Min(noteY - StemLength, middleY);
    }

    /// <summary>Whether a note is on a line (the staff's or a ledger line) rather than in a space.</summary>
    public static bool IsOnLine(StaffPlacement position) => position.DiatonicPosition.DiatonicOffset % 2 == 0;

    private static double GetOuterGlyphY(
        bool isUpright,
        double noteY,
        ScoreNoteLayout layout,
        double? beamStemEndY,
        double clearanceInStaffSpaces,
        double trebleLift)
    {
        IReadOnlyList<float> staffLines = layout.Position.Staff == Staff.Treble ? TrebleLineYs : BassLineYs;
        double staffEdgeY = SeparateStaffY(
            isUpright ? staffLines[^1] : staffLines[0],
            layout.Position.Staff,
            trebleLift);
        double outerY = isUpright
            ? Math.Max(noteY, staffEdgeY)
            : Math.Min(noteY, staffEdgeY);
        if (beamStemEndY.HasValue)
        {
            outerY = isUpright
                ? Math.Max(outerY, beamStemEndY.Value)
                : Math.Min(outerY, beamStemEndY.Value);
        }
        else if (layout.HasStem)
        {
            double stemEndY = noteY + (layout.StemDirection == StemDirection.Up ? StemLength : -StemLength);
            outerY = isUpright
                ? Math.Max(outerY, stemEndY)
                : Math.Min(outerY, stemEndY);
        }

        double direction = isUpright ? 1 : -1;
        return outerY + (direction * clearanceInStaffSpaces * GetRenderedStaffSpace(layout.Position.Staff));
    }

    public static double GetNotationBottomY(
        Staff staff,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        IReadOnlyDictionary<ScoreNote, (StemDirection Direction, double StemEndY, int BeamCount)> beamOverrides,
        double trebleLift = 0)
    {
        IReadOnlyList<float> staffLines = staff == Staff.Treble ? TrebleLineYs : BassLineYs;
        double minimumY = SeparateStaffY(staffLines[0], staff, trebleLift);
        double renderedStaffSpace = GrandStaffVerticalScale * (staffLines[1] - staffLines[0]);
        double noteHeadHalfHeight = renderedStaffSpace * NoteHeadHalfHeightInStaffSpaces;
        double strokePadding = renderedStaffSpace * NotationStrokePaddingInStaffSpaces;

        foreach (var (note, layout) in visibleNotes.Where(item => item.Layout.Position.Staff == staff))
        {
            double noteY = SeparateStaffY(layout.Position.Y, staff, trebleLift);
            minimumY = Math.Min(minimumY, noteY - noteHeadHalfHeight);
            foreach (float ledgerLineY in layout.Position.LedgerLineYs)
            {
                double renderedLedgerY = SeparateStaffY(ledgerLineY, staff, trebleLift);
                minimumY = Math.Min(minimumY, renderedLedgerY);
            }

            double? stemEndY = null;
            if (layout.HasStem)
            {
                if (beamOverrides.TryGetValue(note, out var beamOverride))
                {
                    stemEndY = beamOverride.StemEndY;
                }
                else
                {
                    stemEndY = GetImportedStemEndY(note, staff, trebleLift) ??
                        noteY + (layout.StemDirection == StemDirection.Up ? StemLength : -StemLength);
                }

                // A cross-staff beam's stem that ends on the other staff is not this staff's notation.
                if (staff == Staff.Bass || stemEndY.Value > SeparateStaffY(BassLineYs[^1], Staff.Bass))
                {
                    minimumY = Math.Min(minimumY, stemEndY.Value - strokePadding);
                }
            }

            if (note.Fermata == ScoreFermata.Inverted)
            {
                double fermataY = GetFermataY(note.Fermata.Value, noteY, layout, stemEndY, trebleLift);
                minimumY = Math.Min(
                    minimumY,
                    fermataY - (FermataHeightInStaffSpaces * renderedStaffSpace / 2) - strokePadding);
            }

            if (note.Articulation is { } articulation && articulation.HasFlag(ScoreArticulation.Staccato))
            {
                StemDirection direction = beamOverrides.TryGetValue(note, out var staccatoBeam)
                    ? staccatoBeam.Direction : layout.StemDirection;
                double staccatoY = GetStaccatoY(noteY, staff, direction, trebleLift);
                minimumY = Math.Min(minimumY,
                    staccatoY - (StaccatoHeightInStaffSpaces * renderedStaffSpace / 2) - strokePadding);
            }
        }

        return minimumY;
    }

    /// <summary>
    /// The row each note's name takes among the names of the notes that start with it on its staff, from the highest note
    /// down. With <paramref name="namesRepeatsOnce"/> a pitch written again on the same staff in the same measure has no
    /// row (null), so its room goes to the other names.
    /// </summary>
    public static int?[] GetLabelRowIndexes(
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        bool namesRepeatsOnce = false)
    {
        var rowIndexes = new int?[visibleNotes.Count];
        IEnumerable<(ScoreNote Note, ScoreNoteLayout Layout, int Index)> namedNotes = visibleNotes
            .Select((item, index) => (item.Note, item.Layout, Index: index));
        if (namesRepeatsOnce)
        {
            namedNotes = namedNotes
                .GroupBy(item => (item.Note.MeasureIndex, item.Layout.Position.Staff, item.Note.Pitch))
                .Select(notes => notes.MinBy(item => item.Note.BeatOffset));
        }

        var simultaneousNotes = namedNotes
            .GroupBy(item => (
                item.Note.MeasureIndex,
                item.Note.BeatOffset,
                item.Layout.Position.Staff));

        foreach (var notes in simultaneousNotes)
        {
            int rowIndex = 0;
            foreach (var note in notes
                         .OrderByDescending(item => item.Note.Pitch.MidiNumber)
                         .ThenBy(item => item.Index))
            {
                rowIndexes[note.Index] = rowIndex;
                rowIndex++;
            }
        }

        return rowIndexes;
    }

    public static int GetLabelRowCount(
        Staff staff,
        IReadOnlyList<(ScoreNote Note, ScoreNoteLayout Layout)> visibleNotes,
        IReadOnlyList<int?> labelRowIndexes)
    {
        int rowCount = 0;
        for (int noteIndex = 0; noteIndex < visibleNotes.Count; noteIndex++)
        {
            if (visibleNotes[noteIndex].Layout.Position.Staff == staff && labelRowIndexes[noteIndex] is { } rowIndex)
            {
                rowCount = Math.Max(rowCount, rowIndex + 1);
            }
        }

        return rowCount;
    }

    /// <summary>
    /// Where a staff's note-name rows sit below its notation (<paramref name="notationBottomY"/>), and the band behind
    /// them. <paramref name="floorY"/> is the lowest Y the rows may reach — in practice, a small margin above the next
    /// staff down (only meaningful for the treble staff, since only its downward-growing rows can run into the staff
    /// below; bass has nothing below it to protect, so its caller passes null). Several *stacked* label rows from
    /// simultaneous notes (e.g. a chord) can push the lowest one past a tight fixed gap between the two staff systems,
    /// most visibly at the smallest clamped canvas height.
    ///
    /// Single row (labelRowCount &lt;= 1): nothing to compress.
    ///
    /// Stacked rows (labelRowCount &gt; 1): if the rows, at their normal fixed spacing, would already reach past floorY,
    /// their spacing compresses (via <see cref="AnnotationRows.EffectiveLabelRowSeparation"/>, which
    /// <see cref="GrandStaffSceneBuilder"/> must use instead of the raw <see cref="LabelRowSeparation"/> constant when
    /// placing each note's own label) just enough to keep the lowest one at or above the floor. Once compression drops
    /// below <see cref="MinimumLegibleLabelRowSeparationRatio"/> of normal spacing, the builder also shrinks the label
    /// font by the same ratio so the rows stay legibly separated.
    ///
    /// The band encloses the rows' text, not just their Y: a label hangs below its row's Y by about one
    /// <see cref="LabelRowSeparation"/>, and the floor keeps that bottom edge off the staff below.
    /// Fingering is not part of these rows: it sits above its staff.
    ///
    /// Every guard is a no-op whenever there's already enough room: rows only move when they would otherwise reach the
    /// floor.
    /// </summary>
    public static AnnotationRows GetAnnotationRows(
        double notationBottomY,
        int labelRowCount,
        double? floorY = null)
    {
        if (labelRowCount <= 0)
        {
            return default;
        }

        double firstRowY = notationBottomY - AnnotationNotationGap - AnnotationBandPadding;

        // Compress the per-row label spacing only enough to keep the lowest stacked label row from crossing
        // floorY — e.g. a two- or three-note chord's label stack. A single row (the overwhelmingly common case)
        // never compresses, since there's nothing to compress between just one row.
        double effectiveLabelRowSeparation = LabelRowSeparation;
        if (labelRowCount > 1 && floorY is { } labelFloor)
        {
            double naturalLowestLabelY = firstRowY - ((labelRowCount - 1) * LabelRowSeparation);
            if (naturalLowestLabelY < labelFloor)
            {
                effectiveLabelRowSeparation = Math.Max(0, (firstRowY - labelFloor) / (labelRowCount - 1));
            }
        }

        double lowestLabelY = firstRowY - ((labelRowCount - 1) * effectiveLabelRowSeparation);
        double bandY0 = lowestLabelY - LabelRowSeparation;
        double bandY1 = firstRowY + AnnotationBandPadding;
        return new AnnotationRows(firstRowY, bandY0, bandY1, effectiveLabelRowSeparation);
    }
}

/// <summary>
/// Where a staff's note labels sit, and the vertical band that encloses them, in grand-staff
/// scene space. Empty (all-null) when the staff has none.
/// </summary>
public readonly record struct AnnotationRows(
    double? LabelY,
    double? BandY0,
    double? BandY1,
    double EffectiveLabelRowSeparation = GrandStaffLayout.LabelRowSeparation);
