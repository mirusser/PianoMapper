using PianoMapper.Scores;

namespace PianoMapper.Server.Omr;

/// <summary>
/// AI score review settings (configuration section <c>AiScoreReview</c>). The byte limits default to their maximum
/// and may only be lowered.
/// </summary>
internal sealed record OpenRouterScoreReviewOptions(
    bool IsEnabled,
    string? ApiKey,
    string? Model,
    Uri Endpoint,
    TimeSpan Timeout,
    int MaximumImageBytes = ScoreImageApi.MaximumImageBytes,
    int MaximumXmlBytes = MusicXmlArchive.MaximumXmlBytes,
    int MaximumResponseBytes = OpenRouterScoreReviewOptions.DefaultMaximumResponseBytes)
{
    internal const string DefaultEndpoint = "https://openrouter.ai/api/v1/chat/completions";
    internal const int DefaultTimeoutSeconds = 120;
    internal const int MaximumTimeoutSeconds = 3600;
    internal const int DefaultMaximumResponseBytes = 128 * 1024;

    /// <summary>Enabled with a key and a model: what the capability route reports and what a review requires.</summary>
    internal bool IsAvailable => IsEnabled && !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(Model);
}
