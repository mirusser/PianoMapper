using PianoMapper.Music;

namespace PianoMapper.Practice;

/// <summary>
/// One step of the beginner ladder: a complete set of exercise options plus, for timed levels, the tempo the learner
/// starts at and the fastest tempo the ladder will recommend.
/// </summary>
/// <param name="StartTempoPulsesPerMinute">Null for levels that are not graded on timing.</param>
/// <param name="MaximumTempoPulsesPerMinute">Null for levels that are not graded on timing.</param>
/// <param name="IsHandsTogether">Whether both staves of a grand staff sound at once instead of taking turns.</param>
public sealed record NoteReadingLevel(
    int Number,
    string Name,
    Staff Staff,
    bool IsGrandStaff,
    SightReadingPresetId PresetId,
    NoteReadingMode Mode,
    SightReadingRhythmPreset RhythmPreset,
    int PromptCount,
    int? StartTempoPulsesPerMinute,
    int? MaximumTempoPulsesPerMinute,
    bool IsHandsTogether = false) : ExerciseLevel(Number, Name)
{
    /// <summary>
    /// Whether the level carries a tempo, which the code that reads <see cref="StartTempoPulsesPerMinute"/> relies on. The
    /// catalog tests pin it to the same answer as <see cref="NoteReadingModeExtensions.IsTimingGraded"/> for the mode.
    /// </summary>
    public override bool IsTimed => StartTempoPulsesPerMinute is not null;

    /// <summary>
    /// A session counts toward a level when it was recorded with the details needed to tell levels apart (see
    /// <see cref="SightReadingSessionSummaryExtensions.CanBeMatchedToLevel"/>) and its range, staff or grand staff, mode
    /// and rhythm all equal the level's. A rhythm-only level ignores the staff: it plays every note on the staff's centre
    /// line and grades no pitch, so a bass run is the same exercise as a treble one. A run that cannot say whether the hands
    /// played together counts toward the level where they take turns, as it did before that was recorded.
    /// </summary>
    public override bool Matches(SightReadingSessionSummary run) =>
        run.CanBeMatchedToLevel() &&
        run.PresetId == PresetId.ToString() &&
        run.IsGrandStaff == IsGrandStaff &&
        (run.IsHandsTogether == true) == IsHandsTogether &&
        (IsGrandStaff || Mode == NoteReadingMode.RhythmOnly || run.Staff == Staff) &&
        run.Mode == Mode &&
        run.RhythmPreset == RhythmPreset.ToString();

    public override Score ComposeExample() => SightReadingExerciseComposer.ComposeExample(CreateOptions());

    /// <summary>The exercise options for this level, at <paramref name="tempoPulsesPerMinute"/> (or the level default).</summary>
    public SightReadingExerciseOptions CreateOptions(int? tempoPulsesPerMinute = null) =>
        new(
            Staff,
            PresetId,
            PromptCount,
            Mode,
            IsGrandStaff,
            RhythmPreset,
            IsTimed ? tempoPulsesPerMinute ?? StartTempoPulsesPerMinute : null,
            IsHandsTogether: IsHandsTogether);
}
