namespace PianoMapper.Practice;

/// <summary>One level's standing, from the latest sessions that match it.</summary>
/// <param name="LastRuns">The latest matching sessions, newest first, at most as many as passing the level takes.</param>
/// <param name="AveragePitchPercent">Average pitch first-try rate over the window; null when there are no matching sessions.</param>
/// <param name="AverageTimingCleanPercent">Average timing-clean rate over the window; null for untimed levels or no sessions.</param>
/// <param name="RecommendedTempoPulsesPerMinute">The tempo to practise at next; null for untimed levels.</param>
public sealed record LevelProgress(
    ExerciseLevel Level,
    LevelStatus Status,
    IReadOnlyList<LevelRun> LastRuns,
    double? AveragePitchPercent,
    double? AverageTimingCleanPercent,
    int? RecommendedTempoPulsesPerMinute)
{
    public int WindowSessionCount => LastRuns.Count;
}
