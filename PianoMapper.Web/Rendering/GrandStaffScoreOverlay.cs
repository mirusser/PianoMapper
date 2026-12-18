namespace PianoMapper.Web.Rendering;

/// <summary>
/// The practice cursor, held notes, played bars, wrong keys, and feedback colors that can change within a score window.
/// </summary>
public sealed record GrandStaffScoreOverlay(
    GrandStaffLine? Cursor,
    IReadOnlyList<GrandStaffNote> Notes,
    IReadOnlyList<GrandStaffLine> LedgerLines)
{
    internal static GrandStaffScoreOverlay Empty { get; } = new(null, [], []);

    public IReadOnlyList<ScoreNoteFeedback> Feedback { get; init; } = [];

    /// <summary>The keys pressed in timed practice, drawn over the notation they are compared with.</summary>
    public IReadOnlyList<GrandStaffPlayedBar> PlayedBars { get; init; } = [];

    /// <summary>The length bars that fill with the learner's keys in an exercise that waits for them.</summary>
    public IReadOnlyList<GrandStaffLengthBarFill> LengthBarFills { get; init; } = [];

    /// <summary>The wrong keys note checking shows beside the note they were graded against, until the next key.</summary>
    public IReadOnlyList<GrandStaffWrongKey> WrongKeys { get; init; } = [];
}
