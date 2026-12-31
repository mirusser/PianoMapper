using Pianoer.Music;

namespace Pianoer.Practice;

/// <summary>One octave of a guided scale, up and down at the learner's own pace or on a steady beat.</summary>
public sealed record ScaleLevel(
    int Number,
    string Name,
    Scale Scale,
    ScaleHands Hands,
    NoteReadingMode Mode = NoteReadingMode.PitchAndOrder,
    int? StartTempoPulsesPerMinute = null,
    int? MaximumTempoPulsesPerMinute = null)
    : ExerciseLevel(Number, Name, Mode, StartTempoPulsesPerMinute, MaximumTempoPulsesPerMinute)
{
    private const int AnyTempo = SightReadingExerciseOptions.MinimumTempoPulsesPerMinute;

    /// <summary>Two measures of four quarter notes take the hands from the first note of the octave to the other end.</summary>
    private const int MeasuresOneWay = 2;

    /// <summary>Composed once, when the first run of the scale is matched: every run in the history is compared with it.</summary>
    private readonly Lazy<(int PromptCount, Dictionary<Pitch, int> Attempts)> expected = new(() => CountNotes(Compose(Scale, Hands)));

    /// <summary>
    /// The hands, octaves and distance of a scale run are not recorded, but the notes it asked for are, and they differ
    /// between any two versions of a scale. A retry of only the missed notes lacks some of them.
    /// </summary>
    public override bool Matches(SightReadingSessionSummary run) =>
        run.CanBeMatchedToLevel() &&
        run.PresetId == Scale.Id &&
        run.Mode == Mode &&
        run.PromptCount == expected.Value.PromptCount &&
        run.PitchAttempts.Count == expected.Value.Attempts.Count &&
        run.PitchAttempts.All(attempt => expected.Value.Attempts.GetValueOrDefault(attempt.Pitch) == attempt.AttemptCount);

    /// <summary>One way only; the way back has the same notes.</summary>
    public override Score ComposeExample()
    {
        Score exercise = Compose(Scale, Hands);
        return exercise with { Measures = exercise.Measures.Take(MeasuresOneWay).ToArray() };
    }

    private static Score Compose(Scale scale, ScaleHands hands) => ScaleExerciseComposer.Compose(scale, hands, AnyTempo);

    private static (int PromptCount, Dictionary<Pitch, int> Attempts) CountNotes(Score exercise)
    {
        ScoreNote[] notes = exercise.Measures.SelectMany(measure => measure.Notes).ToArray();
        return (
            notes.DistinctBy(note => (note.MeasureIndex, note.BeatOffset)).Count(),
            notes.CountBy(note => note.Pitch).ToDictionary());
    }
}
