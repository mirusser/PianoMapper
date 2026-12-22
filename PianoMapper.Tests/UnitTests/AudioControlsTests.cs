using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class AudioControlsTests
{
    [Fact]
    public async Task AudioControls_Rendered_PutsConnectMidiBetweenEnableAudioAndTheSoundSourcesAndNoTestNoteButtons()
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<AudioControls>()).ToHtmlString());

        int enableAudio = html.IndexOf("Enable audio", StringComparison.Ordinal);
        int connectMidi = html.IndexOf("Connect MIDI piano", StringComparison.Ordinal);
        int pcPiano = html.IndexOf("PC piano", StringComparison.Ordinal);
        Assert.InRange(enableAudio, 0, int.MaxValue);
        Assert.True(connectMidi > enableAudio, "Connect MIDI piano should follow Enable audio.");
        Assert.True(pcPiano > connectMidi, "The sound sources should follow Connect MIDI piano.");
        Assert.DoesNotContain("control-group-label", html, StringComparison.Ordinal);
        Assert.DoesNotContain("control-group", html[enableAudio..pcPiano], StringComparison.Ordinal);
        Assert.DoesNotContain("audio-midi-heading", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Play test note", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Show input latency", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AudioControls_Rendered_OffersPcPianoAndFp10ButNotSynth()
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<AudioControls>()).ToHtmlString());

        Assert.Contains("PC piano", html, StringComparison.Ordinal);
        Assert.Contains("FP-10", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Synth", html, StringComparison.Ordinal);
    }
}
