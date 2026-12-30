using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Practice;

namespace Pianoer.Web.Components;

/// <summary>The selected setup and the exercise currently on the staff.</summary>
public sealed record SightReadingExercisePresentation
{
    public PracticeExerciseKind SelectedKind { get; init; }

    public PracticeExerciseKind? RunKind { get; init; }

    public required Staff SelectedStaff { get; init; }

    public required SightReadingPresetId PresetId { get; init; }

    public required int PromptCountOption { get; init; }

    /// <summary>The motion the exercise will really use (random when the range or mode picks its own notes).</summary>
    public required SightReadingMotion Motion { get; init; }

    public required int IntervalSteps { get; init; }

    public required bool IsMotionAvailable { get; init; }

    public required bool IsGrandStaff { get; init; }

    /// <summary>Whether the next exercise plays both hands on every prompt (false where it cannot apply).</summary>
    public required bool IsHandsTogether { get; init; }

    /// <summary>The learner's hands-together choice, also when the current range does not allow it.</summary>
    public bool ChosenHandsTogether { get; init; }

    public required bool IsHandsTogetherAvailable { get; init; }

    /// <summary>The guided scale the Scale select shows.</summary>
    public required Scale SelectedScale { get; init; }

    public required ScaleHands ScaleHands { get; init; }

    /// <summary>How many octaves the Octaves select shows the scale running over.</summary>
    public required int ScaleOctaves { get; init; }

    /// <summary>How many octaves below the right hand the Hands apart select shows the left hand playing.</summary>
    public required int ScaleOctavesApart { get; init; }

    /// <summary>The scale that follows the finished one on screen, or null when no finished scale is on screen.</summary>
    public required Scale? NextScale { get; init; }

    public ChordExerciseOptions SelectedChordExercise { get; init; } = ChordExerciseOptions.Default;

    public ChordExerciseOptions? NextChordExercise { get; init; }

    /// <summary>Whether the prompts of the exercise on screen are whole chords, not notes.</summary>
    public bool IsCountedInChords { get; init; }

    public required SightReadingRhythmPreset RhythmPreset { get; init; }

    /// <summary>The rhythm the learner chose, also while a grand staff or chords lock <see cref="RhythmPreset"/>.</summary>
    public required SightReadingRhythmPreset ChosenRhythmPreset { get; init; }

    /// <summary>What the Mode select chooses for the next exercise.</summary>
    public required NoteReadingMode Mode { get; init; }

    /// <summary>The mode the exercise on screen was generated or retried with, which its result lines follow.</summary>
    public required NoteReadingMode RunMode { get; init; }

    public required int TempoPulsesPerMinute { get; init; }

    public required bool IsRhythmPresetLocked { get; init; }

    public required ExercisePacing Pacing { get; init; }

    /// <summary>The pacing fixed for the exercise on screen, which can differ from the next-run setting.</summary>
    public required ExercisePacing RunPacing { get; init; }

    public required bool IsPacingAvailable { get; init; }

    public required bool IsPitchSetupIgnored { get; init; }

    /// <summary>When the click of a timing-graded exercise is heard. A change counts for the running exercise too.</summary>
    public required ExerciseMetronome Metronome { get; init; }

    /// <summary>True while the metronome is turned off in Staff view, where no exercise clicks.</summary>
    public required bool IsMetronomeTurnedOff { get; init; }

    public required bool CoachHints { get; init; }

    public required bool AutoNext { get; init; }

    /// <summary>How long a finished exercise stays before the next one starts by itself.</summary>
    public required int AutoNextSeconds { get; init; }

    /// <summary>Whether the finished exercise starts again by itself, instead of the next one.</summary>
    public required bool AutoRestart { get; init; }

    public required int AutoRestartSeconds { get; init; }

    /// <summary>
    /// Whole seconds until the next or the same exercise starts by itself (rounded up, so the countdown reads 10 down to 1), or
    /// null when no countdown is running.
    /// </summary>
    public required int? AutoNextSecondsRemaining { get; init; }

    public required ExerciseReview? ReviewMistakes { get; init; }

    public required IReadOnlyDictionary<Verdict, int>? PlayAlongVerdictCounts { get; init; }

    public required bool IsComplete { get; init; }

    public required bool HasMissedPrompts { get; init; }

    /// <summary>True when the current range has notes the learner misses often, which a drill needs.</summary>
    public required bool CanDrillWeakNotes { get; init; }

    /// <summary>The ladder's next step in words, shown under the start buttons.</summary>
    public required string RecommendedExerciseDescription { get; init; }

    /// <summary>The name of the level the guided path recommends, which names the recommendation button.</summary>
    public required string RecommendedLevelName { get; init; }

    /// <summary>
    /// True while the exercise on screen is running and a key was played (or the play-along cursor passed a note), so
    /// starting another would lose it: its own start button reads "Restart", and every start asks first.
    /// </summary>
    public bool HasProgressToLose { get; init; }

    /// <summary>Why the weak-note drill is unavailable; null when it is available.</summary>
    public required string? DrillUnavailableReason { get; init; }

    public required int PromptCount { get; init; }

    public required int CompletedPromptCount { get; init; }

    public required int FirstTryCorrectCount { get; init; }

    public required int WrongAttemptCount { get; init; }

    public required int PitchFirstTryCorrectCount { get; init; }

    public required int TimingMistakeCount { get; init; }

    public required double FirstTryAccuracyPercent { get; init; }

    public required TimeSpan ElapsedTime { get; init; }
}
