using Pianoer.Music;

namespace Pianoer.Practice;

/// <summary>One step of a guided path. A pure description; it knows nothing of history or UI.</summary>
/// <param name="Number">Its place in its path, counted from 1.</param>
/// <param name="Mode">What a run of the level is graded on.</param>
/// <param name="StartTempoPulsesPerMinute">The tempo the learner starts at; null for a level that is not graded on timing.</param>
/// <param name="MaximumTempoPulsesPerMinute">The fastest tempo the path recommends; null for a level that is not graded on timing.</param>
public abstract record ExerciseLevel(
    int Number,
    string Name,
    NoteReadingMode Mode,
    int? StartTempoPulsesPerMinute,
    int? MaximumTempoPulsesPerMinute)
{
    /// <summary>
    /// Whether the level is graded on timing too, and so carries a tempo. The catalog tests pin it to the same answer as
    /// <see cref="NoteReadingModeExtensions.IsTimingGraded"/> for the mode.
    /// </summary>
    public bool IsTimed => StartTempoPulsesPerMinute is not null;

    /// <summary>Whether <paramref name="run"/> is an attempt at this level: the whole exercise, with the settings of the level.</summary>
    public abstract bool Matches(SightReadingSessionSummary run);

    /// <summary>A short sample of the exercise, for its picture. Always the same one.</summary>
    public abstract Score ComposeExample();
}
