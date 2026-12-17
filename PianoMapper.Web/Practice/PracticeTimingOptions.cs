using PianoMapper.Music;
using PianoMapper.Practice;

namespace PianoMapper.Web.Practice;

internal readonly record struct PracticeTimingOptions(
    NoteReadingMode Mode,
    ExercisePacing Pacing,
    int? ChosenTempo)
{
    internal static PracticeTimingOptions Default => new(NoteReadingMode.PitchAndOrder, ExercisePacing.WaitForMe, null);

    internal bool IsOnsetGraded => Mode.GetGradedAxes().HasFlag(GradedAxes.Onset);

    internal ExercisePacing EffectivePacing => IsOnsetGraded ? Pacing : ExercisePacing.WaitForMe;

    internal int GetTempo(SightReadingRhythmPreset rhythm) =>
        ChosenTempo ?? SightReadingExerciseOptions.GetDefaultTempoPulsesPerMinute(rhythm);
}
