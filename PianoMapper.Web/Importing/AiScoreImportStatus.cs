using PianoMapper.Scores;

namespace PianoMapper.Web.Importing;

internal static class AiScoreImportStatus
{
    private const string CheckTheScore = "Check the score against your image or PDF; accuracy is not guaranteed.";

    internal static string Describe(AiScoreImportResult result) => result.Status switch
    {
        ScoreImageAiStatus.Improved => $"AI changes: {result.Summary} {CheckTheScore}",
        ScoreImageAiStatus.PartiallyImproved => "The AI review made some changes but could not make others, so this " +
            $"version is still incomplete. AI changes: {result.Summary} Make the changes listed below by hand. {CheckTheScore}",
        ScoreImageAiStatus.NoChanges => $"The AI review suggested no changes, so only the original was saved. {CheckTheScore}",
        ScoreImageAiStatus.Unavailable => "AI improvement is unavailable. The original was saved.",
        ScoreImageAiStatus.ImprovementFailed when result.ManualFixes.Count > 0 =>
            "The AI review found only changes it cannot make, so only the original was saved. Make the changes listed " +
            $"below by hand. {CheckTheScore}",
        // The server's own reason, for example that the learner's credit ran out during the review.
        ScoreImageAiStatus.ImprovementFailed => result.Summary,
        ScoreImageAiStatus.ValidationFailed => "AI corrections could not be validated. The original was saved.",
        ScoreImageAiStatus.TimedOut => "The AI review timed out. The original was saved.",
        ScoreImageAiStatus.PersistenceFailed => "The original is available in this session, but saving could not be confirmed.",
        ScoreImageAiStatus.PreviouslyDeleted => "A previously saved version was deleted; it was not recreated.",
        _ => "The AI image import did not return a usable result.",
    };
}
