using PianoMapper.Scores;
using PianoMapper.Web.Importing;

namespace PianoMapper.Tests.UnitTests;

public sealed class AiScoreImportStatusTests
{
    [Theory]
    [InlineData(ScoreImageAiStatus.Improved, "Check the score")]
    [InlineData(ScoreImageAiStatus.PartiallyImproved, "still incomplete")]
    [InlineData(ScoreImageAiStatus.NoChanges, "only the original was saved")]
    [InlineData(ScoreImageAiStatus.Unavailable, "original was saved")]
    [InlineData(ScoreImageAiStatus.ValidationFailed, "original was saved")]
    [InlineData(ScoreImageAiStatus.TimedOut, "timed out")]
    [InlineData(ScoreImageAiStatus.PersistenceFailed, "saving could not be confirmed")]
    [InlineData(ScoreImageAiStatus.PreviouslyDeleted, "deleted")]
    public void Describe_ImportState_ExplainsTheResult(ScoreImageAiStatus status, string expected)
    {
        var result = new AiScoreImportResult(status, null, null, null, null, "One pitch corrected.",
            status == ScoreImageAiStatus.PartiallyImproved ? ["Part P1, measure 1: Remove the slur."] : []);

        Assert.Contains(expected, AiScoreImportStatus.Describe(result), StringComparison.OrdinalIgnoreCase);
    }

    // The server says why the review failed, for example that the learner's OpenRouter credit ran out during it.
    [Theory]
    [InlineData("AI improvement failed. The original was saved.")]
    [InlineData("Your OpenRouter credit ran out during the AI review. The original was saved.")]
    public void Describe_ImprovementFailed_GivesTheServersReason(string summary)
    {
        var result = new AiScoreImportResult(ScoreImageAiStatus.ImprovementFailed, null, null, null, null, summary, []);

        Assert.Equal(summary, AiScoreImportStatus.Describe(result));
    }

    [Fact]
    public void Describe_PartiallyImproved_NamesTheAppliedChangesAndPointsToTheManualFixes()
    {
        var result = new AiScoreImportResult(ScoreImageAiStatus.PartiallyImproved, null, null, null, null,
            "Part P1, measure 1, event 2: fingering 1 → 3.", ["Part P1, measure 1: Remove the slur."]);

        string status = AiScoreImportStatus.Describe(result);

        Assert.Contains("Part P1, measure 1, event 2: fingering 1 → 3.", status, StringComparison.Ordinal);
        Assert.Contains("by hand", status, StringComparison.Ordinal);
        Assert.Contains("not guaranteed", status, StringComparison.Ordinal);
    }

    [Fact]
    public void Describe_ImprovementFailedWithManualFixes_SaysOnlyTheOriginalWasSavedAndPointsToTheFixes()
    {
        var result = new AiScoreImportResult(ScoreImageAiStatus.ImprovementFailed, null, null, null, null,
            "No changes proposed.", ["Part P1, measure 1: Remove the triplet."]);

        string status = AiScoreImportStatus.Describe(result);

        Assert.Contains("only the original was saved", status, StringComparison.Ordinal);
        Assert.Contains("by hand", status, StringComparison.Ordinal);
    }
}
