using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

/// <summary>Browser/staff-controls.mjs presses the arrows.</summary>
public sealed class OctavePickerTests
{
    [Theory]
    [InlineData(1, "C1–C2", true, false)]
    [InlineData(4, "C4–C5", false, false)]
    [InlineData(8, "C8–C9", false, true)]
    public async Task Render_Octave_NamesItsKeysBetweenArrowsThatStopAtTheEnds(
        int octave,
        string expectedRange,
        bool isDownDisabled,
        bool isUpDisabled)
    {
        string html = await RenderAsync(octave);

        (string Name, bool IsDisabled, int Position)[] arrows = Regex.Matches(html, "<button([^>]*)>")
            .Select(button => (
                Regex.Match(button.Groups[1].Value, "aria-label=\"([^\"]+)\"").Groups[1].Value,
                Regex.IsMatch(button.Groups[1].Value, "\\sdisabled(\\s|=|$)"),
                button.Index))
            .ToArray();
        Assert.Equal(
            [("Octave down", isDownDisabled), ("Octave up", isUpDisabled)],
            arrows.Select(arrow => (arrow.Name, arrow.IsDisabled)));
        Assert.InRange(html.IndexOf($">{expectedRange}<", StringComparison.Ordinal), arrows[0].Position, arrows[1].Position);
    }

    private static async Task<string> RenderAsync(int octave)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = new Dictionary<string, object?> { [nameof(OctavePicker.Octave)] = octave };
        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<OctavePicker>(ParameterView.FromDictionary(parameters))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }
}
