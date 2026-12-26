namespace PianoMapper.Web.Rendering;

/// <summary>
/// The part of a score's grand-staff scene that stays the same for a given
/// (score, visible measure window) combination. See <see cref="GrandStaffSceneBuilder.BuildStaticScoreParts"/> and
/// <see cref="GrandStaffSceneBuilder.ComposeScore"/>. Every Y in it is already placed by
/// <paramref name="VerticalFit"/>; whatever is drawn over it (the cursor, held notes) maps its own Y through the same fit.
/// </summary>
internal readonly record struct GrandStaffStaticScoreParts(
    IReadOnlyList<GrandStaffLine> Lines,
    IReadOnlyList<GrandStaffGlyph> Glyphs,
    IReadOnlyList<GrandStaffNote> Notes,
    IReadOnlyList<int?> NoteAccidentalGlyphIndexes,
    IReadOnlyList<GrandStaffBeam> Beams,
    IReadOnlyList<GrandStaffBand> Bands,
    double? TrebleAnnotationLabelY,
    double? BassAnnotationLabelY,
    IReadOnlyList<GrandStaffSlur> Slurs,
    IReadOnlyList<GrandStaffArpeggioMark> ArpeggioMarks,
    IReadOnlyList<GrandStaffTie> Ties,
    IReadOnlyList<GrandStaffEndingBracket> EndingBrackets,
    ScoreTimingIndex Timing,
    IReadOnlyDictionary<int, ScoreNotationMeasureLayout> NotationMeasureLayouts,
    GrandStaffVerticalFit VerticalFit)
{
    internal IReadOnlyList<GrandStaffLengthBar> LengthBars { get; init; } = [];

    internal IReadOnlyList<GrandStaffHeadShift> HeadShifts { get; init; } = [];

    internal IReadOnlyList<GrandStaffTupletBracket> TupletBrackets { get; init; } = [];

    internal IReadOnlyList<GrandStaffDirection> Directions { get; init; } = [];

    internal IReadOnlyList<GrandStaffGraceGroup> GraceGroups { get; init; } = [];

    /// <summary>The octave-shift lines of the row, which a key nobody wrote reads under too.</summary>
    internal IReadOnlyList<GrandStaffOctaveShift> OctaveShifts { get; init; } = [];

    /// <summary>
    /// How far, in scene units before <see cref="VerticalFit"/>, the row raises its treble staff over its usual place
    /// (<see cref="GrandStaffLayout.SeparateStaffY"/>), which whatever is drawn over the staff must stand on too.
    /// </summary>
    internal double TrebleLift { get; init; }
}
