using Microsoft.Extensions.Configuration;
using PianoMapper.Scores;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class OpenRouterScoreReviewConfigurationTests
{
    [Fact]
    public void Read_DisabledWithInvalidValues_IgnoresThemAndReportsUnavailable()
    {
        var options = OpenRouterScoreReviewConfiguration.Read(Configuration(new()
        {
            ["AiScoreReview:Enabled"] = "false",
            ["AiScoreReview:Endpoint"] = "http://example.test/insecure",
            ["AiScoreReview:TimeoutSeconds"] = "0",
            ["AiScoreReview:MaximumXmlBytes"] = "lots",
        }));

        Assert.False(options.IsEnabled);
        Assert.False(options.IsAvailable);
    }

    [Fact]
    public void Read_NothingConfigured_IsDisabled() =>
        Assert.False(OpenRouterScoreReviewConfiguration.Read(Configuration(new())).IsEnabled);

    [Fact]
    public void Read_EnabledWithDefaults_UsesTheDocumentedDefaults()
    {
        var options = OpenRouterScoreReviewConfiguration.Read(Configuration(new()
        {
            ["AiScoreReview:Enabled"] = "true",
            ["AiScoreReview:Model"] = "example/vision",
        }));

        Assert.True(options.IsAvailable);
        Assert.Equal(new Uri("https://openrouter.ai/api/v1/chat/completions"), options.Endpoint);
        Assert.Equal(TimeSpan.FromSeconds(120), options.Timeout);
        Assert.Equal(ScoreImageApi.MaximumImageBytes, options.MaximumImageBytes);
        Assert.Equal(1024 * 1024, options.MaximumXmlBytes);
        Assert.Equal(128 * 1024, options.MaximumResponseBytes);
    }

    [Fact]
    public void Read_EnabledWithoutModel_StartsButIsUnavailable()
    {
        var options = OpenRouterScoreReviewConfiguration.Read(Configuration(new() { ["AiScoreReview:Enabled"] = "true" }));

        Assert.True(options.IsEnabled);
        Assert.False(options.IsAvailable);
    }

    // Each learner brings their own key, so a key left in the server settings neither enables review nor is read.
    [Theory]
    [InlineData(null, false)]
    [InlineData("example/vision", true)]
    public void Read_LeftoverServerKey_DoesNotDecideAvailability(string? model, bool expected)
    {
        var options = OpenRouterScoreReviewConfiguration.Read(Configuration(new()
        {
            ["AiScoreReview:Enabled"] = "true",
            ["AiScoreReview:ApiKey"] = "sk-or-v1-leftover",
            ["AiScoreReview:Model"] = model,
        }));

        Assert.Equal(expected, options.IsAvailable);
        Assert.DoesNotContain("sk-or-v1-leftover", options.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Read_EnabledWithLoweredLimits_KeepsThem()
    {
        var options = OpenRouterScoreReviewConfiguration.Read(Configuration(new()
        {
            ["AiScoreReview:Enabled"] = "true",
            ["AiScoreReview:TimeoutSeconds"] = "30",
            ["AiScoreReview:MaximumImageBytes"] = "1000",
            ["AiScoreReview:MaximumXmlBytes"] = "2000",
            ["AiScoreReview:MaximumResponseBytes"] = "3000",
        }));

        Assert.Equal(TimeSpan.FromSeconds(30), options.Timeout);
        Assert.Equal(1000, options.MaximumImageBytes);
        Assert.Equal(2000, options.MaximumXmlBytes);
        Assert.Equal(3000, options.MaximumResponseBytes);
    }

    [Theory]
    [InlineData("Endpoint", "http://openrouter.ai/api/v1/chat/completions")]
    [InlineData("Endpoint", "https://user:pass@openrouter.ai/api/v1/chat/completions")]
    [InlineData("Endpoint", "https://openrouter.ai/api/v1/chat/completions?x=1")]
    [InlineData("Endpoint", "https://example.test/api/v1/chat/completions")]
    [InlineData("Endpoint", "https://openrouter.ai:8443/api/v1/chat/completions")]
    [InlineData("Endpoint", "https://openrouter.ai/api/v1/other")]
    [InlineData("Endpoint", "relative/path")]
    [InlineData("TimeoutSeconds", "0")]
    [InlineData("TimeoutSeconds", "3601")]
    [InlineData("TimeoutSeconds", "soon")]
    [InlineData("MaximumImageBytes", "10485761")]
    [InlineData("MaximumXmlBytes", "0")]
    [InlineData("MaximumResponseBytes", "131073")]
    public void Read_EnabledWithAnInvalidValue_FailsNamingTheSetting(string key, string value)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => OpenRouterScoreReviewConfiguration.Read(Configuration(new()
        {
            ["AiScoreReview:Enabled"] = "true",
            [$"AiScoreReview:{key}"] = value,
        })));

        Assert.Contains($"AiScoreReview:{key}", exception.Message, StringComparison.Ordinal);
    }

    private static IConfiguration Configuration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();
}
