using PianoMapper.Music;

namespace PianoMapper.Web.Practice;

/// <summary>
/// What the learner chose for the exercises, starting with a new page's choices. The member names are stored in the
/// browser (see <c>PageOptionsJson</c>), so renaming one forgets its choice.
/// </summary>
internal sealed record ExerciseSettings
{
    /// <summary>How long a finished exercise can stay on screen for review before the next or the same one starts.</summary>
    internal const int MinimumAutomaticStartSeconds = 1;
    internal const int MaximumAutomaticStartSeconds = 600;
    internal const int DefaultAutomaticStartSeconds = 10;

    internal Staff Staff { get; init; } = Staff.Treble;

    internal SightReadingPresetId PresetId { get; init; } = SightReadingPresetId.FiveNote;

    internal int PromptCount { get; init; } = 64;

    internal bool IsGrandStaff { get; init; }

    internal bool IsHandsTogether { get; init; }

    internal SightReadingRhythmPreset RhythmPreset { get; init; } = SightReadingRhythmPreset.Fixed;

    internal SightReadingMotion Motion { get; init; } = SightReadingMotion.Melodic;

    internal int IntervalSteps { get; init; } = SightReadingExerciseOptions.DefaultIntervalSteps;

    internal Scale Scale { get; init; } = ScaleCatalog.Scales[0];

    internal ScaleHands ScaleHands { get; init; } = ScaleHands.Right;

    internal int ScaleOctaves { get; init; } = 1;

    internal int ScaleOctavesApart { get; init; } = 1;

    internal ChordExerciseOptions Chords { get; init; } = ChordExerciseOptions.Default;

    internal PracticeTimingOptions NoteReadingTiming { get; init; } = PracticeTimingOptions.Default;

    internal PracticeTimingOptions ScaleTiming { get; init; } = PracticeTimingOptions.Default;

    internal PracticeTimingOptions ChordTiming { get; init; } = PracticeTimingOptions.Default;

    internal ExerciseMetronome Metronome { get; init; } = ExerciseMetronome.On;

    internal bool CoachHints { get; init; }

    internal bool AutoNext { get; init; } = true;

    internal int AutoNextSeconds { get; init; } = DefaultAutomaticStartSeconds;

    internal bool AutoRestart { get; init; }

    internal int AutoRestartSeconds { get; init; } = DefaultAutomaticStartSeconds;
}
