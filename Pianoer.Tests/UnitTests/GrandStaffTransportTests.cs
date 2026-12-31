using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pianoer.Web.Components;

namespace Pianoer.Tests.UnitTests;

/// <summary>Browser/free-play-stop.mjs presses Stop in free play.</summary>
public sealed class GrandStaffTransportTests
{
    [Theory]
    [InlineData(false, false, "Stop score", true)]
    [InlineData(true, false, "Stop score", false)]
    [InlineData(false, true, "Stop free play", false)]
    public async Task Render_Stop_IsNamedAfterWhatItStopsAndDisabledWithNothingToStop(
        bool isPlaybackActive,
        bool canStopFreePlay,
        string expectedName,
        bool isDisabled)
    {
        string html = await RenderAsync(isPlaybackActive, canStopFreePlay);

        string stop = Assert.Single(
            Regex.Matches(html, "<button([^>]*)>").Select(button => button.Groups[1].Value),
            attributes => attributes.Contains("staff-transport-stop", StringComparison.Ordinal));
        Assert.Contains($"aria-label=\"{expectedName}\"", stop, StringComparison.Ordinal);
        Assert.Contains($"title=\"{expectedName}\"", stop, StringComparison.Ordinal);
        Assert.Equal(isDisabled, Regex.IsMatch(stop, "\\sdisabled(\\s|=|$)"));
    }

    private static async Task<string> RenderAsync(bool isPlaybackActive, bool canStopFreePlay)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = new Dictionary<string, object?>
        {
            [nameof(GrandStaffTransport.IsPlaybackActive)] = isPlaybackActive,
            [nameof(GrandStaffTransport.CanStopFreePlay)] = canStopFreePlay,
        };
        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<GrandStaffTransport>(ParameterView.FromDictionary(parameters))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }
}
