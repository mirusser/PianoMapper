using PianoMapper.Scores;

namespace PianoMapper.Server.Omr;

/// <summary>
/// Reads the <c>AiScoreReview</c> settings. They are validated only when AI review is enabled, so a typo in an unused
/// setting does not stop the host; an invalid value then names its setting. A missing model does not stop the host
/// either: AI review is then reported as unavailable. There is no key setting: each learner brings their own.
/// </summary>
internal static class OpenRouterScoreReviewConfiguration
{
    internal const string SectionName = "AiScoreReview";

    internal static OpenRouterScoreReviewOptions Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var section = configuration.GetSection(SectionName);
        var disabled = new OpenRouterScoreReviewOptions(false, null,
            new Uri(OpenRouterScoreReviewOptions.DefaultEndpoint),
            TimeSpan.FromSeconds(OpenRouterScoreReviewOptions.DefaultTimeoutSeconds));
        if (!section.GetValue("Enabled", false))
        {
            return disabled;
        }

        string endpoint = section["Endpoint"] ?? OpenRouterScoreReviewOptions.DefaultEndpoint;
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out Uri? endpointUri) || endpointUri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(endpointUri.UserInfo) || !string.IsNullOrEmpty(endpointUri.Query) ||
            !string.IsNullOrEmpty(endpointUri.Fragment))
        {
            throw new InvalidOperationException(
                $"{SectionName}:Endpoint must be an absolute HTTPS URL without credentials, a query or a fragment.");
        }

        int timeoutSeconds = ReadBounded(section, "TimeoutSeconds",
            OpenRouterScoreReviewOptions.DefaultTimeoutSeconds, OpenRouterScoreReviewOptions.MaximumTimeoutSeconds);
        return disabled with
        {
            IsEnabled = true,
            Model = section["Model"],
            Endpoint = endpointUri,
            Timeout = TimeSpan.FromSeconds(timeoutSeconds),
            MaximumImageBytes = ReadBounded(section, "MaximumImageBytes", ScoreImageApi.MaximumImageBytes, ScoreImageApi.MaximumImageBytes),
            MaximumXmlBytes = ReadBounded(section, "MaximumXmlBytes", MusicXmlArchive.MaximumXmlBytes, MusicXmlArchive.MaximumXmlBytes),
            MaximumResponseBytes = ReadBounded(section, "MaximumResponseBytes",
                OpenRouterScoreReviewOptions.DefaultMaximumResponseBytes, OpenRouterScoreReviewOptions.DefaultMaximumResponseBytes),
        };
    }

    private static int ReadBounded(IConfigurationSection section, string key, int defaultValue, int maximum)
    {
        int value = section.GetValue(key, defaultValue);
        return value >= 1 && value <= maximum
            ? value
            : throw new InvalidOperationException($"{SectionName}:{key} must be between 1 and {maximum}.");
    }
}
