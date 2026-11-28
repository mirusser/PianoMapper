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
    IReadOnlyList<string> ManualFixes);
