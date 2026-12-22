namespace PianoMapper.Scores;

/// <param name="ManualFixes">
/// The changes the AI review found but could not make, each naming its place, for the learner to make by hand. Present
/// for <see cref="ScoreImageAiStatus.PartiallyImproved"/>, possible for <see cref="ScoreImageAiStatus.ImprovementFailed"/>
/// and empty otherwise. They are the model's descriptions, not validated edits.
/// </param>
public sealed record ScoreImageAiResult(
    ScoreImageAiStatus Status,
    byte[]? Original,
    byte[]? Improved,
    Guid? OriginalId,
    Guid? ImprovedId,
    string Summary,
    IReadOnlyList<string> ManualFixes)
{
    /// <summary>What the recognizer may have read wrong in the version that opens, the improved one if there is one.</summary>
    public IReadOnlyList<string> ImportWarnings { get; init; } = [];

    /// <summary>
    /// What was left of the learner's OpenRouter credit limit in US dollars when the import started, before this review;
    /// null when the key has no limit.
    /// </summary>
    public decimal? LimitRemaining { get; init; }
}
