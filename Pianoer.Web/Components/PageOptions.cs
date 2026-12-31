using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Rendering;
using Pianoer.Web.Audio;
using Pianoer.Web.Pages;
using Pianoer.Web.Practice;

namespace Pianoer.Web.Components;

/// <summary>
/// The learner's choices in Staff view and the panels, starting with a new page's. The browser keeps them for the next
/// visit: a new option belongs here, in <see cref="PageOptionsJson"/> and where the page captures and applies its options.
/// </summary>
internal sealed record PageOptions
{
    internal bool IsLightMode { get; init; } = true;

    internal bool ShowNoteNames { get; init; }

    /// <summary>Note names without their octave, and each only once in a measure.</summary>
    internal bool SimpleNoteNames { get; init; }

    internal bool ShowBeatLines { get; init; }

    internal bool ShowFingerings { get; init; }

    /// <summary>The same switch while a scale or chord exercise is on the staff, where the fingers are part of the exercise.</summary>
    internal bool ShowGuidedFingerings { get; init; } = true;

    internal bool SimpleFingerings { get; init; }

    internal bool ShowNoteLengths { get; init; }

    internal bool ShowMetronome { get; init; } = true;

    internal bool FixedStaffHeight { get; init; }

    /// <summary>One of <see cref="StaffSizePicker.Sizes"/>, in percent.</summary>
    internal int StaffSize { get; init; } = 100;

    internal int VisibleMeasureCount { get; init; } = GrandStaffLayout.DefaultVisibleMeasureCount;

    internal KeyLabelMode KeyLabels { get; init; }

    internal bool ShowNextKeys { get; init; }

    /// <summary>The piano's keys in the high-contrast pitch-class colors.</summary>
    internal bool ShowKeyColors { get; init; }

    /// <summary>How wide the piano's keys are; one of <see cref="FullPianoKeyboard.KeyWidthPercents"/>.</summary>
    internal int KeyWidthPercent { get; init; } = FullPianoKeyboard.NormalKeyWidthPercent;

    /// <summary>The staff that playback of a score plays; null for both.</summary>
    internal Staff? PlaybackStaff { get; init; }

    internal bool PlayWithClick { get; init; }

    /// <summary>Whether a score whose only pedal sign is a "Ped." is pedalled from there to its end.</summary>
    internal bool PedalThroughout { get; init; } = true;

    internal bool PlayRepeats { get; init; } = true;

    internal NoteReadingMode NoteChecking { get; init; } = NoteReadingMode.PitchAndOrder;

    /// <summary>The staff that is practised; null for both.</summary>
    internal Staff? PracticeStaff { get; init; }

    internal bool PlayOtherStaff { get; init; }

    internal double OtherStaffVolume { get; init; } = PracticePanel.DefaultOtherStaffVolume;

    /// <summary>When the metronome of a timed run of a score is heard.</summary>
    internal ExerciseMetronome PracticeMetronome { get; init; } = ExerciseMetronome.On;

    internal bool RepeatPassage { get; init; }

    /// <summary>The meter and tempo of free play. A loaded score has its own, which are saved with it.</summary>
    internal TimeSignature TimeSignature { get; init; } = new(4, new NoteValue(4));

    internal Tempo Tempo { get; init; } = new(90);

    internal int OnTimeToleranceMilliseconds { get; init; } = Piano.NormalToleranceMilliseconds;

    internal double ClickVolume { get; init; } = 1;

    internal MetronomeTimbre ClickTimbre { get; init; } = MetronomeTimbre.Sine;

    internal string BeatGrouping { get; init; } = "2+3";

    internal PracticeExerciseKind PracticeKind { get; init; } = PracticeExerciseKind.NoteReading;

    internal ExerciseSettings Exercise { get; init; } = new();
}
