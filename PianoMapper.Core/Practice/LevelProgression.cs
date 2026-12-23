using PianoMapper.Music;

namespace PianoMapper.Practice;

/// <summary>
/// A guided path as a pure function of the history and the static catalog: which levels are passed, which is next,
/// and at what tempo. It only recommends (it never locks a level) and has no UI or storage dependency.
/// </summary>
public static class LevelProgression
{
    private const double PercentTolerance = 1e-9;

    public static LevelProgressionReport Evaluate(
        SightReadingHistory history,
        PracticeExerciseKind path = PracticeExerciseKind.NoteReading,
        LevelProgressionRules? rules = null)
    {
        ArgumentNullException.ThrowIfNull(history);
        rules ??= LevelProgressionRules.Default;
        IReadOnlyList<ExerciseLevel> catalog = ExerciseLevelCatalog.GetLevels(path);
        ILookup<ExerciseLevel?, SightReadingSessionSummary> runsByLevel = history.Runs.ToLookup(FindLevel);
        var evaluations = catalog.Select(level => Evaluate(runsByLevel[level].ToArray(), level, rules)).ToArray();

        int firstUnpassed = Array.FindIndex(evaluations, evaluation => !evaluation.IsPassed);
        bool allPassed = firstUnpassed < 0;
        int recommendedIndex = allPassed ? catalog.Count - 1 : firstUnpassed;

        var levels = new LevelProgress[catalog.Count];
        for (int index = 0; index < catalog.Count; index++)
        {
            LevelEvaluation evaluation = evaluations[index];
            LevelStatus status = evaluation.IsPassed
                ? LevelStatus.Passed
                : index == recommendedIndex
                    ? LevelStatus.Recommended
                    : evaluation.MatchingSessionCount > 0 ? LevelStatus.InProgress : LevelStatus.NotTried;
            levels[index] = new LevelProgress(
                catalog[index],
                status,
                evaluation.Window,
                evaluation.AveragePitchPercent,
                evaluation.AverageTimingCleanPercent,
                evaluation.RecommendedTempo);
        }

        return new LevelProgressionReport(
            levels,
            new LevelRecommendation(catalog[recommendedIndex], evaluations[recommendedIndex].RecommendedTempo),
            allPassed);
    }

    /// <summary>
    /// The runs that decide where the learner stands on every level, whatever was practised since: its latest ones, and the
    /// ones that passed it. Evaluating these alone gives the same levels passed as evaluating every run.
    /// </summary>
    internal static IEnumerable<SightReadingSessionSummary> SelectDecidingRuns(IEnumerable<SightReadingSessionSummary> newestFirst)
    {
        LevelProgressionRules rules = LevelProgressionRules.Default;
        return newestFirst
            .ToLookup(FindLevel)
            .Where(level => level.Key is not null)
            .SelectMany(level =>
            {
                SightReadingSessionSummary[] matching = level.ToArray();
                return matching.Take(rules.RequiredSessions).Union(FindPassingRow(matching, level.Key!, rules));
            });
    }

    /// <summary>The latest <see cref="LevelProgressionRules.RequiredSessions"/> runs in a row that all pass, or none.</summary>
    private static SightReadingSessionSummary[] FindPassingRow(
        SightReadingSessionSummary[] matchingNewestFirst,
        ExerciseLevel level,
        LevelProgressionRules rules)
    {
        int inARow = 0;
        for (int index = 0; index < matchingNewestFirst.Length; index++)
        {
            inARow = Passes(matchingNewestFirst[index], level, rules) ? inARow + 1 : 0;
            if (inARow == rules.RequiredSessions)
            {
                return matchingNewestFirst[(index + 1 - inARow)..(index + 1)];
            }
        }

        return [];
    }

    private static LevelEvaluation Evaluate(
        SightReadingSessionSummary[] matching,
        ExerciseLevel level,
        LevelProgressionRules rules)
    {
        LevelRun[] window = matching
            .Take(rules.RequiredSessions)
            .Select(entry => new LevelRun(entry, Passes(entry, level, rules)))
            .ToArray();
        return new LevelEvaluation(
            matching.Length,
            window,
            FindPassingRow(matching, level, rules).Length > 0,
            window.Length == 0 ? null : window.Average(run => PitchPercent(run.Session)),
            window.Length == 0 || !level.IsTimed ? null : window.Average(run => TimingCleanPercent(run.Session)),
            level is NoteReadingLevel { IsTimed: true } timed ? RecommendTempo(matching, timed, rules) : null);
    }

    /// <summary>The level the run is an attempt at, or null when it is not one of any.</summary>
    private static ExerciseLevel? FindLevel(SightReadingSessionSummary run) =>
        ExerciseLevelCatalog.GetLevels(run.GetKind()).FirstOrDefault(level => level.Matches(run));

    private static bool Passes(SightReadingSessionSummary entry, ExerciseLevel level, LevelProgressionRules rules) =>
        PitchPercent(entry) >= rules.MinimumPitchFirstTryPercent - PercentTolerance &&
        (!level.IsTimed || TimingCleanPercent(entry) >= rules.MinimumTimingCleanPercent - PercentTolerance);

    private static double PitchPercent(SightReadingSessionSummary entry) => entry.PitchFirstTryPercent() ?? 0;

    /// <summary>A timed session that never recorded its timing mistakes cannot show it was on time, so it counts as none.</summary>
    private static double TimingCleanPercent(SightReadingSessionSummary entry) => entry.TimingCleanPercent() ?? 0;

    private static double CleanPercent(SightReadingSessionSummary entry) =>
        100.0 * entry.FirstTryCorrectCount / entry.PromptCount;

    /// <summary>
    /// Steps the tempo down from the latest session after <see cref="LevelProgressionRules.StruggleSessionCount"/>
    /// struggling sessions in a row; otherwise one step above the tempo of the latest passing session; with no pass
    /// yet it stays where the learner last played (or at the level's start tempo with no sessions).
    /// </summary>
    private static int RecommendTempo(
        SightReadingSessionSummary[] matchingNewestFirst,
        NoteReadingLevel level,
        LevelProgressionRules rules)
    {
        int maximum = level.MaximumTempoPulsesPerMinute!.Value;
        SightReadingSessionSummary[] withTempo = matchingNewestFirst
            .Where(entry => entry.TempoBeatsPerMinute is not null)
            .ToArray();
        if (withTempo.Length == 0)
        {
            return level.StartTempoPulsesPerMinute!.Value;
        }

        int latestTempo = withTempo[0].TempoBeatsPerMinute!.Value;
        SightReadingSessionSummary[] recent = withTempo.Take(rules.StruggleSessionCount).ToArray();
        if (recent.Length == rules.StruggleSessionCount &&
            recent.All(entry => CleanPercent(entry) < rules.StruggleBelowPercent))
        {
            return Math.Max(SightReadingExerciseOptions.MinimumTempoPulsesPerMinute, latestTempo - rules.TempoStepPulses);
        }

        SightReadingSessionSummary? lastPassing = withTempo.FirstOrDefault(entry => Passes(entry, level, rules));
        return lastPassing is not null
            ? Math.Min(maximum, lastPassing.TempoBeatsPerMinute!.Value + rules.TempoStepPulses)
            : Math.Clamp(latestTempo, SightReadingExerciseOptions.MinimumTempoPulsesPerMinute, maximum);
    }

    private sealed record LevelEvaluation(
        int MatchingSessionCount,
        LevelRun[] Window,
        bool IsPassed,
        double? AveragePitchPercent,
        double? AverageTimingCleanPercent,
        int? RecommendedTempo);
}
