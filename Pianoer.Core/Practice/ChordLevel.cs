using Pianoer.Music;

namespace Pianoer.Practice;

/// <summary>A guided chord progression at the learner's own pace, as whole chords or as arpeggios.</summary>
public sealed record ChordLevel(int Number, string Name, ChordExerciseOptions Exercise) : ExerciseLevel(Number, Name)
{
    private const int AnyTempo = SightReadingExerciseOptions.MinimumTempoPulsesPerMinute;

    /// <summary>The arpeggios that fit a picture. The rest of the chords are played the same way.</summary>
    private const int ExampleArpeggios = 2;

    /// <summary>How many chords, or notes of the arpeggios, a run asks for. A retry of only the missed ones has fewer.</summary>
    public int PromptCount { get; } = Compose(Exercise).Measures
        .SelectMany(measure => measure.Notes)
        .DistinctBy(note => (note.MeasureIndex, note.BeatOffset))
        .Count();

    public override Score ComposeExample()
    {
        Score exercise = Compose(Exercise);
        return Exercise.IsArpeggio
            ? exercise with { Measures = exercise.Measures.Take(ExampleArpeggios).ToArray() }
            : exercise;
    }

    private static Score Compose(ChordExerciseOptions exercise) => ChordExerciseComposer.Compose(exercise, AnyTempo);

    /// <summary>The same chords fitted into one octave are the same level.</summary>
    public override bool Matches(SightReadingSessionSummary run) =>
        run.CanBeMatchedToLevel() &&
        run.PresetId == ChordExerciseComposer.GetTitle(Exercise) &&
        run.IsGrandStaff == Exercise.IsGrandStaff &&
        (Exercise.IsGrandStaff || run.Staff == Exercise.TriadStaff) &&
        run.Mode == NoteReadingMode.PitchAndOrder &&
        run.PromptCount == PromptCount;
}
