using PianoMapper.Practice;

namespace PianoMapper.Web.Practice;

/// <summary>Every figure on the Progress card, in the words and numbers it shows them in.</summary>
/// <param name="Summary">The heading's line: the days practised, or that there are no runs yet.</param>
/// <param name="NextSteps">The next step on each guided path.</param>
/// <param name="WeakNotes">The first notes of the weak-note drill, worst first.</param>
/// <param name="HasRankedNotes">Whether any note was asked often enough to tell weak from strong.</param>
/// <param name="OffTheBeat">Null when no run was graded on the beat.</param>
/// <param name="WrongKeys">The commonest way of playing a wrong key; null when none is a habit.</param>
/// <param name="Runs">Every run, newest first.</param>
/// <param name="ChartsFrom">The first practice day, which starts every chart.</param>
/// <param name="ChartsTo">The last practice day, which ends every chart; null when it is the first one too.</param>
public sealed record ProgressCardView(
    string Summary,
    IReadOnlyDictionary<PracticeExerciseKind, NextStepView> NextSteps,
    IReadOnlyList<WeakNoteView> WeakNotes,
    bool HasRankedNotes,
    IReadOnlyList<ThenAndNowRow> ThenAndNow,
    BeatMisses? OffTheBeat,
    ConfusionHabit? WrongKeys,
    IReadOnlyList<RunView> Runs,
    IReadOnlyDictionary<PracticeExerciseKind, IReadOnlyList<ProgressChart>> Charts,
    string? ChartsFrom,
    string? ChartsTo)
{
    public bool HasRuns => Runs.Count > 0;
}
