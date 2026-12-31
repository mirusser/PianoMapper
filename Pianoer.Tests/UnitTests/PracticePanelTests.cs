using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Components;
using Pianoer.Web.Practice;

namespace Pianoer.Tests.UnitTests;

public sealed class PracticePanelTests
{
    private const string PlayOtherStaffLabel = "Hear other staff in Play along";
    private const string OtherStaffVolumeLabel = "Other staff volume";

    /// <summary>Score note checking names its modes as the exercises do (SightReadingLabels), so one mode has one name.</summary>
    [Theory]
    [InlineData(NoteReadingMode.Off, "Off")]
    [InlineData(NoteReadingMode.PitchAndOrder, "Pitch only")]
    [InlineData(NoteReadingMode.PitchAndHold, "Pitch + hold")]
    [InlineData(NoteReadingMode.PitchAndHoldWithCursor, "Pitch + hold with cursor")]
    [InlineData(NoteReadingMode.PitchAndRhythm, "Pitch + rhythm")]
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
    public async Task PracticePanel_PracticeActionsBelongToGrandStaff_ShowsSettings()
    {
        string html = await RenderAsync(new Dictionary<string, object?>());

        Assert.DoesNotContain("Start / retry timed practice", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Abort practice", html, StringComparison.Ordinal);
        Assert.Contains("Practice staff", html, StringComparison.Ordinal);
        Assert.Contains("Repeat passage", html, StringComparison.Ordinal);
    }

    /// <summary>The same three choices as the exercises', for the timed run.</summary>
    [Theory]
    [InlineData(ExerciseMetronome.On, false, false, false)]
    [InlineData(ExerciseMetronome.CountInOnly, false, false, false)]
    [InlineData(ExerciseMetronome.Off, true, false, true)]
    [InlineData(ExerciseMetronome.On, false, true, true)]
    public async Task PracticePanel_Metronome_ShowsTheChoiceAndLocksItInARunOrWhenTurnedOff(
        ExerciseMetronome choice, bool isActive, bool isTurnedOff, bool isLocked)
    {
        string html = await RenderAsync(new Dictionary<string, object?>
        {
            [nameof(PracticePanel.Metronome)] = choice,
            [nameof(PracticePanel.IsActive)] = isActive,
            [nameof(PracticePanel.IsMetronomeTurnedOff)] = isTurnedOff,
        });

        Assert.Equal((SightReadingLabels.Metronome(choice), isLocked), GetSelectedSegment(html, "Metronome"));
        Assert.Equal(isTurnedOff, html.Contains("Metronome is off in Staff view.", StringComparison.Ordinal));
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

        if (selectedStaff is null)
        {
            Assert.DoesNotContain(PlayOtherStaffLabel, html, StringComparison.Ordinal);
            return;
        }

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

        if (selectedStaff is null || !playOtherStaff)
        {
            Assert.DoesNotContain($"aria-label=\"{OtherStaffVolumeLabel}\"", html, StringComparison.Ordinal);
            return;
        }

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

    [Fact]
    public async Task PracticeFeedback_NoRunSummary_OmitsTheTally()
    {
        string html = await RenderAsync<PracticeFeedback>(new Dictionary<string, object?>());

        Assert.DoesNotContain("practice-tally", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task PracticeFeedback_NoteChecking_ShowsOnlyThePausedStatus(bool active, bool showsStatus)
    {
        string html = await RenderAsync<PracticeFeedback>(new Dictionary<string, object?>
        {
            [nameof(PracticeFeedback.IdleNoteReadingMode)] = NoteReadingMode.PitchAndOrder,
            [nameof(PracticeFeedback.IsNoteCheckingActive)] = active,
        });

        Assert.Equal(showsStatus, html.Contains("Note checking paused", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PracticeFeedback_CountIn_ShowsTheRemainingTicks()
    {
        string html = await RenderAsync<PracticeFeedback>(new Dictionary<string, object?>
        {
            [nameof(PracticeFeedback.State)] = PracticeSessionState.CountingIn,
            [nameof(PracticeFeedback.CountInTicksDue)] = 3,
            [nameof(PracticeFeedback.TotalCountInTicks)] = 4,
        });

        Assert.Contains("Count-in 3 of 4", html, StringComparison.Ordinal);
        Assert.DoesNotContain("practice-tally", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PracticeSessionState.Running, "Live practice results")]
    [InlineData(PracticeSessionState.Finished, "Practice results")]
    // Ended early, and while a repeated passage is counted in again.
    [InlineData(PracticeSessionState.Idle, "Practice results")]
    [InlineData(PracticeSessionState.CountingIn, "Practice results")]
    public async Task PracticeFeedback_RunSummary_ShowsAccuracyAndEveryCountInDisclosure(PracticeSessionState state, string heading)
    {
        string html = await RenderAsync<PracticeFeedback>(new Dictionary<string, object?>
        {
            [nameof(PracticeFeedback.IdleNoteReadingMode)] = NoteReadingMode.PitchHoldAndRhythm,
            [nameof(PracticeFeedback.State)] = state,
            [nameof(PracticeFeedback.Summary)] = CreateSummary(62.5, (Verdict.Correct, 5), (Verdict.Late, 2), (Verdict.Missed, 1)),
        });

        Assert.Contains("<details class=\"loaded-score-results\">", html, StringComparison.Ordinal);
        Assert.Contains(heading, html, StringComparison.Ordinal);
        Assert.Contains("62.5% accuracy", html, StringComparison.Ordinal);
        Assert.Equal(["Accuracy", "Correct", "Wrong pitch", "Early", "Late", "Too short", "Too long", "Missed", "Extra"], GetTally(html).Select(entry => entry.Label));
        Assert.Equal(["62.5%", "5", "0", "0", "2", "0", "0", "1", "0"], GetTally(html).Select(entry => entry.Value));
    }

    /// <summary>A timed run grades what Note checking says: a zero for the rest would read as "nothing was late".</summary>
    [Theory]
    [InlineData(NoteReadingMode.PitchAndOrder, new[] { "100.0%", "8", "0", "–", "–", "–", "–", "0", "0" })]
    [InlineData(NoteReadingMode.PitchAndHold, new[] { "100.0%", "8", "0", "–", "–", "0", "0", "0", "0" })]
    [InlineData(NoteReadingMode.PitchAndHoldWithCursor, new[] { "100.0%", "8", "0", "–", "–", "0", "0", "0", "0" })]
    [InlineData(NoteReadingMode.Off, new[] { "100.0%", "8", "0", "–", "–", "–", "–", "0", "0" })]
    [InlineData(NoteReadingMode.PitchAndRhythm, new[] { "100.0%", "8", "0", "0", "0", "–", "–", "0", "0" })]
    [InlineData(NoteReadingMode.PitchHoldAndRhythm, new[] { "100.0%", "8", "0", "0", "0", "0", "0", "0", "0" })]
    public async Task PracticeFeedback_RunSummary_ShowsADashForWhatTheModeDoesNotGrade(NoteReadingMode mode, string[] expected)
    {
        string html = await RenderAsync<PracticeFeedback>(new Dictionary<string, object?>
        {
            [nameof(PracticeFeedback.State)] = PracticeSessionState.Running,
            [nameof(PracticeFeedback.IdleNoteReadingMode)] = mode,
            [nameof(PracticeFeedback.Summary)] = CreateSummary(100, (Verdict.Correct, 8)),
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

    private static Task<string> RenderAsync(Dictionary<string, object?> parameters) => RenderAsync<PracticePanel>(parameters);

    private static async Task<string> RenderAsync<TComponent>(Dictionary<string, object?> parameters)
        where TComponent : IComponent
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<TComponent>(ParameterView.FromDictionary(parameters))).ToHtmlString());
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
        Match option = Assert.Single(
            Regex.Matches(group.Value, "<label[^>]*>\\s*(<input[^>]*type=\"radio\"[^>]*>)(.*?)</label>", RegexOptions.Singleline),
            match => Regex.IsMatch(match.Groups[1].Value, @"\schecked[\s>=/]"));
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
