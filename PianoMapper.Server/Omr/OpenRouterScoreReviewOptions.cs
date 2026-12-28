using PianoMapper.Scores;

namespace PianoMapper.Server.Omr;

/// <summary>
/// AI score review settings (configuration section <c>AiScoreReview</c>). The byte limits default to their maximum
/// and may only be lowered. There is no key here: each learner brings their own OpenRouter key.
/// </summary>
internal sealed record OpenRouterScoreReviewOptions(
    bool IsEnabled,
    string? Model,
    Uri Endpoint,
    TimeSpan Timeout,
    int MaximumImageBytes = ScoreImageApi.MaximumImageBytes,
    int MaximumXmlBytes = OpenRouterScoreReviewOptions.DefaultMaximumXmlBytes,
    int MaximumResponseBytes = OpenRouterScoreReviewOptions.DefaultMaximumResponseBytes)
{
    internal const string DefaultEndpoint = "https://openrouter.ai/api/v1/chat/completions";

    /// <summary>Where a learner's key is checked, whatever <see cref="Endpoint"/> says: OpenRouter's own key route.</summary>
    internal const string KeyEndpoint = "https://openrouter.ai/api/v1/key";

    internal const int DefaultTimeoutSeconds = 120;
    internal const int MaximumTimeoutSeconds = 3600;

    /// <summary>Smaller than a recognized score may be: the learner pays for every part of it that the model reads.</summary>
    internal const int DefaultMaximumXmlBytes = 1024 * 1024;

    internal const int DefaultMaximumResponseBytes = 128 * 1024;

    /// <summary>Enabled with a model: what the AI routes require and the capability route reports.</summary>
    internal bool IsAvailable => IsEnabled && !string.IsNullOrWhiteSpace(Model);
}
