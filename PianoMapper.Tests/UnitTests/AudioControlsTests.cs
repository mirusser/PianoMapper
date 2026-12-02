using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class AudioControlsTests
{
    [Fact]
    public async Task AudioControls_Rendered_PutsConnectMidiRightOfTheSoundSourcesAndNoTestNoteButtons()
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<AudioControls>()).ToHtmlString());

        int fp10 = html.IndexOf("FP-10", StringComparison.Ordinal);
        int connectMidi = html.IndexOf("Connect MIDI piano", StringComparison.Ordinal);
        Assert.InRange(fp10, 0, int.MaxValue);
        Assert.True(connectMidi > fp10, "Connect MIDI piano should follow the FP-10 sound source.");
        Assert.DoesNotContain("control-group-label", html, StringComparison.Ordinal);
        Assert.DoesNotContain("control-group", html[fp10..connectMidi], StringComparison.Ordinal);
        Assert.DoesNotContain("audio-midi-heading", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Play test note", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Show input latency", html, StringComparison.Ordinal);
    }
}
