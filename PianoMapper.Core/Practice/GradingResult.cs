namespace PianoMapper.Practice;

public sealed record GradingResult(
    IReadOnlyList<GradedEvent> Events,
    GradingSummary Summary)
{
    /// <summary>The keys played for grace notes, which <see cref="Events"/> and <see cref="Summary"/> leave out.</summary>
    public IReadOnlyList<GradedGraceNote> GraceNotes { get; init; } = [];
}
