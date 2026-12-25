using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class PanelHideButtonTests
{
    [Fact]
    public async Task PanelHideButton_Rendered_IsAnIconNamedAfterItsPanelWithATooltip()
    {
        await using ServiceProvider services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<PanelHideButton>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(PanelHideButton.Panel)] = "Scores",
            }))).ToHtmlString());

        Match button = Regex.Match(html, "^<button(?<attributes>[^>]*)>\\s*(?<content>.*?)\\s*</button>\\s*$", RegexOptions.Singleline);
        Assert.True(button.Success, html);
        Assert.Contains("panel-hide-button", button.Groups["attributes"].Value, StringComparison.Ordinal);
        Assert.Contains("type=\"button\"", button.Groups["attributes"].Value, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Hide Scores\"", button.Groups["attributes"].Value, StringComparison.Ordinal);
        Assert.Contains("data-tooltip=\"Hide\"", button.Groups["attributes"].Value, StringComparison.Ordinal);
        Assert.Matches("^<svg[^>]*aria-hidden=\"true\"[^>]*>.*<path.*</svg>$", button.Groups["content"].Value.ReplaceLineEndings(" "));
    }
}
