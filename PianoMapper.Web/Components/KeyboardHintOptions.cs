namespace PianoMapper.Web.Components;

public readonly record struct KeyboardHintOptions(
    bool ShowScoreHints,
    bool ShowExerciseHints,
    bool IsExerciseView,
    bool IsExerciseInProgress);
