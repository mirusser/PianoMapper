namespace PianoMapper.Server.Omr;

/// <param name="LimitRemaining">
/// For an accepted key, what is left of its credit limit in US dollars, or null when it has no limit; otherwise null.
/// </param>
internal sealed record OpenRouterKeyCheck(OpenRouterKeyStatus Status, decimal? LimitRemaining);
