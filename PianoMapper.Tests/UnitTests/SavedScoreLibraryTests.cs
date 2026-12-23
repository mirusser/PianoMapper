using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using PianoMapper.Music;
using PianoMapper.Scores;
using PianoMapper.Web.Components;
using PianoMapper.Web.Scores;

namespace PianoMapper.Tests.UnitTests;

public sealed class SavedScoreLibraryTests
{
    private const string LoadingClass = "score-loading-indicator";
    private static readonly TimeSignature fourFour = new(4, new NoteValue(4));
    private static readonly TimeSignature threeFour = new(3, new NoteValue(4));
    private static readonly TimeSignature twoFour = new(2, new NoteValue(4));
    private static readonly SavedScoreSummary original =
        new(Guid.NewGuid(), "Original", 1, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
    private static readonly SavedScoreSummary second = original with { Id = Guid.NewGuid(), Title = "Second" };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveAsync_RepeatsDoNotFitTheShownMeter_SavesThemInTheImportedMeterAndSaysSo(bool isSavedAlready)
    {
        Score imported = RepeatScore();

        var (saved, isUpdate, html) = await SaveAsync(
            imported, ScoreTiming.Apply(imported, threeFour, new Tempo(90)), isSavedAlready ? Guid.NewGuid() : null);

        Assert.Equal(isSavedAlready, isUpdate);
        Assert.Equal(fourFour, saved.TimeSignature);
        Assert.Equal(90, saved.Tempo.BeatsPerMinute);
        Assert.Equal(imported.Measures.Select(measure => measure.LeftBarline), saved.Measures.Select(measure => measure.LeftBarline));
        Assert.Equal(imported.Measures.Select(measure => measure.RightBarline), saved.Measures.Select(measure => measure.RightBarline));
        Assert.Contains("Saved Repeats in 4/4", html, StringComparison.Ordinal);
        Assert.Contains("do not fit 3/4", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveAsync_RepeatsFitTheShownMeter_SavesTheScoreAsShown()
    {
        Score imported = RepeatScore();
        Score shown = ScoreTiming.Apply(imported, twoFour, new Tempo(90));

        var (saved, _, html) = await SaveAsync(imported, shown, Guid.NewGuid());

        Assert.Equal(twoFour, saved.TimeSignature);
        Assert.Equal(shown.Measures.Count, saved.Measures.Count);
        Assert.Contains("Saved Repeats.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SavedScoreLibrary_FirstVisit_ListsTheStarterScores()
    {
        string html = await RenderCardAsync(new ScoreStoreStub
        {
            AddStarters = () => Task.FromResult(new SavedScorePage([original, second], 2)),
        });

        Assert.Contains("Load Original", html, StringComparison.Ordinal);
        Assert.Contains("Load Second", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SavedScoreLibrary_StarterScoresCannotBeStored_StillListsTheSavedScores()
    {
        string html = await RenderCardAsync(new ScoreStoreStub(new SavedScorePage([original], 1))
        {
            AddStarters = () => Task.FromException<SavedScorePage>(new InvalidDataException("Quota exceeded")),
        });

        Assert.Contains("Load Original", html, StringComparison.Ordinal);
        Assert.Contains("Quota exceeded", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RenameAsync_NewTitleEntered_RenamesTheScoreAndTellsThePage()
    {
        var rename = await RenameAsync("  Minuet in G  ");

        Assert.Equal("Original", rename.PromptDefault);
        Assert.Equal((original.Id, "Minuet in G"), Assert.Single(rename.Requests));
        Assert.Equal(original with { Title = "Minuet in G" }, rename.Renamed);
        Assert.Contains("Renamed Original to Minuet in G.", rename.Html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("Original", null)]
    [InlineData("   ", "A saved score needs a title.")]
    public async Task RenameAsync_CancelledUnchangedOrBlank_RenamesNothing(string? answer, string? expectedStatus)
    {
        var rename = await RenameAsync(answer);

        Assert.Empty(rename.Requests);
        Assert.Null(rename.Renamed);
        if (expectedStatus is null)
        {
            Assert.DoesNotContain("role=\"status\"", rename.Html, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains(expectedStatus, rename.Html, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task RenameAsync_JavaScriptPromptFails_KeepsTheSavedScore()
    {
        var rename = await RenameAsync(null, new JSException("Could not open the prompt."));

        Assert.Empty(rename.Requests);
        Assert.Null(rename.Renamed);
        Assert.Contains("Could not rename saved score", rename.Html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SavedScoreLibrary_WithOrWithoutScores_KeepsSavingInTheBarBelowThem(bool hasScores)
    {
        string html = await RenderCardAsync(hasScores ? new SavedScorePage([original], 1) : new SavedScorePage([], 0));

        int bar = html.IndexOf("saved-score-bar", StringComparison.Ordinal);
        int save = html.IndexOf("Save score", StringComparison.Ordinal);
        int pages = html.IndexOf("saved-score-pagination", StringComparison.Ordinal);
        Assert.InRange(html.IndexOf(hasScores ? "saved-score-list" : "No saved scores yet.", StringComparison.Ordinal), 0, bar);
        Assert.InRange(save, bar, html.Length);
        Assert.Equal(hasScores, pages > save);
        Assert.Equal(hasScores, pages >= 0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SavedScoreLibrary_WithOrWithoutScores_PutsTheResizeGripRightAfterTheList(bool hasScores)
    {
        string html = await RenderCardAsync(hasScores ? new SavedScorePage([original], 1) : new SavedScorePage([], 0));

        Assert.Equal(hasScores, Regex.IsMatch(html, "</ul>\\s*<div class=\"saved-score-resizer\"[^>]*tabindex=\"0\""));
        Assert.Equal(hasScores, html.Contains("saved-score-resizer", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SavedScoreLibrary_Rendered_IsOneCardWithTheFileLoadingBelowTheScores(bool isVisible)
    {
        string html = await RenderCardAsync(new SavedScorePage([original], 1), isVisible);

        Match card = Regex.Match(html, "^<details(?<attributes>[^>]*)>");
        Assert.True(card.Success, html);
        Assert.Single(Regex.Matches(html, "<details"));
        Assert.Equal(!isVisible, card.Groups["attributes"].Value.Contains(" hidden", StringComparison.Ordinal));
        Assert.Matches("<h2[^>]*>Saved scores</h2>", html);
        Assert.Contains("panel-hide-button", html, StringComparison.Ordinal);
        int lastScore = html.LastIndexOf("saved-score-pagination", StringComparison.Ordinal);
        Assert.InRange(lastScore, 0, html.IndexOf("file-loading", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SavedScoreLibrary_WithAScore_NamesItsIconButtonsForTheTooltipAndForScreenReaders()
    {
        string html = await RenderCardAsync(new SavedScorePage([original], 1));

        string actions = Regex.Match(html, "<div class=\"saved-score-actions\">.*?</div>", RegexOptions.Singleline).Value;
        Match[] buttons = Regex.Matches(actions, "<button(?<attributes>[^>]*)>(?<content>.*?)</button>", RegexOptions.Singleline).ToArray();
        Assert.Equal(
            [("Download .mxl", "Download MusicXML for Original"), ("Rename", "Rename Original"), ("Delete", "Delete Original")],
            buttons.Select(button => (
                Regex.Match(button.Groups["attributes"].Value, "data-tooltip=\"([^\"]*)\"").Groups[1].Value,
                Regex.Match(button.Groups["attributes"].Value, "aria-label=\"([^\"]*)\"").Groups[1].Value)));
        Assert.All(buttons, button => Assert.Matches("^\\s*<svg.*</svg>\\s*$", button.Groups["content"].Value.ReplaceLineEndings(" ")));
        Assert.Equal(3, buttons.Select(button => button.Groups["content"].Value.Trim()).Distinct().Count());
    }

    [Theory]
    [InlineData(1, "Page 1 of 1", false)]
    [InlineData(21, "Page 1 of 3", true)]
    public async Task SavedScoreLibrary_FirstPage_NamesItsArrowsAndOffersOnlyAPageThatExists(int totalCount, string pages, bool hasNextPage)
    {
        string html = await RenderCardAsync(new SavedScorePage([original], totalCount));

        Match pagination = Regex.Match(
            html,
            "<div class=\"saved-score-pagination\" role=\"group\" aria-label=\"Saved-score pages\"[^>]*>(?<content>.*?)</div>",
            RegexOptions.Singleline);
        Assert.True(pagination.Success, html);
        string content = pagination.Groups["content"].Value;
        Match[] buttons = Regex.Matches(content, "<button(?<attributes>[^>]*)>(?<content>.*?)</button>", RegexOptions.Singleline).ToArray();
        Assert.Equal(
            [("Previous page", "Previous page", false), ("Next page", "Next page", hasNextPage)],
            buttons.Select(button => (
                Regex.Match(button.Groups["attributes"].Value, "aria-label=\"([^\"]*)\"").Groups[1].Value,
                Regex.Match(button.Groups["attributes"].Value, "title=\"([^\"]*)\"").Groups[1].Value,
                !button.Groups["attributes"].Value.Contains(" disabled", StringComparison.Ordinal))));
        Assert.All(buttons, button => Assert.Matches("^\\s*<svg.*</svg>\\s*$", button.Groups["content"].Value.ReplaceLineEndings(" ")));
        Assert.Equal(2, buttons.Select(button => button.Groups["content"].Value.Trim()).Distinct().Count());
        Assert.InRange(content.IndexOf(pages, StringComparison.Ordinal), buttons[0].Index, buttons[1].Index);
    }

    [Fact]
    public async Task LoadAsync_ScoreStillLoading_ShowsProgressInItsRowAndKeepsTheListDisabled()
    {
        string html = await LoadAsync(new TaskCompletionSource<SavedScoreDetails>().Task);

        string[] rows = [.. Regex.Matches(html, "<li.*?</li>", RegexOptions.Singleline).Select(match => match.Value)];
        Assert.Equal(2, rows.Length);
        Assert.Single(Regex.Matches(html, LoadingClass));
        Assert.Contains(LoadingClass, rows[1], StringComparison.Ordinal);
        Assert.All(rows, row => Assert.All(
            Regex.Matches(row, "<button[^>]*>").Select(match => match.Value),
            button => Assert.Contains(" disabled", button, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task LoadAsync_LoadFails_EnablesTheListAgain()
    {
        string html = await LoadAsync(Task.FromException<SavedScoreDetails>(new InvalidDataException("The saved score could not be read.")));

        Assert.DoesNotContain(LoadingClass, html, StringComparison.Ordinal);
        Assert.Contains("Could not load saved score", html, StringComparison.Ordinal);
        Assert.DoesNotMatch("<button class=\"saved-score-row\"[^>]* disabled", html);
    }

    // Loads the second of two saved scores, which is answered with the given response.
    private static async Task<string> LoadAsync(Task<SavedScoreDetails> response)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<ISavedScoreStore>(new ScoreStoreStub(new SavedScorePage([original, second], 2)) { Find = _ => response })
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            SavedScoreLibrary? library = null;
            LibraryHost? host = null;
            var root = await renderer.RenderComponentAsync<LibraryHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                // A score parameter is never assumed unchanged, so the host's render below reaches the library.
                [nameof(LibraryHost.Shown)] = RepeatScore(),
                [nameof(LibraryHost.Captured)] = (Action<LibraryHost, SavedScoreLibrary>)((capturedHost, capturedLibrary) =>
                    (host, library) = (capturedHost, capturedLibrary)),
            }));
            Task loading = library!.LoadAsync(second.Id);
            if (response.IsCompleted)
            {
                await loading;
            }

            host!.Render();
            return root.ToHtmlString();
        });
    }

    private static Task<string> RenderCardAsync(SavedScorePage scores, bool isVisible = true) =>
        RenderCardAsync(new ScoreStoreStub(scores), isVisible);

    private static async Task<string> RenderCardAsync(ScoreStoreStub store, bool isVisible = true)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<ISavedScoreStore>(store)
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = await renderer.RenderComponentAsync<SavedScoreLibrary>(
                ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    [nameof(SavedScoreLibrary.IsVisible)] = isVisible,
                    [nameof(SavedScoreLibrary.ChildContent)] =
                        (RenderFragment)(builder => builder.AddMarkupContent(0, "<p id=\"file-loading\"></p>")),
                }));
            await root.QuiescenceTask;
            return root.ToHtmlString();
        });
    }

    private sealed record RenameOutcome(
        string? PromptDefault,
        IReadOnlyList<(Guid Id, string Title)> Requests,
        SavedScoreSummary? Renamed,
        string Html);

    private static async Task<RenameOutcome> RenameAsync(string? answer, JSException? promptFailure = null)
    {
        var store = new ScoreStoreStub(new SavedScorePage([original], 1));
        var js = new PromptJsRuntime(answer, promptFailure);
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<ISavedScoreStore>(store)
            .AddSingleton<IJSRuntime>(js)
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        SavedScoreSummary? renamed = null;

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            SavedScoreLibrary? library = null;
            LibraryHost? host = null;
            var root = await renderer.RenderComponentAsync<LibraryHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                // A score parameter is never assumed unchanged, so the host's render below reaches the library.
                [nameof(LibraryHost.Shown)] = RepeatScore(),
                [nameof(LibraryHost.Captured)] = (Action<LibraryHost, SavedScoreLibrary>)((capturedHost, capturedLibrary) =>
                    (host, library) = (capturedHost, capturedLibrary)),
                [nameof(LibraryHost.Renamed)] = (Action<SavedScoreSummary>)(summary => renamed = summary),
            }));
            await library!.RenameAsync(original);
            host!.Render();
            return root.ToHtmlString();
        });

        return new RenameOutcome(js.PromptDefault, store.Renames, renamed, html);
    }

    // Three 4/4 measures; the repeat starts at beat 4 and the ending at beat 8, neither of them a barline in 3/4.
    private static Score RepeatScore()
    {
        ScoreMeasure Measure(int index, ScoreBarline? left = null, ScoreBarline? right = null) => new(
            [new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(1), index, 0, Staff.Treble)],
            [],
            LeftBarline: left,
            RightBarline: right);

        return new Score(
            "Repeats",
            fourFour,
            new Tempo(120),
            0,
            [
                Measure(0),
                Measure(1, left: new ScoreBarline(Repeat: ScoreRepeatDirection.Forward)),
                Measure(
                    2,
                    left: new ScoreBarline(Ending: new ScoreEnding("1", ScoreEndingType.Start)),
                    right: new ScoreBarline(
                        Repeat: ScoreRepeatDirection.Backward,
                        Ending: new ScoreEnding("1", ScoreEndingType.Stop))),
            ]);
    }

    private static async Task<(Score Saved, bool IsUpdate, string Html)> SaveAsync(Score imported, Score shown, Guid? savedScoreId)
    {
        var store = new ScoreStoreStub();
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<ISavedScoreStore>(store)
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            SavedScoreLibrary? library = null;
            LibraryHost? host = null;
            var root = await renderer.RenderComponentAsync<LibraryHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(LibraryHost.Imported)] = imported,
                [nameof(LibraryHost.Shown)] = shown,
                [nameof(LibraryHost.SavedScoreId)] = savedScoreId,
                [nameof(LibraryHost.Captured)] = (Action<LibraryHost, SavedScoreLibrary>)((capturedHost, capturedLibrary) =>
                    (host, library) = (capturedHost, capturedLibrary)),
            }));
            await library!.SaveAsync();
            // SaveAsync runs outside an event handler here, so nothing has rendered the new status yet.
            host!.Render();
            return root.ToHtmlString();
        });

        var (isUpdate, saved) = Assert.Single(store.Saves);
        return (saved, isUpdate, html);
    }

    // Renders the library and hands out the instance, so its save button's handler can be called.
    private sealed class LibraryHost : ComponentBase
    {
        [Parameter]
        public Score? Imported { get; set; }

        [Parameter]
        public Score? Shown { get; set; }

        [Parameter]
        public Guid? SavedScoreId { get; set; }

        [Parameter]
        public Action<LibraryHost, SavedScoreLibrary>? Captured { get; set; }

        [Parameter]
        public Action<SavedScoreSummary>? Renamed { get; set; }

        public void Render() => StateHasChanged();

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<SavedScoreLibrary>(0);
            builder.AddComponentParameter(1, nameof(SavedScoreLibrary.ImportedScore), Imported);
            builder.AddComponentParameter(2, nameof(SavedScoreLibrary.CurrentScore), Shown);
            builder.AddComponentParameter(3, nameof(SavedScoreLibrary.CurrentSavedScoreId), SavedScoreId);
            builder.AddComponentParameter(
                4,
                nameof(SavedScoreLibrary.ScoreRenamed),
                EventCallback.Factory.Create<SavedScoreSummary>(this, summary => Renamed?.Invoke(summary)));
            builder.AddComponentReferenceCapture(5, library => Captured?.Invoke(this, (SavedScoreLibrary)library));
            builder.CloseComponent();
        }
    }

    // Answers the browser's prompt() with a fixed text, or null for Cancel.
    private sealed class PromptJsRuntime(string? answer, JSException? promptFailure) : IJSRuntime
    {
        public string? PromptDefault { get; private set; }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            Assert.Equal("prompt", identifier);
            PromptDefault = args?[1] as string;
            return promptFailure is null
                ? ValueTask.FromResult((TValue)(object?)answer!)
                : ValueTask.FromException<TValue>(promptFailure);
        }
    }

    private sealed class UnusedJsRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");
    }
}
