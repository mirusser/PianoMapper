using PianoMapper.Practice;

namespace PianoMapper.Web.Practice;

/// <summary>
/// Every value the page derives from the learner's <see cref="SightReadingHistory"/>: the Progress card's figures, the
/// guided paths, the weak notes, and the note mastery that steers exercise generation. All of it is computed once, when
/// the views are built, so the page (which re-renders on every key press) only reads it, and builds new views when the
/// history changes.
/// </summary>
internal sealed class ProgressViews
{
    private ProgressViews(SightReadingHistory history, TimeProvider timeProvider)
    {
        NoteMasteryWeakestFirst = history.ComputeNoteMasteryWeakestFirst();
        WeakNotes = SightReadingInsights.GetWeakNotes(NoteMasteryWeakestFirst);
        DrillAvailability = WeakNoteDrill.GetAvailability(WeakNotes);
        Paths = Enum.GetValues<PracticeExerciseKind>().ToDictionary(path => path, path => LevelProgression.Evaluate(history, path));
        LeastRecentPath = Paths.Keys.MinBy(path => GetLastPractised(history, path));
        LevelProgressionReport reading = Paths[PracticeExerciseKind.NoteReading];
        RecommendedReadingDescription = SightReadingLabels.DescribeLevelProgress(
            reading.Levels.First(progress => progress.Level == reading.Recommended.Level));
        Card = ProgressCardBuilder.Build(history, Paths, NoteMasteryWeakestFirst, WeakNotes, timeProvider);
    }

    /// <summary>The views of a history with no sessions, for before anything has loaded.</summary>
    internal static ProgressViews Empty { get; } = Build(SightReadingHistory.Empty, TimeProvider.System);

    /// <summary>What the Progress card shows, besides the guided paths in <see cref="Paths"/>.</summary>
    internal ProgressCardView Card { get; }

    /// <summary>Every note (by pitch and staff) with enough attempts to rank, weakest first: what generation adapts to.</summary>
    internal IReadOnlyList<NoteMastery> NoteMasteryWeakestFirst { get; }

    /// <summary>The weak notes a drill can practise, worst first. The Progress card shows the first of them.</summary>
    internal IReadOnlyList<NoteMastery> WeakNotes { get; }

    /// <summary>Whether <see cref="WeakNotes"/> can be drilled. A drill sets up what it needs, so only the notes decide.</summary>
    internal DrillAvailability DrillAvailability { get; }

    /// <summary>Where the learner stands on every guided path.</summary>
    internal IReadOnlyDictionary<PracticeExerciseKind, LevelProgressionReport> Paths { get; }

    /// <summary>
    /// The path whose kind of exercise was practised longest ago, or never, which the page opens on. Several that were never
    /// practised come in the order of the enum, so a new learner starts with reading.
    /// </summary>
    internal PracticeExerciseKind LeastRecentPath { get; }

    /// <summary>The reason line for the level the Reading path recommends next.</summary>
    internal string RecommendedReadingDescription { get; }

    /// <param name="timeProvider">The learner's clock, which decides what is today and yesterday.</param>
    internal static ProgressViews Build(SightReadingHistory history, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(timeProvider);
        return new ProgressViews(history, timeProvider);
    }

    private static DateTimeOffset GetLastPractised(SightReadingHistory history, PracticeExerciseKind path) =>
        history.Runs.FirstOrDefault(run => run.GetKind() == path)?.CompletedAt ?? DateTimeOffset.MinValue;
}
