namespace PianoMapper.Web.Rendering;

/// <summary>
/// The practice cursor, held notes, and feedback colors that can change within a score window.
/// </summary>
public sealed record GrandStaffScoreOverlay(
    GrandStaffLine? Cursor,
    IReadOnlyList<GrandStaffNote> Notes,
    IReadOnlyList<GrandStaffLine> LedgerLines)
{
    internal static GrandStaffScoreOverlay Empty { get; } = new(null, [], []);

    public IReadOnlyList<ScoreNoteFeedback> Feedback { get; init; } = [];
}
