using System.Globalization;

namespace Pianoer.Web.Components;

/// <summary>
/// The questions asked before unsaved work is replaced: a running exercise with keys played, where each says how far the
/// learner got, or fingerings changed in the loaded score. Keeping the work is the safe answer.
/// </summary>
internal static class RunLossQuestions
{
    private const string KeepPlaying = "Keep playing";
    private const string UnsavedFingerings = "Your changes to the fingering aren't saved.";

    /// <summary>Before a start button replaces the run with a new exercise.</summary>
    internal static ConfirmQuestion Restart(int completedPromptCount, int promptCount, bool isChords) =>
        new("Restart practice?", DescribeLoss(completedPromptCount, promptCount, isChords), "Restart", KeepPlaying);

    /// <summary>Before a score replaces the exercise on the staff.</summary>
    internal static ConfirmQuestion LoadScore(int completedPromptCount, int promptCount, bool isChords) =>
        new(
            "Load a score?",
            $"It ends the exercise. {DescribeLoss(completedPromptCount, promptCount, isChords)}",
            "Load score",
            KeepPlaying);

    /// <summary>Before another score replaces the one with changed fingerings.</summary>
    internal static ConfirmQuestion LoadScoreOverFingerings { get; } =
        new("Load a score?", UnsavedFingerings, "Load score", "Cancel");

    internal static ConfirmQuestion UnloadScoreWithFingerings { get; } =
        new("Unload this score?", UnsavedFingerings, "Unload score", "Cancel") { IsDestructive = true };

    private static string DescribeLoss(int completedPromptCount, int promptCount, bool isChords)
    {
        string unit = isChords ? "chords" : "notes";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"You have played {completedPromptCount} of {promptCount} {unit}, and an unfinished exercise isn't saved.");
    }
}
