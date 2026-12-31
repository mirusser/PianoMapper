namespace Pianoer.Practice;

/// <summary>A guided path as the history sees it: every level's standing and the one recommendation.</summary>
/// <param name="AllLevelsPassed">True once every level is passed; the recommendation then stays on the last level.</param>
public sealed record LevelProgressionReport(
    IReadOnlyList<LevelProgress> Levels,
    LevelRecommendation Recommended,
    bool AllLevelsPassed)
{
    public int PassedLevelCount { get; } = Levels.Count(progress => progress.Status == LevelStatus.Passed);

    /// <summary>The level that is passed here and was not in <paramref name="before"/>, or null.</summary>
    public ExerciseLevel? FindNewlyPassed(LevelProgressionReport before)
    {
        ArgumentNullException.ThrowIfNull(before);
        return Levels
            .Where((progress, index) =>
                progress.Status == LevelStatus.Passed && before.Levels[index].Status != LevelStatus.Passed)
            .FirstOrDefault()?.Level;
    }
}
