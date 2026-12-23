using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Practice;

namespace PianoMapper.Web.Components;

/// <summary>One learner action from the Practice panel or the current exercise's controls.</summary>
public abstract record SightReadingExerciseAction
{
    public sealed record SelectPracticeKind(PracticeExerciseKind Value) : SightReadingExerciseAction;

    public sealed record StartNextExercise : SightReadingExerciseAction;

    public sealed record SelectStaff(Staff Value) : SightReadingExerciseAction;

    public sealed record SelectPreset(SightReadingPresetId Value) : SightReadingExerciseAction;

    public sealed record SelectPromptCount(int Value) : SightReadingExerciseAction;

    public sealed record SelectMotion(SightReadingMotion Value) : SightReadingExerciseAction;

    public sealed record SelectIntervalSteps(int Value) : SightReadingExerciseAction;

    public sealed record SelectGrandStaff(bool Value) : SightReadingExerciseAction;

    public sealed record SetHandsTogether(bool Value) : SightReadingExerciseAction;

    public sealed record SelectScale(Scale Value) : SightReadingExerciseAction;

    public sealed record SelectScaleHands(ScaleHands Value) : SightReadingExerciseAction;

    public sealed record SelectScaleOctaves(int Value) : SightReadingExerciseAction;

    public sealed record SelectScaleOctavesApart(int Value) : SightReadingExerciseAction;

    public sealed record SelectChordExercise(ChordExerciseOptions Value) : SightReadingExerciseAction;

    public sealed record SelectRhythmPreset(SightReadingRhythmPreset Value) : SightReadingExerciseAction;

    public sealed record SelectMode(NoteReadingMode Value, PracticeExerciseKind Kind) : SightReadingExerciseAction;

    public sealed record SelectTempo(int Value, PracticeExerciseKind Kind) : SightReadingExerciseAction;

    public sealed record SelectPacing(ExercisePacing Value, PracticeExerciseKind Kind) : SightReadingExerciseAction;

    public sealed record SetRevealNoteNames(bool Value) : SightReadingExerciseAction;

    public sealed record SetRevealFingering(bool Value) : SightReadingExerciseAction;

    public sealed record SetRevealKeys(bool Value) : SightReadingExerciseAction;

    public sealed record SetShowNoteLengths(bool Value) : SightReadingExerciseAction;

    public sealed record SetClickWhilePlaying(bool Value) : SightReadingExerciseAction;

    public sealed record SetCoachHints(bool Value) : SightReadingExerciseAction;

    public sealed record SetAutoNext(bool Value) : SightReadingExerciseAction;

    public sealed record SetAutoRestart(bool Value) : SightReadingExerciseAction;

    public sealed record CancelAutoNext : SightReadingExerciseAction;

    public sealed record Generate : SightReadingExerciseAction;

    public sealed record StartScale : SightReadingExerciseAction;

    public sealed record StartChords : SightReadingExerciseAction;

    public sealed record DrillWeakNotes : SightReadingExerciseAction;

    /// <summary>Changes the guided path the Progress card and the grand staff's start button follow.</summary>
    public sealed record SelectGuidedPath(PracticeExerciseKind Value) : SightReadingExerciseAction;

    public sealed record StartRecommended(PracticeExerciseKind Path) : SightReadingExerciseAction;

    public sealed record Retry : SightReadingExerciseAction;

    public sealed record RetryMissed : SightReadingExerciseAction;

    public sealed record End : SightReadingExerciseAction;
}
