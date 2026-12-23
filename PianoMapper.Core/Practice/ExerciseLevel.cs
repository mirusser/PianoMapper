using PianoMapper.Music;

namespace PianoMapper.Practice;

/// <summary>One step of a guided path. A pure description; it knows nothing of history or UI.</summary>
/// <param name="Number">Its place in its path, counted from 1.</param>
public abstract record ExerciseLevel(int Number, string Name)
{
    /// <summary>Whether the level is graded on timing too, and so carries a tempo.</summary>
    public virtual bool IsTimed => false;

    /// <summary>Whether <paramref name="run"/> is an attempt at this level: the whole exercise, with the settings of the level.</summary>
    public abstract bool Matches(SightReadingSessionSummary run);

    /// <summary>A short sample of the exercise, for its picture. Always the same one.</summary>
    public abstract Score ComposeExample();
}
