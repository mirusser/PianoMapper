namespace PianoMapper.Web.Importing;

/// <param name="Selection">The version to open, or null when nothing usable came back.</param>
/// <param name="Status">The line shown to the learner.</param>
/// <param name="HasFailed">True when the request itself failed, so the image can also go to the alternate recognizer.</param>
/// <param name="ManualFixes">The changes the AI review could not make, listed for the learner to make by hand.</param>
internal sealed record AiScoreImportOutcome(
    ScoreImportSelection? Selection, string Status, bool HasFailed, IReadOnlyList<string> ManualFixes)
{
    /// <summary>
    /// The import stopped before recognition (no usable key, AI not set up, no credit, plain HTTP, or no server): nothing
    /// was converted or saved, so the file can be imported without AI, or retried once the cause is fixed.
    /// </summary>
    internal bool IsRefused { get; init; }

    /// <summary>The learner has to enter their OpenRouter key again; any kept key is no use.</summary>
    internal bool NeedsKey { get; init; }

    /// <summary>What was left of the key's credit limit in US dollars before this review, or null when not known or unlimited.</summary>
    internal decimal? LimitRemaining { get; init; }
}
