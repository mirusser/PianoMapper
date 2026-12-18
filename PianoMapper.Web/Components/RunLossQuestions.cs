using System.Globalization;

namespace PianoMapper.Web.Components;

/// <summary>
/// The questions asked before a running exercise with keys played is replaced. An unfinished exercise is not saved, so
/// each says how far the learner got; keeping the run is the safe answer.
/// </summary>
internal static class RunLossQuestions
{
    private const string KeepPlaying = "Keep playing";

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

    private static string DescribeLoss(int completedPromptCount, int promptCount, bool isChords)
    {
        string unit = isChords ? "chords" : "notes";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"You have played {completedPromptCount} of {promptCount} {unit}, and an unfinished exercise isn't saved.");
    }
}
