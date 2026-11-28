using PianoMapper.Scores;

namespace PianoMapper.Server.Persistence;

/// <summary>
/// What an AI image import saved. The ids stay after either score is deleted, so a retry can tell it was deleted.
/// <paramref name="ImprovedId"/> is set exactly when <paramref name="Status"/> is <see cref="ScoreImageAiStatus.Improved"/>
/// or <see cref="ScoreImageAiStatus.PartiallyImproved"/>.
/// </summary>
/// <param name="ManualFixes">
/// The changes the review could not make, for the learner to make by hand: present for a partial improvement, possible
/// for a failed one, and empty otherwise.
/// </param>
internal sealed record ScoreImportRecord(
    Guid OriginalId, Guid? ImprovedId, ScoreImageAiStatus Status, string Summary, IReadOnlyList<string> ManualFixes);
