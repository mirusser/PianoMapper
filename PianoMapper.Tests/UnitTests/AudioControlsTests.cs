using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class AudioControlsTests
{
    [Fact]
    public async Task AudioControls_Rendered_ShowsConnectionAndAudioMenuBeforeTheAudioSettings()
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<AudioControls>()).ToHtmlString());

        int connection = html.IndexOf("MIDI not connected", StringComparison.Ordinal);
        int menu = html.IndexOf("popovertarget=\"audio-controls-popover\"", StringComparison.Ordinal);
        int enableAudio = html.IndexOf("Enable audio", StringComparison.Ordinal);
        int soundSources = html.IndexOf("sound-source-picker", StringComparison.Ordinal);
        Assert.InRange(connection, 0, int.MaxValue);
        Assert.True(menu > connection, "The Audio menu should follow the MIDI status.");
        Assert.True(enableAudio > menu, "Enable audio should be inside the menu.");
        Assert.True(soundSources > enableAudio, "The sound sources should follow Enable audio.");
        Assert.Contains("Connect MIDI piano", html, StringComparison.Ordinal);
        Assert.DoesNotContain("control-card", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Play test note", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Show input latency", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, false, "MIDI not connected", "Connect MIDI piano", false)]
    [InlineData(true, false, "MIDI connected", "Reconnect MIDI piano", false)]
    [InlineData(false, true, "Connecting MIDI", "Connect MIDI piano", true)]
    public async Task AudioControls_ConnectionState_ShowsStatusAndPreservesRetryAction(
        bool hasConnection, bool isConnecting, string status, string action, bool isDisabled)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(AudioControls.HasMidiConnection)] = hasConnection,
            [nameof(AudioControls.IsMidiConnecting)] = isConnecting,
            [nameof(AudioControls.MidiInputSummary)] = "Digital Piano",
            [nameof(AudioControls.MidiOutputSummary)] = "Digital Piano Output",
            [nameof(AudioControls.MidiStatus)] = "MIDI status details",
        });
        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<AudioControls>(parameters)).ToHtmlString());

        string connectionButton = Regex.Match(html, "<button[^>]*header-midi-button[^>]*>").Value;
        Assert.Contains(status, connectionButton, StringComparison.Ordinal);
        Assert.Contains(action, connectionButton, StringComparison.Ordinal);
        Assert.Equal(isDisabled, connectionButton.Contains("disabled", StringComparison.Ordinal));
        Assert.Contains("Digital Piano", html, StringComparison.Ordinal);
        Assert.Contains("Digital Piano Output", html, StringComparison.Ordinal);
        Assert.Contains("MIDI status details", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AudioControls_AudioFailure_ShowsTheErrorInsideThePopover()
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(AudioControls.AudioError)] = "Audio could not start. Select Enable audio to try again.",
        });
        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<AudioControls>(parameters)).ToHtmlString());

        Assert.Contains("audio-control-error", html, StringComparison.Ordinal);
        Assert.Contains("Audio could not start. Select Enable audio to try again.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AudioControls_Rendered_OffersThisDeviceAndMidiPianoAsSoundSources()
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<AudioControls>()).ToHtmlString());

        // Read from the picker alone: "Connect MIDI piano" beside it contains one of the names.
        string picker = html[html.IndexOf("sound-source-picker", StringComparison.Ordinal)..];
        string[] labels = [.. Regex.Matches(picker, "<button[^>]*>([^<]*)</button>").Select(match => match.Groups[1].Value.Trim())];
        Assert.Equal(["This device", "MIDI piano"], labels);
    }
}
