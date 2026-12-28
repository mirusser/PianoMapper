namespace PianoMapper.Web.Rendering;

public sealed record GrandStaffScene(
    IReadOnlyList<GrandStaffLine> Lines,
    IReadOnlyList<GrandStaffGlyph> Glyphs,
    IReadOnlyList<GrandStaffNote> Notes,
    bool ShouldClipNotesAtClefs = false) : IPianoCanvasScene
{
    public PianoCanvasSceneKind Kind => PianoCanvasSceneKind.GrandStaff;

    public IReadOnlyList<GrandStaffBeam> Beams { get; init; } = [];

    public IReadOnlyList<GrandStaffTie> Ties { get; init; } = [];

    public IReadOnlyList<GrandStaffBand> Bands { get; init; } = [];

    public IReadOnlyList<GrandStaffSlur> Slurs { get; init; } = [];

    public IReadOnlyList<GrandStaffArpeggioMark> ArpeggioMarks { get; init; } = [];

    public IReadOnlyList<GrandStaffEndingBracket> EndingBrackets { get; init; } = [];

    public IReadOnlyList<GrandStaffTupletBracket> TupletBrackets { get; init; } = [];

    public IReadOnlyList<GrandStaffDirection> Directions { get; init; } = [];

    public IReadOnlyList<GrandStaffLengthBar> LengthBars { get; init; } = [];

    public IReadOnlyList<GrandStaffHeadShift> HeadShifts { get; init; } = [];

    public IReadOnlyList<GrandStaffGraceGroup> GraceGroups { get; init; } = [];

    /// <summary>
    /// The uniform vertical fit applied to this scene. The live canvas uses this to add enough height to retain the
    /// normal on-screen staff-space size when ledger notes require a fitted scene.
    /// </summary>
    public double VerticalFitScale { get; init; } = 1;

    internal LiveGrandStaffRowParts? LiveParts { get; init; }
}
