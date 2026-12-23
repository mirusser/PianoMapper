using PianoMapper.Music;

namespace PianoMapper.Practice;

/// <summary>A guided chord progression at the learner's own pace.</summary>
public sealed record ChordLevel(int Number, string Name, ChordExerciseOptions Exercise) : ExerciseLevel(Number, Name)
{
    private const int AnyTempo = SightReadingExerciseOptions.MinimumTempoPulsesPerMinute;

    /// <summary>How many chords the progression has. A retry of only the missed ones has fewer.</summary>
    public int ChordCount { get; } = Compose(Exercise).Measures.Count;

    public override Score ComposeExample() => Compose(Exercise);

    private static Score Compose(ChordExerciseOptions exercise) => ChordExerciseComposer.Compose(exercise, AnyTempo);

    /// <summary>The same chords fitted into one octave are the same level.</summary>
    public override bool Matches(SightReadingSessionSummary run) =>
        run.CanBeMatchedToLevel() &&
        run.PresetId == ChordExerciseComposer.GetTitle(Exercise) &&
        run.IsGrandStaff == Exercise.IsGrandStaff &&
        (Exercise.IsGrandStaff || run.Staff == Exercise.TriadStaff) &&
        run.Mode == NoteReadingMode.PitchAndOrder &&
        run.PromptCount == ChordCount;
}
