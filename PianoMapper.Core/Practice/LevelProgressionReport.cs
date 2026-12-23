namespace PianoMapper.Practice;

/// <summary>A guided path as the history sees it: every level's standing and the one recommendation.</summary>
/// <param name="AllLevelsPassed">True once every level is passed; the recommendation then stays on the last level.</param>
public sealed record LevelProgressionReport(
    IReadOnlyList<LevelProgress> Levels,
    LevelRecommendation Recommended,
    bool AllLevelsPassed)
{
    public int PassedLevelCount { get; } = Levels.Count(progress => progress.Status == LevelStatus.Passed);
}
