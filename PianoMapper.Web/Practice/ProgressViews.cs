using PianoMapper.Practice;

namespace PianoMapper.Web.Practice;

/// <summary>
/// Every value the page derives from the learner's <see cref="SightReadingHistory"/>: the Progress card's figures, the
/// guided path, the weak notes, and the note mastery that steers exercise generation. All of it is computed once, when
/// the views are built, so the page (which re-renders on every key press) only reads it, and builds new views when the
/// history changes.
/// </summary>
internal sealed class ProgressViews
{
    private ProgressViews(SightReadingHistory history, TimeProvider timeProvider)
    {
        NoteMasteryWeakestFirst = history.ComputeNoteMasteryWeakestFirst();
        WeakNotes = SightReadingInsights.GetWeakNotes(NoteMasteryWeakestFirst);
        Ladder = LevelProgression.Evaluate(history);
        RecommendedExerciseDescription = SightReadingLabels.DescribeLevelProgress(
            Ladder.Levels.First(progress => progress.Level == Ladder.Recommended.Level));
        Card = ProgressCardBuilder.Build(history, Ladder, NoteMasteryWeakestFirst, WeakNotes, timeProvider);
    }

    /// <summary>The views of a history with no sessions, for before anything has loaded.</summary>
    internal static ProgressViews Empty { get; } = Build(SightReadingHistory.Empty, TimeProvider.System);

    /// <summary>What the Progress card shows, besides the guided path in <see cref="Ladder"/>.</summary>
    internal ProgressCardView Card { get; }

    /// <summary>Every note (by pitch and staff) with enough attempts to rank, weakest first: what generation adapts to.</summary>
    internal IReadOnlyList<NoteMastery> NoteMasteryWeakestFirst { get; }

    /// <summary>The weak notes a drill can practise, worst first. The Progress card shows the first of them.</summary>
    internal IReadOnlyList<NoteMastery> WeakNotes { get; }

    internal LevelProgressionReport Ladder { get; }

    /// <summary>The reason line for the level the guided path recommends next.</summary>
    internal string RecommendedExerciseDescription { get; }

    /// <param name="timeProvider">The learner's clock, which decides what is today and yesterday.</param>
    internal static ProgressViews Build(SightReadingHistory history, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(timeProvider);
        return new ProgressViews(history, timeProvider);
    }
}
