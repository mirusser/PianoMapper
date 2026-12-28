using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class StaffMetronomeTests
{
    [Theory]
    [InlineData(false, "Start metronome")]
    [InlineData(true, "Stop metronome")]
    public async Task StaffMetronome_Rendered_IsAButtonNamedAfterWhatAPressDoes(bool isRunning, string name)
    {
        string button = GetButton(await RenderAsync(new TimeSignature(4, new NoteValue(4)), beatsPerMinute: 120, isRunning));

        Assert.Contains("type=\"button\"", button, StringComparison.Ordinal);
        Assert.Contains($"aria-label=\"{name}\"", button, StringComparison.Ordinal);
        Assert.Contains($"title=\"{name}\"", button, StringComparison.Ordinal);
        Assert.DoesNotContain("disabled", button, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StaffMetronome_WhileSomethingElseOwnsTheClick_IsDisabled() => Assert.Contains(
        "disabled",
        GetButton(await RenderAsync(new TimeSignature(4, new NoteValue(4)), beatsPerMinute: 120, canToggle: false)),
        StringComparison.Ordinal);

    [Fact]
    public async Task StaffMetronome_SlowTempo_HasItsWeightHigherThanAFastOne()
    {
        var fourFour = new TimeSignature(4, new NoteValue(4));

        double slow = GetWeightHeight(await RenderAsync(fourFour, beatsPerMinute: 40));
        double medium = GetWeightHeight(await RenderAsync(fourFour, beatsPerMinute: 100));
        double fast = GetWeightHeight(await RenderAsync(fourFour, beatsPerMinute: 208));

        Assert.True(slow > medium && medium > fast, $"Heights {slow}, {medium} and {fast}.");
    }

    /// <summary>The BPM of 6/8 counts eighth notes, and the arm swings once for three of them.</summary>
    [Fact]
    public async Task StaffMetronome_CompoundMeter_HasItsWeightAtTheDottedBeatsTempo() => Assert.Equal(
        GetWeightHeight(await RenderAsync(new TimeSignature(2, new NoteValue(4)), beatsPerMinute: 60)),
        GetWeightHeight(await RenderAsync(new TimeSignature(6, new NoteValue(8)), beatsPerMinute: 180)));

    /// <summary>How the playing lands has the same three entries from the start, so the first key does not make the panel grow.</summary>
    [Fact]
    public async Task TempoFeedback_WithAndWithoutNotes_ShowsTheSameEntries()
    {
        var grid = new MetronomeGrid(TimeSpan.FromSeconds(10), new Tempo(120), new TimeSignature(4, new NoteValue(4)));
        var feedback = new TempoFeedbackTracker();

        Assert.Equal(["Last note: –", "On time: –", "Median: –"], GetEntries(await RenderFeedbackAsync(null)));
        Assert.Equal(["Last note: –", "On time: –", "Median: –"], GetEntries(await RenderFeedbackAsync(feedback)));

        feedback.Record(TimeSpan.FromSeconds(10.51), grid, TimeSpan.FromMilliseconds(60));

        Assert.Equal(["Last note: On time", "On time: 1/1", "Median: +10 ms"], GetEntries(await RenderFeedbackAsync(feedback)));

        feedback.Record(TimeSpan.FromSeconds(11.1), grid, TimeSpan.FromMilliseconds(60));

        Assert.Equal(["Last note: +100 ms late", "On time: 1/2", "Median: +55 ms"], GetEntries(await RenderFeedbackAsync(feedback)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MetronomeControls_TurnedOffInStaffView_AreDisabledAndSayWhy(bool isTurnedOff)
    {
        string html = await RenderAsync<MetronomeControls>(new()
        {
            [nameof(MetronomeControls.CanToggle)] = true,
            [nameof(MetronomeControls.IsTurnedOff)] = isTurnedOff,
        });

        Assert.Equal(isTurnedOff, GetButton(html).Contains("disabled", StringComparison.Ordinal));
        Assert.Equal(isTurnedOff, html.Contains("Metronome is off in Staff view.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TimingGauge_WithNotes_ShowsHowTheyLandedAndNoBeat()
    {
        string html = await RenderAsync<TimingGauge>(new()
        {
            [nameof(TimingGauge.State)] = new TimingGaugeState([TimeSpan.FromMilliseconds(10)], TimeSpan.FromMilliseconds(60)),
        });

        Assert.Contains("On time", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Beat", html, StringComparison.Ordinal);
    }

    private static Task<string> RenderFeedbackAsync(TempoFeedbackTracker? feedback) =>
        RenderAsync<TempoFeedback>(new() { [nameof(TempoFeedback.Feedback)] = feedback });

    private static IEnumerable<string> GetEntries(string html) => Regex
        .Matches(html, @"<dt>(?<name>.*?)</dt>\s*<dd[^>]*>(?<value>.*?)</dd>")
        .Select(entry => $"{entry.Groups["name"].Value}: {entry.Groups["value"].Value}");

    private static string GetButton(string html) => Regex.Match(html, "<button[^>]*>").Value;

    private static double GetWeightHeight(string html) => double.Parse(
        Regex.Match(html, @"translate\(0 -(?<height>[\d.]+)\)").Groups["height"].Value,
        CultureInfo.InvariantCulture);

    private static Task<string> RenderAsync(
        TimeSignature timeSignature, double beatsPerMinute, bool isRunning = false, bool canToggle = true) =>
        RenderAsync<StaffMetronome>(new()
        {
            [nameof(StaffMetronome.TimeSignature)] = timeSignature,
            [nameof(StaffMetronome.Tempo)] = new Tempo(beatsPerMinute),
            [nameof(StaffMetronome.IsRunning)] = isRunning,
            [nameof(StaffMetronome.CanToggle)] = canToggle,
        });

    private static async Task<string> RenderAsync<TComponent>(Dictionary<string, object?> parameters)
        where TComponent : IComponent
    {
        await using ServiceProvider services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        return System.Net.WebUtility.HtmlDecode(await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<TComponent>(ParameterView.FromDictionary(parameters))).ToHtmlString()));
    }
}
