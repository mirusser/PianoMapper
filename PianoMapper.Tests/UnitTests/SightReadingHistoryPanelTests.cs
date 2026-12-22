using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Components;
using PianoMapper.Web.Practice;

namespace PianoMapper.Tests.UnitTests;

public sealed class SightReadingHistoryPanelTests
{
    private static readonly Pitch C4 = new(NoteLetter.C, 0, 4);
    private static readonly DateTimeOffset Start = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Like the Loaded score card, the panel folds away from its heading and starts open.</summary>
    [Fact]
    public async Task Panel_IsACollapsibleCardThatStartsOpen_WithTheTitleAndHideInItsHeading()
    {
        string html = await RenderAsync();

        Match card = Regex.Match(html, "^\\s*<details([^>]*)>\\s*<summary([^>]*)>(.*?)</summary>", RegexOptions.Singleline);
        Assert.True(card.Success, "The panel is not a <details> card with a <summary> heading.");
        Assert.Contains("settings-card", card.Groups[1].Value, StringComparison.Ordinal);
        Assert.Matches("\\sopen[\\s>=]|\\sopen$", card.Groups[1].Value);
        Assert.Contains("control-card-heading", card.Groups[2].Value, StringComparison.Ordinal);
        Assert.Contains("Progress</h2>", card.Groups[3].Value, StringComparison.Ordinal);
        Assert.Contains("<span>No runs yet</span>", card.Groups[3].Value, StringComparison.Ordinal);
        Assert.Matches("<button[^>]*panel-hide-button[^>]*>\\s*Hide\\s*</button>", card.Groups[3].Value);
        Assert.EndsWith("</details>", html.TrimEnd(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task FirstVisit_ShowsTheNextStepTheNotesInItAndTheGuidedPathOnly()
    {
        string html = await RenderAsync();

        Assert.Equal(["Next step", "Notes in this level"], Kickers(html));
        Assert.Equal(["Guided path"], Folds(html));
        Assert.Contains("aria-label=\"C4, D4, E4, F4, G4 on the treble staff\"", html, StringComparison.Ordinal);
        Assert.Equal(["Run 1", "Run 2", "Run 3"], Matches(html, "<li class=\"is-open\">.*?<small>(.*?)</small>"));
        Assert.Contains("Start recommended", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Drill my weak notes", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Clear history", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithRuns_ShowsEveryBoxAndTheTwoClosedFoldsInOrder()
    {
        string html = await RenderAsync(History(8));

        Assert.Equal(["Next step", "Weak notes", "Then and now", "Recent runs"], Kickers(html));
        Assert.Equal(["Charts", "Guided path"], Folds(html));
        Assert.DoesNotMatch("<details class=\"learning-disclosure[^>]*open", html);
        Assert.Equal(5, Regex.Count(html, "class=\"is-day\""));
        Assert.Contains("Show more", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Show less", html, StringComparison.Ordinal);
        Assert.Matches("<button[^>]*>\\s*Clear history\\s*</button>", html);
    }

    [Fact]
    public async Task FiveRunsOrFewer_NeedNoShowMore()
    {
        Assert.DoesNotContain("Show more", await RenderAsync(History(5)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WeakNotes_AreListedWithTheirFiguresAboveAButtonAsWideAsStartRecommended()
    {
        string html = await RenderAsync(History(8, new NoteAttemptSummary(C4, Staff.Bass, 2, 1, 0, null)));

        Assert.Matches("<strong>\\s*C4 <small>bass</small></strong>", html);
        Assert.Contains("8 of 16 right", html, StringComparison.Ordinal);
        Assert.Contains("lately 5 of 10", html, StringComparison.Ordinal);
        // The row's buttons share its whole width.
        Assert.Matches("<div class=\"button-row\">\\s*<button[^>]*>\\s*Drill my weak notes\\s*</button>\\s*</div>", html);
    }

    [Fact]
    public async Task WeakNotes_DrillNotPossible_IsDisabledAndSaysWhy()
    {
        string html = await RenderAsync(
            History(8, new NoteAttemptSummary(C4, Staff.Bass, 2, 1, 0, null)),
            drillUnavailableReason: "Chord exercises cannot be drilled note by note.");

        Assert.Matches("<button[^>]*disabled[^>]*>\\s*Drill my weak notes", html);
        Assert.Contains("Chord exercises cannot be drilled note by note.</p>", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, "Not enough tries yet")]
    [InlineData(5, "No weak notes right now")]
    public async Task WeakNotes_NoneFound_SaysWhetherThereWasEnoughToGoOn(int tries, string expected)
    {
        string html = await RenderAsync(
            History(1, new NoteAttemptSummary(C4, Staff.Treble, tries, tries, 0, null)),
            drillUnavailableReason: "No weak notes in this range yet.");

        Assert.Contains(expected, html, StringComparison.Ordinal);
        // One message is enough for one missing thing.
        Assert.DoesNotContain("in this range yet.</p>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ThenAndNow_OneRun_SaysThereIsNothingToCompareInsteadOfShowingFigures()
    {
        string html = await RenderAsync(History(1));

        Assert.Contains("Not enough runs to compare yet", html, StringComparison.Ordinal);
        Assert.DoesNotContain("runs each", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Off the beat", html, StringComparison.Ordinal);
        Assert.DoesNotContain(">0%", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ThenAndNow_SkillWithoutTwoRuns_IsNamedWithoutFigures()
    {
        string html = await RenderAsync(History(4));

        Assert.Matches("Pitch\\s*<span>2 runs each</span>", html);
        Assert.Matches("Held\\s*</dt>\\s*<dd[^>]*>\\s*<span>Not enough runs", html);
    }

    /// <summary>Its 23 pictures would slow down a page that mostly keeps the section closed.</summary>
    [Fact]
    public async Task GuidedPath_IsNotDrawnBeforeItIsFirstOpened()
    {
        string html = await RenderAsync(History(3));

        Assert.Contains("Guided path", Folds(html));
        Assert.DoesNotContain("level-picture", html, StringComparison.Ordinal);
        Assert.DoesNotContain("progress-path", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BeforeTheHistoryIsRead_ShowsItIsLoadingInsteadOfAnEmptyCard()
    {
        string html = await RenderAsync(isLoaded: false);

        Assert.Contains("Loading your progress…", html, StringComparison.Ordinal);
        Assert.DoesNotContain("No runs yet", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Start recommended", html, StringComparison.Ordinal);
        Assert.Empty(Folds(html));
    }

    [Fact]
    public async Task HistoryUnreadable_AlertsWithARetryAndClaimsNothingAboutTheLearner()
    {
        string html = await RenderAsync(status: new ProgressStatus(IsCacheAvailable: false));

        Assert.Matches("<p class=\"inline-alert\" role=\"alert\">[^<]*could not be read", html);
        Assert.Matches("<button[^>]*>\\s*Retry\\s*</button>", html);
        Assert.Contains("<span>History unavailable</span>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("No runs yet", html, StringComparison.Ordinal);
        Assert.Empty(Kickers(html));
        Assert.Empty(Folds(html));
    }

    [Fact]
    public async Task RunsNotBeingSaved_AlertsAboveTheFigures()
    {
        string html = await RenderAsync(History(8), status: new ProgressStatus(IsCacheAvailable: false));

        Assert.Matches("<p class=\"inline-alert\" role=\"alert\">[^<]*not being saved", html);
        Assert.Matches("<button[^>]*>\\s*Retry\\s*</button>", html);
        Assert.Contains("Recent runs", Kickers(html));
    }

    [Fact]
    public async Task ClearFailed_AlertsNextToTheButtonThatRetriesIt()
    {
        string html = await RenderAsync(History(8), status: new ProgressStatus(IsCacheAvailable: false, HasClearFailed: true));

        string alert = Assert.Single(Matches(html, "role=\"alert\">(.*?)</p>"));
        Assert.Contains("Select Clear history", alert, StringComparison.Ordinal);
        Assert.True(html.IndexOf(alert, StringComparison.Ordinal) > html.IndexOf("Recent runs", StringComparison.Ordinal));
        Assert.DoesNotContain("Retry", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnreadableOldRuns_AreMentionedWithoutAnAlert()
    {
        string html = await RenderAsync(History(8), status: new ProgressStatus(IsCacheAvailable: true, UnreadableEntries: 2));

        Assert.Contains("2 older runs could not be read", html, StringComparison.Ordinal);
        Assert.DoesNotContain("role=\"alert\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SavedProgress_IsNotAnnouncedAsRoutine()
    {
        string html = await RenderAsync(History(8));

        Assert.DoesNotContain("saved on this device", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("role=\"status\"", html, StringComparison.Ordinal);
    }

    private static string[] Kickers(string html) => Matches(html, "class=\"section-box-kicker\"[^>]*>(.*?)</span>");

    private static string[] Folds(string html) =>
        Matches(html, "<details class=\"learning-disclosure[^>]*>\\s*<summary>(.*?)</summary>");

    private static string[] Matches(string html, string pattern) =>
        Regex.Matches(html, pattern, RegexOptions.Singleline).Select(match => match.Groups[1].Value.Trim()).ToArray();

    private static SightReadingHistory History(int runCount, params NoteAttemptSummary[] attempts) =>
        SightReadingHistory.Empty.MergedWith(Enumerable.Range(0, runCount).Select(index => new SightReadingSessionSummary(
            SightReadingSessionSummary.CurrentSchemaVersion,
            Guid.NewGuid(),
            Start.AddDays(index),
            "FiveNote",
            Staff.Treble,
            NoteReadingMode.PitchAndOrder,
            8,
            TimeSpan.FromSeconds(30),
            8,
            0,
            [])
        {
            RhythmPreset = "Fixed",
            IsGrandStaff = false,
            PitchFirstTryCorrectCount = 8,
            TimingMistakeCount = 0,
            NoteAttempts = attempts,
            Confusions = [],
        }));

    private static async Task<string> RenderAsync(
        SightReadingHistory? history = null,
        bool isLoaded = true,
        ProgressStatus? status = null,
        string? drillUnavailableReason = null)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        ProgressViews views = ProgressViews.Build(history ?? SightReadingHistory.Empty, TimeProvider.System);
        var parameters = new Dictionary<string, object?>
        {
            [nameof(SightReadingHistoryPanel.Card)] = views.Card,
            [nameof(SightReadingHistoryPanel.Ladder)] = views.Ladder,
            [nameof(SightReadingHistoryPanel.IsLoaded)] = isLoaded,
            [nameof(SightReadingHistoryPanel.Status)] = status ?? new ProgressStatus(IsCacheAvailable: true),
            [nameof(SightReadingHistoryPanel.DrillUnavailableReason)] = drillUnavailableReason,
            [nameof(SightReadingHistoryPanel.Hide)] = EventCallback.Empty,
        };
        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<SightReadingHistoryPanel>(
                ParameterView.FromDictionary(parameters))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }

    private sealed class UnusedJsRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");
    }
}
