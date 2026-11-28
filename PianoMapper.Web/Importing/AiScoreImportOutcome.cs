namespace PianoMapper.Web.Importing;

/// <param name="Selection">The version to open, or null when nothing usable came back.</param>
/// <param name="Status">The line shown to the learner.</param>
/// <param name="HasFailed">True when the request itself failed, so the image can also go to the alternate recognizer.</param>
/// <param name="ManualFixes">The changes the AI review could not make, listed for the learner to make by hand.</param>
internal sealed record AiScoreImportOutcome(
    ScoreImportSelection? Selection, string Status, bool HasFailed, IReadOnlyList<string> ManualFixes);
