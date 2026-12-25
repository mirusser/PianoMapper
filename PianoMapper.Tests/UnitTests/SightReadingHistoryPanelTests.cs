using System.Net;
using System.Runtime.ExceptionServices;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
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
        Assert.Contains("aria-label=\"Hide Progress\"", card.Groups[3].Value, StringComparison.Ordinal);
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
    public async Task WithRuns_ShowsTheTwoBoxesAndTheThreeClosedFoldsInOrder()
    {
        string html = await RenderAsync(History(8));

        Assert.Equal(["Next step", "Weak notes"], Kickers(AboveHistory(html)));
        Assert.Equal(["History", "Charts", "Guided path"], Folds(html));
        Assert.DoesNotMatch("<details class=\"learning-disclosure[^>]*open", html);
    }

    [Fact]
    public async Task HistoryFold_HoldsThenAndNowAndTheRecentRunsWithTheirButtons()
    {
        string history = HistoryFold(await RenderAsync(History(8)));

        Assert.Equal(["Then and now", "Recent runs"], Kickers(history));
        Assert.Equal(5, Regex.Count(history, "class=\"is-day\""));
        Assert.Contains("Show more", history, StringComparison.Ordinal);
        Assert.DoesNotContain("Show less", history, StringComparison.Ordinal);
        Assert.Matches("<button[^>]*>\\s*Clear history\\s*</button>", history);
        // Like the charts, its parts are not boxes in a box.
        Assert.DoesNotMatch("class=\"[^\"]*section-box[\\s\"]", history);
    }

    /// <summary>Each path is one choice of a radio group that says how many of its levels are passed.</summary>
    /// <summary>The label is text in the exercise's own cell, so a screen reader reads it out right after the name.</summary>
    [Fact]
    public async Task RecentRuns_DrillAndRetryOfMissedNotes_AreLabelledAfterTheirName()
    {
        SightReadingSessionSummary[] runs = [.. History(3).Entries];
        string html = await RenderAsync(SightReadingHistory.Empty.MergedWith(
            [runs[0], runs[1] with { IsMissedNotesRetry = true }, runs[2] with { IsWeakNoteDrill = true }]));

        Assert.Equal(
            ["Five notes · Treble Pitch only", "Five notes · Treble Retry Pitch only", "Five notes · Treble Drill Pitch only"],
            Matches(html, "<td class=\"is-name\">(.*?)</td>")
                .Select(cell => Regex.Replace(Regex.Replace(cell, "<[^>]+>", string.Empty), @"\s+", " ")));
    }

    [Fact]
    public async Task NextStep_SwitchesBetweenTheThreePathsAndShowsTheChosenOne()
    {
        string html = await RenderAsync(History(3), path: PracticeExerciseKind.Scales);

        Match picker = Regex.Match(html, "<div[^>]*role=\"radiogroup\" aria-label=\"Guided path\">(.*?)</div>", RegexOptions.Singleline);
        Assert.True(picker.Success);
        Assert.Equal(["Reading 1/33", "Scales 0/19", "Chords 0/12"], Matches(picker.Value, "<input[^>]*>\\s*(.*?)\\s*</label>"));
        Assert.Equal(
            ["Reading 1/33 levels passed", "Scales 0/19 levels passed", "Chords 0/12 levels passed"],
            Matches(picker.Value, "aria-label=\"([^\"]*passed)\""));
        Assert.Equal(["Scales 0/19 levels passed"], Matches(picker.Value, "aria-label=\"([^\"]*passed)\"[^>]*checked"));
        Assert.Contains("C major · Right hand<small>Level 1 of 19 · 1 octave</small>", html, StringComparison.Ordinal);
        Assert.Equal(1, Regex.Count(html, "Start recommended"));
        Assert.DoesNotContain("levels passed", Regex.Match(html, "<summary.*?</summary>", RegexOptions.Singleline).Value, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PracticeExerciseKind.Scales, "C4, D4, E4, F4, G4, A4, B4, C5 on the treble staff")]
    [InlineData(PracticeExerciseKind.Chords, "C4, E4, F4, G4, A4, B4, C5, D5 on the treble staff")]
    public async Task FirstVisit_OtherPath_ShowsTheNotesOfItsFirstLevel(PracticeExerciseKind path, string expected)
    {
        Assert.Contains($"aria-label=\"{expected}\"", await RenderAsync(path: path), StringComparison.Ordinal);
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
            drillUnavailableReason: "Your weak notes are not in any range that can be drilled.");

        Assert.Matches("<button[^>]*disabled[^>]*>\\s*Drill my weak notes", html);
        Assert.Contains("Your weak notes are not in any range that can be drilled.</p>", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, "Not enough tries yet")]
    [InlineData(5, "No weak notes right now")]
    public async Task WeakNotes_NoneFound_SaysWhetherThereWasEnoughToGoOn(int tries, string expected)
    {
        string html = await RenderAsync(
            History(1, new NoteAttemptSummary(C4, Staff.Treble, tries, tries, 0, null)),
            drillUnavailableReason: "No weak notes yet. Play a few more exercises first.");

        Assert.Contains(expected, html, StringComparison.Ordinal);
        // One message is enough for one missing thing.
        Assert.DoesNotContain("Play a few more exercises first.</p>", html, StringComparison.Ordinal);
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

    /// <summary>Its pictures would slow down a page that mostly keeps the section closed.</summary>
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

        Assert.Matches("<p class=\"inline-alert\" role=\"alert\">[^<]*not being saved", AboveHistory(html));
        Assert.Matches("<button[^>]*>\\s*Retry\\s*</button>", AboveHistory(html));
    }

    [Fact]
    public async Task ClearFailed_AlertsNextToTheButtonThatRetriesIt()
    {
        string html = await RenderAsync(History(8), status: new ProgressStatus(IsCacheAvailable: false, HasClearFailed: true));

        string alert = Assert.Single(Matches(html, "role=\"alert\">(.*?)</p>"));
        Assert.Contains("Select Clear history", alert, StringComparison.Ordinal);
        Assert.Matches(
            "Clear history\\s*</button>\\s*</div>\\s*<p class=\"inline-alert\" role=\"alert\">",
            HistoryFold(html));
        Assert.DoesNotContain("Retry", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnreadableOldRuns_AreMentionedWithoutAnAlert()
    {
        string html = await RenderAsync(History(8), status: new ProgressStatus(IsCacheAvailable: true, UnreadableEntries: 2));

        Assert.Contains("2 older runs could not be read", AboveHistory(html), StringComparison.Ordinal);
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

    private static string HistoryFold(string html) =>
        Assert.Single(Regex.Matches(html, "<details[^>]*>\\s*<summary>History</summary>.*?</details>", RegexOptions.Singleline)).Value;

    /// <summary>What is on the card however its folds are.</summary>
    private static string AboveHistory(string html) => html[..html.IndexOf(HistoryFold(html), StringComparison.Ordinal)];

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

    /// <summary>
    /// A focused button that is taken away leaves the focus on nothing in Chromium, which stops a timed run. So the focus
    /// has to leave each of these while it is still drawn.
    /// </summary>
    [Theory]
    [InlineData("Show more", "Show less")]
    [InlineData("Show less", "Show more")]
    [InlineData("Clear history", "Start recommended")]
    public async Task RunButton_TakenAwayByItsOwnClick_IsStillDrawnWhenTheFocusLeavesIt(string button, string focusedAfter)
    {
        var page = new FocusLog();
        await using var services = new ServiceCollection().AddLogging().AddSingleton<IJSRuntime>(page).BuildServiceProvider();
        await using var card = new ClickableCard(services, page);
        await card.ShowAsync(History(15));
        if (button != "Show more")
        {
            await card.ClickAsync("Show more");
        }

        page.DrawnAtEachFocus.Clear();
        await card.ClickAsync(button);

        Assert.DoesNotContain(button, card.Buttons.Keys);
        Assert.Contains(button, page.DrawnAtEachFocus[0]);
        Assert.Equal(focusedAfter, card.ButtonNames[page.FocusedId!]);
    }

    private static Dictionary<string, object?> Parameters(
        SightReadingHistory history,
        bool isLoaded = true,
        ProgressStatus? status = null,
        string? drillUnavailableReason = null,
        PracticeExerciseKind path = PracticeExerciseKind.NoteReading)
    {
        ProgressViews views = ProgressViews.Build(history, TimeProvider.System);
        return new Dictionary<string, object?>
        {
            [nameof(SightReadingHistoryPanel.Card)] = views.Card,
            [nameof(SightReadingHistoryPanel.Paths)] = views.Paths,
            [nameof(SightReadingHistoryPanel.Path)] = path,
            [nameof(SightReadingHistoryPanel.IsLoaded)] = isLoaded,
            [nameof(SightReadingHistoryPanel.Status)] = status ?? new ProgressStatus(IsCacheAvailable: true),
            [nameof(SightReadingHistoryPanel.DrillUnavailableReason)] = drillUnavailableReason,
            [nameof(SightReadingHistoryPanel.Hide)] = EventCallback.Empty,
        };
    }

    private static async Task<string> RenderAsync(
        SightReadingHistory? history = null,
        bool isLoaded = true,
        ProgressStatus? status = null,
        string? drillUnavailableReason = null,
        PracticeExerciseKind path = PracticeExerciseKind.NoteReading)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        Dictionary<string, object?> parameters = Parameters(
            history ?? SightReadingHistory.Empty, isLoaded, status, drillUnavailableReason, path);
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

#pragma warning disable BL0006 // Reading the rendered frames is the only way to click a button without a browser.
    /// <summary>The card as the page draws it: its buttons can be clicked, and Clear history empties it.</summary>
    private sealed class ClickableCard : Renderer
    {
        private readonly int cardId;

        internal ClickableCard(IServiceProvider services, FocusLog page)
            : base(services, services.GetRequiredService<ILoggerFactory>())
        {
            ElementReferenceContext = new WebElementReferenceContext(page);
            page.GetDrawnButtons = () => [.. Buttons.Keys];
            cardId = AssignRootComponentId(InstantiateComponent(typeof(SightReadingHistoryPanel)));
        }

        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();

        /// <summary>What the button with each element reference reads. Only the render that first draws it tells its reference.</summary>
        internal Dictionary<string, string> ButtonNames { get; } = [];

        /// <summary>The card's own buttons now, by what they read, with their click handler and element reference.</summary>
        internal IReadOnlyDictionary<string, (ulong OnClick, string? ReferenceId)> Buttons
        {
            get
            {
                ArrayRange<RenderTreeFrame> frames = GetCurrentRenderTreeFrames(cardId);
                return Enumerable.Range(0, frames.Count)
                    .Where(index => frames.Array[index] is { FrameType: RenderTreeFrameType.Element, ElementName: "button" })
                    .Select(index => frames.Array[index..(index + frames.Array[index].ElementSubtreeLength)])
                    .ToDictionary(
                        button => Regex.Replace(string.Concat(button.Select(frame => frame.FrameType switch
                        {
                            RenderTreeFrameType.Text => frame.TextContent,
                            RenderTreeFrameType.Markup => frame.MarkupContent,
                            _ => null,
                        })), "<[^>]+>", string.Empty).Trim(),
                        button => (
                            button.Single(frame => frame is { FrameType: RenderTreeFrameType.Attribute, AttributeName: "onclick" }).AttributeEventHandlerId,
                            (string?)button.SingleOrDefault(frame => frame.FrameType == RenderTreeFrameType.ElementReferenceCapture).ElementReferenceCaptureId));
            }
        }

        internal Task ShowAsync(SightReadingHistory history)
        {
            Dictionary<string, object?> parameters = Parameters(history);
            parameters[nameof(SightReadingHistoryPanel.ClearHistory)] = EventCallback.Factory.Create(this, ClearAsync);
            return Dispatcher.InvokeAsync(() => RenderRootComponentAsync(cardId, ParameterView.FromDictionary(parameters)));
        }

        // Like the page's, it waits for the stored runs to go, so the empty card is drawn before the click is handled.
        private async Task ClearAsync()
        {
            await Task.Yield();
            await ShowAsync(SightReadingHistory.Empty);
        }

        internal Task ClickAsync(string button) =>
            Dispatcher.InvokeAsync(() => DispatchEventAsync(Buttons[button].OnClick, null, new MouseEventArgs()));

        protected override void HandleException(Exception exception) => ExceptionDispatchInfo.Throw(exception);

        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch)
        {
            foreach ((string name, (_, string? referenceId)) in Buttons)
            {
                if (referenceId is not null)
                {
                    ButtonNames[referenceId] = name;
                }
            }

            return Task.CompletedTask;
        }
    }
#pragma warning restore BL0006

    /// <summary>The page's script side: what was focused last, and which buttons were drawn each time.</summary>
    private sealed class FocusLog : IJSRuntime, IJSObjectReference
    {
        internal Func<IReadOnlyList<string>> GetDrawnButtons { get; set; } = () => [];

        internal List<IReadOnlyList<string>> DrawnAtEachFocus { get; } = [];

        internal string? FocusedId { get; private set; }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            if (identifier == "Blazor._internal.domWrapper.focus")
            {
                FocusedId = ((ElementReference)args![0]!).Id;
                DrawnAtEachFocus.Add(GetDrawnButtons());
            }

            return ValueTask.FromResult(identifier == "import" ? (TValue)(object)this : default!);
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            InvokeAsync<TValue>(identifier, args);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
