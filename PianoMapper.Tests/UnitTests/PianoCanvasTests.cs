using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class PianoCanvasTests
{
    private const string KeyboardHeading = "id=\"full-piano-keyboard-heading\"";
    private const string HiddenWaveform = "<figure id=\"waveform-analysis-panel\" class=\"analysis-panel\" hidden";
    private const string HiddenSpectrum = "<figure id=\"spectrum-analysis-panel\" class=\"analysis-panel\" hidden";
    private const string HiddenNotationHelp = "<details class=\"learning-disclosure visualization-help\" hidden";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PianoCanvas_ShowsKeyboard_RendersThe88KeyPianoOnlyWhenShown(bool showsKeyboard)
    {
        string html = await RenderCanvasAsync(showsKeyboard: showsKeyboard);

        Assert.Equal(showsKeyboard, html.Contains(KeyboardHeading, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task PianoCanvas_AnalysisPanels_ShowOnlyThePanelsThePageShows(bool showsWaveform, bool showsSpectrum)
    {
        string html = await RenderCanvasAsync(showsWaveform: showsWaveform, showsFrequencySpectrum: showsSpectrum);

        Assert.Equal(!showsWaveform, html.Contains(HiddenWaveform, StringComparison.Ordinal));
        Assert.Equal(!showsSpectrum, html.Contains(HiddenSpectrum, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PianoCanvas_ShowsNotationHelp_HidesTheHelpOnlyWhenTheMenuDoes(bool showsNotationHelp)
    {
        string html = await RenderCanvasAsync(showsNotationHelp: showsNotationHelp);

        Assert.Contains("Read the notation and sound views", html, StringComparison.Ordinal);
        Assert.Equal(!showsNotationHelp, html.Contains(HiddenNotationHelp, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, false, "Free play")]
    [InlineData(true, false, "Loaded score")]
    [InlineData(true, true, "Note-reading exercise")]
    public async Task PianoCanvas_Rendered_KeepsStaffViewClosedBesideTheColorKey(
        bool isScoreView, bool isExerciseView, string context)
    {
        string html = await RenderCanvasAsync(isScoreView: isScoreView, isExerciseView: isExerciseView);

        Assert.Contains(context, html, StringComparison.Ordinal);
        Assert.Contains("aria-expanded=\"false\" aria-controls=\"grand-staff-view-options\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"grand-staff-view-options\"", html, StringComparison.Ordinal);
        Assert.Contains("Staff view", html, StringComparison.Ordinal);
        Assert.Contains("Color key", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Light mode", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PianoCanvas_Rendered_LeavesShowingPanelsToThePanelMenu()
    {
        string html = await RenderCanvasAsync(showsKeyboard: true, showsWaveform: true, showsFrequencySpectrum: true);

        Assert.DoesNotContain("Additional views", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Show waveform", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Hide 88-key piano", html, StringComparison.Ordinal);
    }

    private static async Task<string> RenderCanvasAsync(
        bool showsKeyboard = false,
        bool showsWaveform = false,
        bool showsFrequencySpectrum = false,
        bool showsNotationHelp = true,
        bool isScoreView = false,
        bool isExerciseView = false)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<PianoCanvas>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(PianoCanvas.ShowsKeyboard)] = showsKeyboard,
                [nameof(PianoCanvas.ShowsWaveform)] = showsWaveform,
                [nameof(PianoCanvas.ShowsFrequencySpectrum)] = showsFrequencySpectrum,
                [nameof(PianoCanvas.ShowsNotationHelp)] = showsNotationHelp,
                [nameof(PianoCanvas.IsScoreView)] = isScoreView,
                [nameof(PianoCanvas.IsExerciseView)] = isExerciseView,
            }))).ToHtmlString());
    }

    private sealed class UnusedJsRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");
    }
}
