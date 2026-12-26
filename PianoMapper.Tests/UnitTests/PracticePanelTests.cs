using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class PracticePanelTests
{
    private const string PlayOtherStaffLabel = "Play the other staff in timed practice";
    private const string OtherStaffVolumeLabel = "Other staff volume";

    /// <summary>Score note checking names its modes as the exercises do (SightReadingLabels), so one mode has one name.</summary>
    [Theory]
    [InlineData(NoteReadingMode.Off, "Off")]
    [InlineData(NoteReadingMode.PitchAndOrder, "Pitch only")]
    [InlineData(NoteReadingMode.PitchAndHold, "Pitch + hold")]
    [InlineData(NoteReadingMode.PitchAndHoldWithCursor, "Pitch + hold with cursor")]
    [InlineData(NoteReadingMode.PitchHoldAndRhythm, "Pitch + hold + rhythm")]
    public async Task PracticePanel_NoteCheckingSelected_ShowsTheExercisesNameForItsMode(NoteReadingMode mode, string label)
    {
        string html = await RenderAsync(new Dictionary<string, object?>
        {
            [nameof(PracticePanel.IdleNoteReadingMode)] = mode,
        });

        Assert.Equal(label, System.Net.WebUtility.HtmlDecode(GetListControl(html, "Note checking").Text));
    }

    [Fact]
    public async Task PracticePanel_PracticeActionsBelongToGrandStaff_ShowsSettingsAndFeedback()
    {
        string html = await RenderAsync(new Dictionary<string, object?>());

        Assert.DoesNotContain("Start / retry timed practice", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Abort practice", html, StringComparison.Ordinal);
        Assert.Contains("Practice staff", html, StringComparison.Ordinal);
        Assert.Contains("practice-tally", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Staff.Treble, true, true)]
    [InlineData(Staff.Bass, true, true)]
    [InlineData(null, true, false)]
    [InlineData(Staff.Treble, false, false)]
    public async Task PracticePanel_PracticeStaff_OffersTheOtherStaffOnlyWhenOneStaffCanBeChosen(
        Staff? selectedStaff,
        bool canChangeStaff,
        bool expectedEnabled)
    {
        string html = await RenderAsync(new Dictionary<string, object?>
        {
            [nameof(PracticePanel.SelectedStaff)] = selectedStaff,
            [nameof(PracticePanel.CanChangeStaff)] = canChangeStaff,
            [nameof(PracticePanel.PlayOtherStaff)] = true,
        });

        string checkbox = GetCheckboxBefore(html, PlayOtherStaffLabel);
        Assert.Contains("checked", checkbox, StringComparison.Ordinal);
        Assert.Equal(!expectedEnabled, checkbox.Contains("disabled", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(Staff.Treble, true, true, true)]
    [InlineData(Staff.Bass, true, true, true)]
    // The volume belongs to the other staff: it is set only while that is played.
    [InlineData(Staff.Treble, true, false, false)]
    [InlineData(null, true, true, false)]
    [InlineData(Staff.Treble, false, true, false)]
    public async Task PracticePanel_OtherStaffChoice_OffersItsVolumeOnlyWhileItIsPlayed(
        Staff? selectedStaff,
        bool canChangeStaff,
        bool playOtherStaff,
        bool expectedEnabled)
    {
        string html = await RenderAsync(new Dictionary<string, object?>
        {
            [nameof(PracticePanel.SelectedStaff)] = selectedStaff,
            [nameof(PracticePanel.CanChangeStaff)] = canChangeStaff,
            [nameof(PracticePanel.PlayOtherStaff)] = playOtherStaff,
        });

        Assert.Equal(!expectedEnabled, GetSelectedSegment(html, OtherStaffVolumeLabel).IsDisabled);
    }

    [Theory]
    [InlineData(0.3, "Quiet")]
    [InlineData(0.6, "Medium")]
    [InlineData(1.0, "Full")]
    public async Task PracticePanel_OtherStaffVolume_SelectsItsOption(double volume, string expectedOption)
    {
        string html = await RenderAsync(new Dictionary<string, object?>
        {
            [nameof(PracticePanel.SelectedStaff)] = Staff.Treble,
            [nameof(PracticePanel.CanChangeStaff)] = true,
            [nameof(PracticePanel.PlayOtherStaff)] = true,
            [nameof(PracticePanel.OtherStaffVolume)] = volume,
        });

        Assert.Equal(expectedOption, GetSelectedSegment(html, OtherStaffVolumeLabel).Text);
    }

    [Fact]
    public async Task PracticePanel_NoOtherStaffVolumeGiven_SelectsMedium()
    {
        string html = await RenderAsync(new Dictionary<string, object?>
        {
            [nameof(PracticePanel.SelectedStaff)] = Staff.Treble,
            [nameof(PracticePanel.CanChangeStaff)] = true,
            [nameof(PracticePanel.PlayOtherStaff)] = true,
        });

        Assert.Equal("Medium", GetSelectedSegment(html, OtherStaffVolumeLabel).Text);
    }

    [Theory]
    [InlineData(null, "Both staves")]
    [InlineData(Staff.Bass, "Bass")]
    public async Task PracticePanel_PracticeStaff_ShowsTheChosenStaff(Staff? selectedStaff, string expected)
    {
        string html = await RenderAsync(new Dictionary<string, object?>
        {
            [nameof(PracticePanel.SelectedStaff)] = selectedStaff,
            [nameof(PracticePanel.CanChangeStaff)] = true,
        });

        Assert.Equal(expected, GetSelectedSegment(html, "Practice staff").Text);
        Assert.DoesNotContain("<select", html, StringComparison.Ordinal);
    }

    /// <summary>
    /// The tally keeps the same entries before, during and after a run, so the box does not grow when the first grade
    /// comes in and push the grand staff below it down.
    /// </summary>
    [Fact]
    public async Task PracticePanel_RunSummaryComesIn_KeepsTheSameTallyEntries()
    {
        string[] expectedLabels =
            ["Accuracy", "Correct", "Wrong pitch", "Early", "Late", "Too short", "Too long", "Missed", "Extra"];

        string beforeRun = await RenderAsync(new Dictionary<string, object?>());
        string duringRun = await RenderAsync(new Dictionary<string, object?>
        {
            [nameof(PracticePanel.State)] = PracticeSessionState.Running,
            [nameof(PracticePanel.Summary)] = CreateSummary(0, (Verdict.Missed, 6)),
        });

        Assert.Equal(expectedLabels, GetTally(beforeRun).Select(entry => entry.Label));
        Assert.Equal(expectedLabels, GetTally(duringRun).Select(entry => entry.Label));
    }

    [Fact]
    public async Task PracticePanel_NoRunSummary_ShowsADashForEveryTallyValue()
    {
        string html = await RenderAsync(new Dictionary<string, object?>());

        Assert.All(GetTally(html), entry => Assert.Equal("–", entry.Value));
    }

    [Fact]
    public async Task PracticePanel_RunSummary_ShowsTheAccuracyAndEveryCountIncludingZeros()
    {
        string html = await RenderAsync(new Dictionary<string, object?>
        {
            [nameof(PracticePanel.State)] = PracticeSessionState.Running,
            [nameof(PracticePanel.Summary)] = CreateSummary(62.5, (Verdict.Correct, 5), (Verdict.Late, 2), (Verdict.Missed, 1)),
        });

        Assert.Equal(["62.5%", "5", "0", "0", "2", "0", "0", "1", "0"], GetTally(html).Select(entry => entry.Value));
    }

    /// <summary>A timed run grades what Note checking says: a zero for the rest would read as "nothing was late".</summary>
    [Theory]
    [InlineData(NoteReadingMode.PitchAndOrder, new[] { "100.0%", "8", "0", "–", "–", "–", "–", "0", "0" })]
    [InlineData(NoteReadingMode.PitchAndHold, new[] { "100.0%", "8", "0", "–", "–", "0", "0", "0", "0" })]
    [InlineData(NoteReadingMode.PitchHoldAndRhythm, new[] { "100.0%", "8", "0", "0", "0", "0", "0", "0", "0" })]
    public async Task PracticePanel_RunSummary_ShowsADashForWhatTheModeDoesNotGrade(NoteReadingMode mode, string[] expected)
    {
        string html = await RenderAsync(new Dictionary<string, object?>
        {
            [nameof(PracticePanel.State)] = PracticeSessionState.Running,
            [nameof(PracticePanel.IdleNoteReadingMode)] = mode,
            [nameof(PracticePanel.Summary)] = CreateSummary(100, (Verdict.Correct, 8)),
        });

        Assert.Equal(expected, GetTally(html).Select(entry => entry.Value));
    }

    private static GradingSummary CreateSummary(double accuracyPercent, params (Verdict Verdict, int Count)[] counts)
    {
        var allCounts = Enum.GetValues<Verdict>().ToDictionary(verdict => verdict, _ => 0);
        foreach (var (verdict, count) in counts)
        {
            allCounts[verdict] = count;
        }

        return new GradingSummary(accuracyPercent, allCounts);
    }

    private static IReadOnlyList<(string Label, string Value)> GetTally(string html)
    {
        Match tally = Regex.Match(html, "<dl class=\"practice-tally\"[^>]*>(.*?)</dl>", RegexOptions.Singleline);
        Assert.True(tally.Success, "The practice panel has no tally.");
        return Regex.Matches(tally.Groups[1].Value, "<dt>(.*?)</dt>\\s*<dd>(.*?)</dd>", RegexOptions.Singleline)
            .Select(entry => (
                System.Net.WebUtility.HtmlDecode(entry.Groups[1].Value.Trim()),
                System.Net.WebUtility.HtmlDecode(entry.Groups[2].Value.Trim())))
            .ToArray();
    }

    private static async Task<string> RenderAsync(Dictionary<string, object?> parameters)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<PracticePanel>(ParameterView.FromDictionary(parameters))).ToHtmlString());
    }

    /// <summary>The closed list control with this accessible name: its text and whether it is disabled.</summary>
    private static (string Text, bool IsDisabled) GetListControl(string html, string label)
    {
        Match control = Regex.Matches(html, "<div([^>]*role=\"combobox\"[^>]*)>(.*?)</div>", RegexOptions.Singleline)
            .Single(match => match.Groups[1].Value.Contains($"aria-label=\"{label}\"", StringComparison.Ordinal));
        return (
            Regex.Replace(control.Groups[2].Value, "<[^>]+>", string.Empty).Trim(),
            control.Groups[1].Value.Contains("aria-disabled=\"true\"", StringComparison.Ordinal));
    }

    private static (string Text, bool IsDisabled) GetSelectedSegment(string html, string label)
    {
        Match group = Regex.Match(html, $"""role="radiogroup" aria-label="{label}">(.*?)</div>""", RegexOptions.Singleline);
        Assert.True(group.Success, $"No segmented picker for {label}.");
        Match option = Assert.Single(Regex.Matches(group.Value, "<label[^>]*>\\s*(<input[^>]*type=\"radio\"[^>]*>)(.*?)</label>", RegexOptions.Singleline)
            .Where(match => Regex.IsMatch(match.Groups[1].Value, @"\schecked[\s>=/]")));
        return (option.Groups[2].Value.Trim(), Regex.IsMatch(option.Groups[1].Value, @"\sdisabled[\s>=/]"));
    }

    private static string GetCheckboxBefore(string html, string label)
    {
        int labelIndex = html.IndexOf(label, StringComparison.Ordinal);
        Assert.InRange(labelIndex, 0, int.MaxValue);
        int inputIndex = html.LastIndexOf("<input", labelIndex, StringComparison.Ordinal);
        Assert.InRange(inputIndex, 0, int.MaxValue);
        return html[inputIndex..html.IndexOf('>', inputIndex)];
    }

    private sealed class UnusedJsRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");
    }
}
