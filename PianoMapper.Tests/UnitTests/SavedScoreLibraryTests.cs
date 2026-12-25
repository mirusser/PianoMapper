using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop;
using PianoMapper.Music;
using PianoMapper.Scores;
using PianoMapper.Web.Components;
using PianoMapper.Web.Scores;

namespace PianoMapper.Tests.UnitTests;

public sealed class SavedScoreLibraryTests
{
    private const string LoadingClass = "score-loading-indicator";
    private const string StatusNote = "class=\"control-note\" role=\"status\"";
    private static readonly TimeSignature fourFour = new(4, new NoteValue(4));
    private static readonly TimeSignature threeFour = new(3, new NoteValue(4));
    private static readonly TimeSignature twoFour = new(2, new NoteValue(4));
    private static readonly SavedScoreSummary original =
        new(Guid.NewGuid(), "Original", 1, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
    private static readonly SavedScoreSummary second = original with { Id = Guid.NewGuid(), Title = "Second" };
    private static readonly TimeSpan almost = SavedScoreLibrary.SavedCheckDuration - TimeSpan.FromMilliseconds(1);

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
        Assert.DoesNotContain(StatusNote, html, StringComparison.Ordinal);
    }

    /// <summary>The list shows a save that works, so the only thing left to do is take back what the failed one said.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveAsync_WorksAfterAFailedSave_LeavesNoStatus(bool isSavedAlready)
    {
        var store = new ScoreStoreStub { Failure = new InvalidDataException("The library is full.") };

        string[] pages = await InteractAsync(
            store,
            new UnusedJsRuntime(),
            new()
            {
                [nameof(LibraryHost.Shown)] = RepeatScore(),
                [nameof(LibraryHost.SavedScoreId)] = isSavedAlready ? original.Id : null,
            },
            library => library.SaveAsync(),
            library =>
            {
                store.Failure = null;
                return library.SaveAsync();
            });

        Assert.Contains("Could not save score: The library is full.", pages[0], StringComparison.Ordinal);
        Assert.Equal(isSavedAlready, Assert.Single(store.Saves).IsUpdate);
        Assert.DoesNotContain(StatusNote, pages[1], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveAsync_SavingWorks_ShowsACheckOnTheButtonForTwoSeconds(bool isSavedAlready)
    {
        await using var page = await LibraryPage.OpenAsync(new ScoreStoreStub(), isSavedAlready ? original.Id : null);
        Assert.Equal(new SaveButton(ActionIconKind.Save, isSavedAlready ? "Save changes" : "Save score"), await page.GetSaveButtonAsync());

        await page.SaveAsync();
        Assert.Equal(TimeSpan.FromSeconds(2), SavedScoreLibrary.SavedCheckDuration);
        Assert.Equal(new SaveButton(ActionIconKind.Check, "Save changes"), await page.GetSaveButtonAsync());

        page.Time.Advance(almost);
        Assert.Equal(new SaveButton(ActionIconKind.Check, "Save changes"), await page.GetSaveButtonAsync());

        page.Time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(new SaveButton(ActionIconKind.Save, "Save changes"), await page.GetSaveButtonAsync());
    }

    [Fact]
    public async Task SaveAsync_SavedAgainWhileTheCheckShows_StartsTheTwoSecondsAgain()
    {
        var store = new ScoreStoreStub();
        await using var page = await LibraryPage.OpenAsync(store, original.Id);
        await page.SaveAsync();
        page.Time.Advance(almost);

        await page.SaveAsync();
        page.Time.Advance(almost);

        Assert.Equal(2, store.Saves.Count);
        Assert.Equal(ActionIconKind.Check, (await page.GetSaveButtonAsync()).Icon);
        page.Time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(ActionIconKind.Save, (await page.GetSaveButtonAsync()).Icon);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveAsync_SavingFails_ShowsNoCheck(bool isRightAfterASave)
    {
        var store = new ScoreStoreStub();
        await using var page = await LibraryPage.OpenAsync(store, original.Id);
        if (isRightAfterASave)
        {
            await page.SaveAsync();
            Assert.Equal(ActionIconKind.Check, (await page.GetSaveButtonAsync()).Icon);
        }

        store.Failure = new InvalidDataException("The library is full.");
        await page.SaveAsync();

        Assert.Equal(new SaveButton(ActionIconKind.Save, "Save changes"), await page.GetSaveButtonAsync());
    }

    /// <summary>Opened from the saved scores, imported (in no library yet) or unloaded: none of them was just saved.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task SaveAsync_AnotherScoreTakesTheStaffWhileTheCheckShows_TakesTheCheckAwayForGood(bool hasScore, bool isSaved)
    {
        await using var page = await LibraryPage.OpenAsync(new ScoreStoreStub(), original.Id);
        await page.SaveAsync();
        Assert.Equal(ActionIconKind.Check, (await page.GetSaveButtonAsync()).Icon);

        await page.ShowAsync(hasScore ? RepeatScore() : null, isSaved ? second.Id : null);
        Assert.Equal(ActionIconKind.Save, (await page.GetSaveButtonAsync()).Icon);

        await page.ShowAsync(RepeatScore(), original.Id);
        Assert.Equal(ActionIconKind.Save, (await page.GetSaveButtonAsync()).Icon);
    }

    [Fact]
    public async Task SavedScoreLibrary_RemovedWhileTheCheckShows_CancelsItsTimer()
    {
        var page = await LibraryPage.OpenAsync(new ScoreStoreStub(), original.Id);
        await page.SaveAsync();
        Assert.Equal(1, page.Time.RunningTimers);

        await page.DisposeAsync();

        Assert.Equal(0, page.Time.RunningTimers);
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
            Assert.DoesNotContain(StatusNote, rename.Html, StringComparison.Ordinal);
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

    /// <summary>The row leaving the list says it, so nothing else does, and what a failed save said goes with it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteAsync_AfterAFailedSave_RemovesTheRowAndLeavesNoStatus(bool isOpen)
    {
        var (saved, deleted, deletedId) = await FailSaveThenDeleteAsync(isOpen, deleteFailure: null);

        Assert.Contains(StatusNote, saved, StringComparison.Ordinal);
        Assert.Contains("Could not save score", saved, StringComparison.Ordinal);
        Assert.Equal(original.Id, deletedId);
        Assert.DoesNotContain("Load Original", deleted, StringComparison.Ordinal);
        Assert.Contains("Load Second", deleted, StringComparison.Ordinal);
        Assert.DoesNotContain(StatusNote, deleted, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeleteAsync_DeleteFails_SaysWhyAndKeepsTheScore()
    {
        var (_, deleted, deletedId) = await FailSaveThenDeleteAsync(isOpen: true, new InvalidDataException("The library is locked."));

        Assert.Null(deletedId);
        Assert.Contains("Load Original", deleted, StringComparison.Ordinal);
        Assert.Contains("Could not delete saved score: The library is locked.", deleted, StringComparison.Ordinal);
    }

    /// <summary>The page clears what an import reported when it hears of a save, so a failed one must not reach it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveAsync_SavingWorksOrFails_TellsThePageOnlyOfASave(bool fails)
    {
        int saves = 0;
        var store = new ScoreStoreStub { Failure = fails ? new InvalidDataException("The library is full.") : null };

        string[] pages = await InteractAsync(
            store,
            new UnusedJsRuntime(),
            new()
            {
                [nameof(LibraryHost.Shown)] = RepeatScore(),
                [nameof(LibraryHost.Saved)] = (Action)(() => saves++),
            },
            library => library.SaveAsync());

        Assert.Equal(fails ? 0 : 1, saves);
        Assert.Equal(fails, pages[0].Contains("Could not save score: The library is full.", StringComparison.Ordinal));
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
        Assert.Matches("<h2[^>]*>Scores</h2>", html);
        Assert.Contains("aria-label=\"Hide Scores\"", html, StringComparison.Ordinal);
        int lastScore = html.LastIndexOf("saved-score-pagination", StringComparison.Ordinal);
        Assert.InRange(lastScore, 0, html.IndexOf("file-loading", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SavedScoreLibrary_WithScores_NamesTheSearchFieldByItsPlaceholderAndGivesItADecorativeIcon()
    {
        string html = await RenderCardAsync(new SavedScorePage([original], 1));

        Match search = Regex.Match(
            html,
            "<div class=\"saved-score-search\">\\s*(?<icon><svg[^>]*>.*?</svg>)\\s*<input(?<attributes>[^>]*)>\\s*</div>",
            RegexOptions.Singleline);
        Assert.True(search.Success, html);
        Assert.Contains("aria-hidden=\"true\"", search.Groups["icon"].Value, StringComparison.Ordinal);
        Assert.Matches("<(path|circle)", search.Groups["icon"].Value);
        string attributes = search.Groups["attributes"].Value;
        Assert.Contains("type=\"search\"", attributes, StringComparison.Ordinal);
        Assert.Contains("placeholder=\"Search by title\"", attributes, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Search by title\"", attributes, StringComparison.Ordinal);
    }

    /// <summary>An imported score keeps the bytes it was read from until its first save.</summary>
    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public async Task SavedScoreLibrary_ScoreOnTheStaff_SaysBesideSaveWhetherAnImportIsNotSavedYet(
        bool hasSource, bool isSaved, bool expected)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<ISavedScoreStore>(new ScoreStoreStub(new SavedScorePage([original], 1)))
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .AddSingleton(TimeProvider.System)
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<SavedScoreLibrary>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(SavedScoreLibrary.CurrentScore)] = RepeatScore(),
                [nameof(SavedScoreLibrary.CurrentSource)] = hasSource ? new byte[] { 1 } : null,
                [nameof(SavedScoreLibrary.CurrentSavedScoreId)] = isSaved ? original.Id : null,
            }))).ToHtmlString());

        // The live region is there from the start, so a screen reader announces the text that appears in it.
        Match notice = Regex.Match(html, "<p class=\"unsaved-import\" role=\"status\">(?<text>.*?)</p>", RegexOptions.Singleline);
        Assert.InRange(notice.Index, html.IndexOf("Save", StringComparison.Ordinal), html.IndexOf("saved-score-pagination", StringComparison.Ordinal));
        Assert.Equal(expected, notice.Groups["text"].Value.Contains("Not saved yet", StringComparison.Ordinal));
        Assert.Equal(expected, notice.Groups["text"].Value.Contains("Repeats", StringComparison.Ordinal));
        Assert.Equal(expected, notice.Groups["text"].Length > 0);
        Assert.Equal(expected, html.Contains("saved-score-bar-unsaved", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SavedScoreLibrary_WithAScore_OffersOneActionMenuWithNamedCommands()
    {
        string html = await RenderCardAsync(new SavedScorePage([original], 1));
        string menuId = $"saved-score-actions-{original.Id:N}";
        string actions = Regex.Match(html, "<div class=\"saved-score-actions\">.*?</div>", RegexOptions.Singleline).Value;
        Match[] buttons = Regex.Matches(actions, "<button(?<attributes>[^>]*)>(?<content>.*?)</button>", RegexOptions.Singleline).ToArray();

        Assert.Equal(4, buttons.Length);
        Assert.Contains($"popovertarget=\"{menuId}\"", buttons[0].Groups["attributes"].Value, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Score actions for Original\"", buttons[0].Groups["attributes"].Value, StringComparison.Ordinal);
        Assert.Matches("^\\s*<svg.*</svg>\\s*$", buttons[0].Groups["content"].Value.ReplaceLineEndings(" "));
        Assert.Contains($"id=\"{menuId}\"", actions, StringComparison.Ordinal);
        Assert.Contains("popover=\"auto\"", actions, StringComparison.Ordinal);
        Assert.Equal(
            ["Download MusicXML for Original", "Rename Original", "Delete Original"],
            buttons.Skip(1).Select(button => Regex.Match(button.Groups["attributes"].Value, "aria-label=\"([^\"]*)\"").Groups[1].Value));
        Assert.All(buttons.Skip(1), button => Assert.Contains("popovertargetaction=\"hide\"", button.Groups["attributes"].Value, StringComparison.Ordinal));
        Assert.Contains("<span>Download .mxl</span>", actions, StringComparison.Ordinal);
        Assert.Contains("<span>Rename</span>", actions, StringComparison.Ordinal);
        Assert.Contains("<span>Delete</span>", actions, StringComparison.Ordinal);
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
            .AddSingleton(TimeProvider.System)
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
            .AddSingleton(TimeProvider.System)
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

    // Fails to save the open score, then deletes Original from a library that also holds Second.
    private static async Task<(string Saved, string Deleted, Guid? DeletedId)> FailSaveThenDeleteAsync(
        bool isOpen, Exception? deleteFailure)
    {
        var store = new ScoreStoreStub(new SavedScorePage([original, second], 2))
        {
            Failure = new InvalidDataException("The library is full."),
        };
        Guid? deletedId = null;
        string[] pages = await InteractAsync(
            store,
            new ConfirmJsRuntime(),
            new()
            {
                [nameof(LibraryHost.Shown)] = RepeatScore(),
                [nameof(LibraryHost.SavedScoreId)] = isOpen ? original.Id : second.Id,
                [nameof(LibraryHost.Deleted)] = (Action<Guid>)(id => deletedId = id),
            },
            library => library.SaveAsync(),
            library =>
            {
                store.Failure = deleteFailure;
                return library.DeleteAsync(original);
            });
        return (pages[0], pages[1], deletedId);
    }

    // Takes the steps one after another in one library and returns the page as it is after each.
    private static async Task<string[]> InteractAsync(
        ScoreStoreStub store,
        IJSRuntime js,
        Dictionary<string, object?> parameters,
        params Func<SavedScoreLibrary, Task>[] steps)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<ISavedScoreStore>(store)
            .AddSingleton(js)
            .AddSingleton(TimeProvider.System)
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            SavedScoreLibrary? library = null;
            LibraryHost? host = null;
            parameters[nameof(LibraryHost.Captured)] = (Action<LibraryHost, SavedScoreLibrary>)((capturedHost, capturedLibrary) =>
                (host, library) = (capturedHost, capturedLibrary));
            var root = await renderer.RenderComponentAsync<LibraryHost>(ParameterView.FromDictionary(parameters));
            var pages = new List<string>();
            foreach (var step in steps)
            {
                await step(library!);
                // A step runs outside an event handler here, so nothing has rendered what it changed yet.
                host!.Render();
                pages.Add(root.ToHtmlString());
            }

            return pages.ToArray();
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
            .AddSingleton(TimeProvider.System)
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
            .AddSingleton(TimeProvider.System)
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

    /// <summary>What the button that saves the open score shows.</summary>
    private sealed record SaveButton(ActionIconKind Icon, string Label, bool IsDisabled = false);

    /// <summary>A page with the library, as the piano page has it, on a clock the test moves.</summary>
    private sealed class LibraryPage : IAsyncDisposable
    {
        private readonly ServiceProvider services;
        private readonly HtmlRenderer renderer;
        private LibraryHost host = null!;
        private SavedScoreLibrary library = null!;
        private HtmlRootComponent root;

        private LibraryPage(ScoreStoreStub store)
        {
            services = new ServiceCollection()
                .AddLogging()
                .AddSingleton<ISavedScoreStore>(store)
                .AddSingleton<IJSRuntime, UnusedJsRuntime>()
                .AddSingleton<TimeProvider>(Time)
                .BuildServiceProvider();
            renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        }

        public TimerCountingTimeProvider Time { get; } = new();

        /// <summary>Opens the page with a score on the staff, saved under the given id if there is one.</summary>
        public static async Task<LibraryPage> OpenAsync(ScoreStoreStub store, Guid? savedScoreId)
        {
            var page = new LibraryPage(store);
            page.root = await page.renderer.Dispatcher.InvokeAsync(() =>
                page.renderer.RenderComponentAsync<LibraryHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    [nameof(LibraryHost.Captured)] = (Action<LibraryHost, SavedScoreLibrary>)((capturedHost, capturedLibrary) =>
                        (page.host, page.library) = (capturedHost, capturedLibrary)),
                })));
            await page.ShowAsync(RepeatScore(), savedScoreId);
            return page;
        }

        public Task ShowAsync(Score? score, Guid? savedScoreId) =>
            renderer.Dispatcher.InvokeAsync(() => host.Show(score, savedScoreId));

        // As a click on the button does: the library renders after its own handler.
        public Task SaveAsync() => renderer.Dispatcher.InvokeAsync(() =>
            EventCallback.Factory.Create(library, library.SaveAsync).InvokeAsync());

        public Task<SaveButton> GetSaveButtonAsync() => renderer.Dispatcher.InvokeAsync(async () =>
        {
            Match button = Regex.Match(
                root.ToHtmlString(),
                "<button class=\"button-primary\"(?<attributes>[^>]*)>\\s*(?<icon><svg.*?</svg>)\\s*<span>(?<label>[^<]*)</span>\\s*</button>",
                RegexOptions.Singleline);
            Assert.True(button.Success);
            var icons = new List<ActionIconKind>();
            foreach (ActionIconKind kind in Enum.GetValues<ActionIconKind>())
            {
                var icon = await renderer.RenderComponentAsync<ActionIcon>(
                    ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(ActionIcon.Kind)] = kind }));
                if (icon.ToHtmlString().Trim() == button.Groups["icon"].Value)
                {
                    icons.Add(kind);
                }
            }

            return new SaveButton(
                Assert.Single(icons),
                button.Groups["label"].Value,
                button.Groups["attributes"].Value.Contains(" disabled", StringComparison.Ordinal));
        });

        public async ValueTask DisposeAsync()
        {
            await renderer.DisposeAsync();
            await services.DisposeAsync();
        }
    }

