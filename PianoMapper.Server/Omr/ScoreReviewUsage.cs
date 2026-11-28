namespace PianoMapper.Server.Omr;

/// <summary>What the provider reported about a review it answered. Any field may be absent; absent cost is not free.</summary>
internal sealed record ScoreReviewUsage(
    string? Model,
    string? Provider,
    int? InputTokens,
    int? OutputTokens,
    decimal? CostUsd);
