using PianoMapper.Music;
using PianoMapper.Practice;

namespace PianoMapper.Web.Practice;

/// <summary>
/// Reads from the exercise history which notes are weak and how the learner habitually plays a wrong key. Pure and
/// history-only: nothing new is stored for it.
/// </summary>
public static class SightReadingInsights
{
    /// <summary>A note is weak from this weakness score up (one first-try miss in five).</summary>
    public const double WeakNoteThreshold = 0.2;

    /// <summary>A wrong-key pattern must have happened this many times before it is called a habit.</summary>
    public const int MinimumHabitCount = 3;

    /// <summary>The weak notes, which a drill can practise: weakness at least <see cref="WeakNoteThreshold"/>, worst first.</summary>
    public static IReadOnlyList<NoteMastery> GetWeakNotes(IEnumerable<NoteMastery> weakestFirst) =>
        weakestFirst
            .Where(note => note.WeaknessScore >= WeakNoteThreshold)
            .ToArray();

    /// <summary>The wrong key the learner plays most often on one staff, counted across notes, or null when none is a habit.</summary>
    public static ConfusionHabit? FindCommonestHabit(IEnumerable<SightReadingSessionSummary> sessions) =>
        sessions
            .SelectMany(session => session.Confusions ?? [])
            .Select(confusion => (confusion.Staff, Difference: Normalize(PitchDistance.Measure(confusion.Expected, confusion.Played)), confusion.Count))
            .GroupBy(item => (item.Staff, item.Difference))
            .Select(group => new ConfusionHabit(group.Key.Staff, group.Key.Difference, group.Sum(item => item.Count)))
            .Where(habit => habit.Count >= MinimumHabitCount)
            .OrderByDescending(habit => habit.Count)
            .ThenBy(habit => habit.Staff)
            .ThenBy(habit => habit.Difference.DiatonicSteps)
            .FirstOrDefault();

    /// <summary>Drops the accidental difference of an interval so "a step higher" groups across notes with and without accidentals.</summary>
    private static PitchDifference Normalize(PitchDifference difference) =>
        difference.Kind is PitchDifferenceKind.Interval or PitchDifferenceKind.Octaves
            ? difference with { AlterDelta = 0 }
            : difference;
}