    /// <summary>Counts the timers that nobody disposed of yet.</summary>
    private sealed class TimerCountingTimeProvider : FakeTimeProvider
    {
        internal int RunningTimers { get; private set; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            RunningTimers++;
            return new CountedTimer(base.CreateTimer(callback, state, dueTime, period), () => RunningTimers--);
        }

        private sealed class CountedTimer(ITimer timer, Action disposed) : ITimer
        {
            private Action? onDisposed = disposed;

            public bool Change(TimeSpan dueTime, TimeSpan period) => timer.Change(dueTime, period);

            public void Dispose()
            {
                timer.Dispose();
                onDisposed?.Invoke();
                onDisposed = null;
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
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

        [Parameter]
        public Action? Saved { get; set; }

        [Parameter]
        public Action<Guid>? Deleted { get; set; }

        public void Render() => StateHasChanged();

        /// <summary>Puts another score on the staff, or none.</summary>
        public void Show(Score? score, Guid? savedScoreId)
        {
            Shown = score;
            SavedScoreId = savedScoreId;
            StateHasChanged();
        }

        // The page takes the id of the saved score, as the piano page does.
        private void HandleSaved(SavedScoreDetails savedScore)
        {
            SavedScoreId = savedScore.Id;
            Saved?.Invoke();
        }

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
            builder.AddComponentParameter(
                5,
                nameof(SavedScoreLibrary.ScoreSaved),
                EventCallback.Factory.Create<SavedScoreDetails>(this, HandleSaved));
            builder.AddComponentParameter(
                6,
                nameof(SavedScoreLibrary.ScoreDeleted),
                EventCallback.Factory.Create<Guid>(this, id => Deleted?.Invoke(id)));
            builder.AddComponentReferenceCapture(7, library => Captured?.Invoke(this, (SavedScoreLibrary)library));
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

    // Answers the browser's confirm() with OK.
    private sealed class ConfirmJsRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            Assert.Equal("confirm", identifier);
            return ValueTask.FromResult((TValue)(object)true);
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
