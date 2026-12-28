namespace PianoMapper.Web.Rendering;

/// <summary>The row's shared staff, signatures and ties, and its independently reusable measure scenes.</summary>
internal sealed record LiveGrandStaffRowParts(GrandStaffScene Base, IReadOnlyList<GrandStaffScene> Measures)
{
    internal GrandStaffScene Compose() => new(
        [.. Base.Lines, .. Measures.SelectMany(measure => measure.Lines)],
        [.. Base.Glyphs, .. Measures.SelectMany(measure => measure.Glyphs)],
        [.. Measures.SelectMany(measure => measure.Notes)],
        ShouldClipNotesAtClefs: true)
    {
        Ties = Base.Ties,
        Bands = Base.Bands,
        HeadShifts = [.. Measures.SelectMany(measure => measure.HeadShifts)],
        VerticalFitScale = Base.VerticalFitScale,
        LiveParts = this,
    };
}
