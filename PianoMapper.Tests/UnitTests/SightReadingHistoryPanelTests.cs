using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class SightReadingHistoryPanelTests
{
    /// <summary>Like the Loaded score card, the panel folds away from its heading and starts open.</summary>
    [Fact]
    public async Task Panel_IsACollapsibleCardThatStartsOpen_WithTheTitleAndHideInItsHeading()
    {
        string html = await RenderAsync();

        Match card = Regex.Match(html, "^\\s*<details([^>]*)>\\s*<summary([^>]*)>(.*?)</summary>", RegexOptions.Singleline);
        Assert.True(card.Success, "The panel is not a <details> card with a <summary> heading.");
        Assert.Contains("settings-card", card.Groups[1].Value, StringComparison.Ordinal);
        Assert.Matches("\\sopen[\\s>=]|\\sopen$", card.Groups[1].Value);
        Assert.Contains("control-card-heading", card.Groups[2].Value, StringComparison.Ordinal);
        Assert.Contains("Progress</h2>", card.Groups[3].Value, StringComparison.Ordinal);
        Assert.Matches("<button[^>]*panel-hide-button[^>]*>\\s*Hide\\s*</button>", card.Groups[3].Value);
        Assert.EndsWith("</details>", html.TrimEnd(), StringComparison.Ordinal);
    }

    private static async Task<string> RenderAsync()
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = new Dictionary<string, object?>
        {
            [nameof(SightReadingHistoryPanel.Hide)] = EventCallback.Empty,
        };
        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<SightReadingHistoryPanel>(
                ParameterView.FromDictionary(parameters))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }

    private sealed class UnusedJsRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");
    }
}
