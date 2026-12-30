using System.Globalization;
using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Practice;

namespace Pianoer.Web.Components;

/// <summary>What the grand staff header's run bar does: start the recommended exercise, end it, or start or end timed practice.</summary>
public enum GrandStaffRunBarCommand
{
    StartExercise,
    EndExercise,
    StartPractice,
    EndPractice,
}

/// <summary>What the page knows about the run on the staff, for <see cref="GrandStaffRunBarState.Create"/>.</summary>
internal sealed record GrandStaffRunBarInput
{
    public required SightReadingExercisePhase ExercisePhase { get; init; }

    /// <summary>Timed practice of the loaded score.</summary>
    public required PracticeSessionState PracticeState { get; init; }

    public required int CountInTicksDue { get; init; }

    public required int CountInTickCount { get; init; }

    /// <summary>The finished timed run's accuracy; null before one finishes.</summary>
    public required double? PracticeAccuracyPercent { get; init; }

    /// <summary>Note checking is grading keys against the loaded score (no exercise, no timed run).</summary>
    public required bool IsNoteCheckingActive { get; init; }

    public required bool HasScore { get; init; }

    public required bool IsAudioReady { get; init; }

    public required string RecommendedLevelName { get; init; }

    /// <summary>The grade of the latest key or note in the run on the staff; null before the first.</summary>
    public required Verdict? LastGrade { get; init; }
}

/// <summary>
/// The run bar beside the grand staff's heading: the latest grade of the run on the staff and one command (start or end),
/// so a learner whose eyes are on the staff never has to look for the page's status or the cards.
/// </summary>
/// <param name="Progress">
/// The beat of a timed run's count-in, or its accuracy once it finished; null at any other time. The notes played so far
/// are not counted here.
/// </param>
public sealed record GrandStaffRunBarState(
    string? Progress,
    Verdict? LastGrade,
    GrandStaffRunBarCommand Command,
    string CommandLabel,
    bool CanRunCommand,
    string? ShortCommandLabel = null)
{
    internal static GrandStaffRunBarState Create(GrandStaffRunBarInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.ExercisePhase != SightReadingExercisePhase.Inactive)
        {
            return new GrandStaffRunBarState(
                Progress: null,
                input.LastGrade,
                GrandStaffRunBarCommand.EndExercise,
                "End exercise",
                CanRunCommand: true);
        }

        if (!input.HasScore)
        {
            return new GrandStaffRunBarState(
                Progress: null,
                LastGrade: null,
                GrandStaffRunBarCommand.StartExercise,
                $"Start: {input.RecommendedLevelName}",
                CanRunCommand: true,
                ShortCommandLabel: "Start exercise");
        }

        return input.PracticeState switch
        {
            PracticeSessionState.CountingIn => new GrandStaffRunBarState(
                // The figures stay together where a phone in full screen has two short lines for the text.
                string.Create(CultureInfo.InvariantCulture, $"Count-in {input.CountInTicksDue}\u00a0of\u00a0{input.CountInTickCount}"),
                LastGrade: null,
                GrandStaffRunBarCommand.EndPractice,
                "End practice",
                CanRunCommand: true),
            PracticeSessionState.Running => new GrandStaffRunBarState(
                Progress: null,
                input.LastGrade,
                GrandStaffRunBarCommand.EndPractice,
                "End practice",
                CanRunCommand: true),
            PracticeSessionState.Finished => new GrandStaffRunBarState(
                input.PracticeAccuracyPercent is double accuracy
                    ? string.Create(CultureInfo.InvariantCulture, $"Accuracy {accuracy:0.#}%")
                    : null,
                input.LastGrade,
                GrandStaffRunBarCommand.StartPractice,
                "Practice again",
                input.IsAudioReady),
            _ => new GrandStaffRunBarState(
                Progress: null,
                input.IsNoteCheckingActive ? input.LastGrade : null,
                GrandStaffRunBarCommand.StartPractice,
                "Start practice",
                input.IsAudioReady),
        };
    }

    /// <summary>
    /// The grade of the latest graded note of a timed run: the note at the latest onset, and in a chord the first
    /// mistake, so one wrong note of a chord is never hidden by its right ones. Null before any note is graded.
    /// </summary>
    internal static Verdict? GetLatestGrade(IReadOnlyDictionary<ScoreNote, Verdict> verdicts)
    {
        ArgumentNullException.ThrowIfNull(verdicts);
        if (verdicts.Count == 0)
        {
            return null;
        }

        (int Measure, double Beat) latest = verdicts.Keys.Max(note => (note.MeasureIndex, note.BeatOffset));
        Verdict[] latestVerdicts = verdicts
            .Where(pair => (pair.Key.MeasureIndex, pair.Key.BeatOffset) == latest)
            .Select(pair => pair.Value)
            .ToArray();
        return latestVerdicts.FirstOrDefault(verdict => verdict != Verdict.Correct, Verdict.Correct);
    }
}
