using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Audio;
using Pianoer.Web.Components;
using Pianoer.Web.Practice;

namespace Pianoer.Tests.UnitTests;

/// <summary>Choices that all differ from a new page's, so that one that gets lost on the way shows up as its default.</summary>
internal static class PageOptionsSamples
{
    internal static ExerciseSettings ChangedExerciseSettings { get; } = new()
    {
        Staff = Staff.Bass,
        PresetId = SightReadingPresetId.GMajor,
        PromptCount = 32,
        IsGrandStaff = true,
        IsHandsTogether = true,
        RhythmPreset = SightReadingRhythmPreset.Compound,
        Motion = SightReadingMotion.Intervallic,
        IntervalSteps = 4,
        Scale = ScaleCatalog.Find("FSharpHarmonicMinorScale")!,
        ScaleHands = ScaleHands.Divergent,
        ScaleOctaves = 2,
        ScaleOctavesApart = 2,
        Chords = new ChordExerciseOptions(
            ChordExercisePattern.PopProgression,
            ScaleCatalog.Find("BFlatMajorScale")!,
            ChordExerciseHands.Both,
            IsArpeggio: true),
        NoteReadingTiming = new(NoteReadingMode.RhythmOnly, ExercisePacing.PlayAlong, 45),
        ScaleTiming = new(NoteReadingMode.PitchAndRhythm, ExercisePacing.PlayAlong, 90),
        ChordTiming = new(NoteReadingMode.PitchAndHold, ExercisePacing.PlayAlong, 72),
        Metronome = ExerciseMetronome.Off,
        CoachHints = true,
        AutoNext = false,
        AutoRestart = true,
        AutoNextSeconds = 3,
        AutoRestartSeconds = 25,
    };

    internal static PageOptions Changed { get; } = new()
    {
        IsLightMode = false,
        ShowNoteNames = true,
        SimpleNoteNames = true,
        ShowBeatLines = true,
        ShowFingerings = true,
        ShowGuidedFingerings = false,
        SimpleFingerings = true,
        ShowNoteLengths = true,
        ShowMetronome = false,
        FixedStaffHeight = true,
        StaffSize = 75,
        VisibleMeasureCount = 3,
        KeyLabels = KeyLabelMode.CNotes,
        ShowNextKeys = true,
        ShowKeyColors = true,
        KeyWidthPercent = 200,
        PlaybackStaff = Staff.Treble,
        PlayWithClick = true,
        PedalThroughout = false,
        PlayRepeats = false,
        NoteChecking = NoteReadingMode.PitchAndHoldWithCursor,
        PracticeStaff = Staff.Bass,
        PlayOtherStaff = true,
        OtherStaffVolume = 0.3,
        PracticeMetronome = ExerciseMetronome.CountInOnly,
        RepeatPassage = true,
        TimeSignature = new TimeSignature(7, new NoteValue(8)),
        Tempo = new Tempo(84),
        OnTimeToleranceMilliseconds = 100,
        ClickVolume = 0.6,
        ClickTimbre = MetronomeTimbre.Triangle,
        BeatGrouping = "3+2+2",
        PracticeKind = PracticeExerciseKind.Chords,
        Exercise = ChangedExerciseSettings,
    };
}
