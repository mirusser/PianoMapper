using System.IO.Pipelines;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Sections;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop;
using Pianoer.Music;
using Pianoer.Scores;
using Pianoer.Web.Audio;
using Pianoer.Web.Components;
using Pianoer.Web.Importing;
using Pianoer.Web.Pages;
using Pianoer.Web.Playback;
using Pianoer.Web.Practice;
using Pianoer.Web.Scores;
using Pianoer.Web.Storage;

namespace Pianoer.Tests.UnitTests;

public sealed class AiScoreComponentsTests
{
    private const string SealedKey = "CfDJ8-sealed-key";
    private const string AlternateRecognizerButton = "Try alternate recognizer (slower, less precise)";
    private const string ImprovedTitle = "prelude - AI-improved";
    private const string ServerOff = "Image and PDF import is switched off right now.";
    private const string ManualFix = "Measure 3: the bass E should be a dotted half note.";
    // What focusing an element through its reference calls.
    private const string FocusFunction = "Blazor._internal.domWrapper.focus";

    [Fact]
    public async Task ScoreFilePicker_NoKeySaved_ShowsTheAiChoiceAndAKeyFieldWithoutAskingTheServer()
    {
        var handler = new PageHandler(new SavedScorePage([], 0));
        await using var services = CreateServices(handler);
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<PickerWithOptions>()).ToHtmlString());

        Assert.Matches("<input type=\"checkbox\"[^>]*>\\s*AI review for imports\\s*</label>", html);
        Assert.Contains("OpenRouter key", html, StringComparison.Ordinal);
        Assert.Contains("type=\"password\"", html, StringComparison.Ordinal);
        Assert.Contains("Remember on this device", html, StringComparison.Ordinal);
        Assert.Contains("Use for one hour", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Check online AI review availability", html, StringComparison.Ordinal);
        Assert.DoesNotContain("ai-key-field-saved", html, StringComparison.Ordinal);
        Assert.DoesNotContain("checked", html, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(handler.Paths);
    }

    [Fact]
    public async Task ScoreFilePicker_InsecureConnection_DisablesReviewAndHidesKeyEntry()
    {
        await using var services = CreateServices(new PageHandler(new SavedScorePage([], 0)), scheme: "http");
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<PickerWithOptions>()).ToHtmlString());

        Assert.Matches("type=\"checkbox\"[^>]*disabled", html);
        Assert.DoesNotContain("type=\"password\"", html);
        Assert.Contains("OpenRouter keys require HTTPS.", html);
    }

    [Fact]
    public async Task ScoreFilePicker_KeyEntered_UsesOnlyThisPageAndClearsTheFieldWhenRejected()
    {
        var browser = new BrowserRuntime();
        var handler = new PageHandler(new SavedScorePage([], 0)) { RejectKey = true };
        await using var services = CreateServices(handler, browser);
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await EnterKeyAsync(renderer);

        Assert.Equal(["/" + ScoreImageApi.RestoreAiKeyRoute, "/" + ScoreImageApi.AiKeyRoute], handler.Paths);
        Assert.False(handler.Submission!.Remember);
        Assert.Empty(browser.Items);
        RenderedElement field = Assert.Single(renderer.Elements(), e => e.Attribute("type") == "password");
        Assert.True(string.IsNullOrEmpty(field.Attribute("value")));
    }

    [Fact]
    public async Task ScoreFilePicker_ExplicitOptIn_RemembersWithoutWritingBrowserStorage()
    {
        var browser = new BrowserRuntime();
        var handler = new PageHandler(new SavedScorePage([], 0));
        await using var services = CreateServices(handler, browser);
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await renderer.RenderAsync<PickerWithOptions>();
        await renderer.RememberAsync();
        await renderer.RaiseAsync("oninput", new ChangeEventArgs { Value = "sk-or-v1-test-0123456789abcdef" });
        await renderer.RaiseAsync("onsubmit", EventArgs.Empty);

        Assert.True(handler.Submission!.Remember);
        Assert.Empty(browser.Items);
        Assert.Contains(renderer.Elements(), e => e.Name == "span" && e.Text == "Saved");
        Assert.DoesNotContain(renderer.Elements(), e => e.Attribute("type") == "password");
    }

    [Fact]
    public async Task ScoreFilePicker_ReturningBrowser_RestoresAndConfirmsServerDeletion()
    {
        var browser = new BrowserRuntime();
        var handler = new PageHandler(new SavedScorePage([], 0)) { Remembered = true };
        await using var services = CreateServices(handler, browser);
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await renderer.RenderAsync<PickerWithOptions>();
        Assert.Contains(renderer.Elements(), e => e.Name == "span" && e.Text == "Saved");
        Assert.DoesNotContain(renderer.Elements(), e => e.Attribute("type") == "password" || e.Text.Contains(SealedKey));
        await renderer.ClickAsync("Replace");
        await renderer.RaiseAsync("oninput", new ChangeEventArgs { Value = "unsaved-input" });
        await renderer.ClickAsync("Cancel");
        Assert.Null(handler.Submission);

        Task forgetting = renderer.ClickAsync("Forget");
        await renderer.AnswerAsync(browser.ConfirmDialog, isConfirmed: true);
        await forgetting;
        Assert.Equal(["/" + ScoreImageApi.RestoreAiKeyRoute, "/" + ScoreImageApi.ForgetAiKeyRoute], handler.Paths);
        Assert.Equal(SealedKey, handler.Forgotten);
        Assert.Empty(browser.Items);
        Assert.Contains(renderer.Elements(), e => e.Attribute("type") == "password" && string.IsNullOrEmpty(e.Attribute("value")));
    }

    [Fact]
    public async Task ScoreFilePicker_DeleteUnavailable_KeepsForgetAvailableForRetry()
    {
        var browser = new BrowserRuntime();
        var handler = new PageHandler(new SavedScorePage([], 0)) { Remembered = true, FailForget = true };
        await using var services = CreateServices(handler, browser);
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await renderer.RenderAsync<PickerWithOptions>();
        Task forgetting = renderer.ClickAsync("Forget");
        await renderer.AnswerAsync(browser.ConfirmDialog, isConfirmed: true);
        await forgetting;
        Assert.Contains(renderer.Elements(), e => e.Text == "Forget");
        Assert.Contains(renderer.Elements(), e => e.Attribute("role") == "alert" && e.Text.Contains("could not confirm", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task EnterKeyAsync(InteractiveRenderer renderer)
    {
        await renderer.RenderAsync<PickerWithOptions>();
        await renderer.RaiseAsync("oninput", new ChangeEventArgs { Value = "sk-or-v1-test-0123456789abcdef" });
        await renderer.RaiseAsync("onsubmit", EventArgs.Empty);
    }

    [Fact]
    public async Task ScoreFilePicker_ForgetSelected_AsksBeforeClearingTheKey()
    {
        var browser = new BrowserRuntime();
        await using var services = CreateServices(new PageHandler(new SavedScorePage([], 0)), browser);
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await EnterKeyAsync(renderer);

        _ = renderer.ClickAsync("Forget");

        Assert.NotNull(browser.ConfirmDialog.OpenedBy);
        IReadOnlyList<RenderedElement> page = renderer.Elements();
        RenderedElement dialog = Assert.Single(page, element => element.Name == "dialog");
        Assert.Equal("Forget your OpenRouter key?", Assert.Single(page, IsLabelOf(dialog, "aria-labelledby")).Text);
        Assert.Equal(
            "This browser stops using it. To stop it working anywhere, delete it at openrouter.ai.",
            Assert.Single(page, IsLabelOf(dialog, "aria-describedby")).Text);
        RenderedElement link = Assert.Single(page, element => element.Name == "a");
        Assert.Equal(("openrouter.ai", "https://openrouter.ai/settings/keys", "_blank"), (link.Text, link.Attribute("href"), link.Attribute("target")));
        RenderedElement keep = Assert.Single(page, element => element.Name == "button" && element.Text == "Cancel");
        RenderedElement forget = Assert.Single(page, element => element.Name == "button" && element.Text == "Forget key");
        Assert.True(keep.Attributes.ContainsKey("autofocus"));
        Assert.Equal(("cancel", "confirm"), (keep.Attribute("value"), forget.Attribute("value")));
        Assert.Equal("button-danger", forget.Attribute("class"));
        Assert.Empty(browser.Items);
        Assert.Contains(page, element => element.Text.StartsWith("Active", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ScoreFilePicker_KeepKeyChosen_LeavesTheKeySaved()
    {
        var browser = new BrowserRuntime();
        await using var services = CreateServices(new PageHandler(new SavedScorePage([], 0)), browser);
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await EnterKeyAsync(renderer);
        Task forgetting = renderer.ClickAsync("Forget");

        await renderer.AnswerAsync(browser.ConfirmDialog, isConfirmed: false);
        await forgetting;

        IReadOnlyList<RenderedElement> page = renderer.Elements();
        Assert.Empty(browser.Items);
        Assert.Contains(page, element => element.Name == "button" && element.Text == "Forget");
        Assert.DoesNotContain(page, element => element.Name == "input" && element.Attribute("type") == "password");
        Assert.Empty(browser.Focused);
    }

    [Fact]
    public async Task ScoreFilePicker_ForgetKeyChosen_ClearsTheKeyAndFocusesTheKeyField()
    {
        var browser = new BrowserRuntime();
        await using var services = CreateServices(new PageHandler(new SavedScorePage([], 0)), browser);
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await EnterKeyAsync(renderer);
        Task forgetting = renderer.ClickAsync("Forget");

        await renderer.AnswerAsync(browser.ConfirmDialog, isConfirmed: true);
        await forgetting;

        IReadOnlyList<RenderedElement> page = renderer.Elements();
        Assert.Empty(browser.Items);
        Assert.Single(page, element => element.Name == "input" && element.Attribute("type") == "password");
        Assert.DoesNotContain(page, element => element.Name == "button" && element.Text == "Forget");
        Assert.Single(browser.Focused);
    }

    /// <summary>A disabled tile says why, because the note about HTTPS is among the options.</summary>
    [Theory]
    [InlineData("http", "AI review needs HTTPS")]
    [InlineData("https", null)]
    public async Task ScoreFilePicker_AiChoice_SaysWhyItIsDisabled(string scheme, string? expected)
    {
        await using var services = CreateServices(new PageHandler(new SavedScorePage([], 0)), new BrowserRuntime(), scheme);
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await renderer.RenderPickerAsync();

        RenderedElement choice = Assert.Single(renderer.Elements(), element => element.Attribute("class") == "control-checkbox ai-import-choice");
        Assert.Equal(expected, choice.Attribute("title"));
    }

    [Fact]
    public async Task Piano_ScoresOptions_HoldTheImportAndAiChoiceAboveTheKey()
    {
        await using var services = CreatePageServices(new PageHandler(new SavedScorePage([], 0)) { Remembered = true }, MinuetStore());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderAsync<Piano>();

        RenderedElement closed = Assert.Single(renderer.Elements(), IsScoresOptions);
        Assert.Contains("Import", closed.Text, StringComparison.Ordinal);
        Assert.Equal("false", closed.Attribute("aria-expanded"));
        Assert.Equal(bool.TrueString, Assert.Single(renderer.Elements(), element => element.Attribute("id") == "score-options").Attribute("hidden"));

        await renderer.ClickAsync(IsScoresOptions);

        Assert.Equal("true", Assert.Single(renderer.Elements(), IsScoresOptions).Attribute("aria-expanded"));
        RenderedElement[] options = [.. renderer.Elements()
            .SkipWhile(element => element.Attribute("id") != "score-options")
            .TakeWhile(element => element.Attribute("class") != "score-library-column")];
        Assert.Null(options[0].Attribute("hidden"));
        Assert.Equal("Score import", options[0].Attribute("aria-label"));
        int file = Array.FindIndex(options, element => element.Attribute("id") == "score-file");
        int choice = Array.FindIndex(options, element => element.Attribute("class") == "control-checkbox ai-import-choice");
        int key = Array.FindIndex(options, element => element.Attribute("class") == "ai-key");
        Assert.True(file >= 0 && file < choice && choice < key);
        Assert.Contains(options, element => element.Text == "Saved");
        Assert.Equal(["Replace", "Forget"], options.Where(element => element.Name == "button").Select(element => element.Text));
        Assert.Single(renderer.Elements(), element => element.Attribute("id") == "score-file");

        await renderer.ClickAsync(IsScoresOptions);

        Assert.Equal(bool.TrueString, Assert.Single(renderer.Elements(), element => element.Attribute("id") == "score-options").Attribute("hidden"));
        Assert.Single(renderer.Elements(), element => element.Attribute("id") == "score-file");
    }

    /// <summary>The key is among the panel's options, so the choice that needs one leads there. It never moves the focus itself.</summary>
    [Fact]
    public async Task Piano_AiReviewTickedWithoutAKey_OffersTheWayToTheKeyField()
    {
        await using var services = CreatePageServices(new PageHandler(new SavedScorePage([], 0)), MinuetStore());
        var browser = (SilentPageRuntime)services.GetRequiredService<IJSRuntime>();
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderAsync<Piano>();
        await renderer.ClickAsync(IsScoresOptions);
        Assert.DoesNotContain(renderer.Elements(), IsEnterKey);

        await renderer.RequestAiAsync();

        Assert.Contains(renderer.Elements(), element => element.Attribute("role") == "status" && element.Text.Trim() == "AI review needs your OpenRouter key.");
        Assert.Equal("true", Assert.Single(renderer.Elements(), IsScoresOptions).Attribute("aria-expanded"));
        Assert.Empty(browser.Focused);

        await renderer.ClickAsync("Enter key");

        // The key field's reference id is gone by now: the renderer drops it when it draws the same element again.
        Assert.Contains(renderer.Elements(), element => element.Attribute("type") == "password");
        Assert.Single(browser.Focused);

        await renderer.TypeKeyAsync("sk-or-v1-test-0123456789abcdef");
        await renderer.RaiseAsync("onsubmit", EventArgs.Empty);
        Assert.DoesNotContain(renderer.Elements(), IsEnterKey);
    }

    /// <summary>The file waits with its two ways on, and the way to the key comes first.</summary>
    [Theory]
    [InlineData(true, "OpenRouter did not accept your key. Enter it again.")]
    [InlineData(false, "Enter your OpenRouter key to import with AI.")]
    public async Task Piano_ImportRefusedForItsKey_OffersTheWayToTheKeyFieldAndKeepsTheFile(bool hasRememberedKey, string expectedAlert)
    {
        var refusal = new HttpResponseMessage(HttpStatusCode.Unauthorized);
        refusal.Headers.Add(ScoreImageApi.AiRefusalHeader, nameof(ScoreImageAiRefusal.KeyRejected));
        var handler = new PageHandler(new SavedScorePage([], 0)) { Remembered = hasRememberedKey, Conversion = Task.FromResult(refusal) };
        await using var services = CreatePageServices(handler, MinuetStore());
        var browser = (SilentPageRuntime)services.GetRequiredService<IJSRuntime>();
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await ImportWithAiAsync(renderer);

        string[] expected = ["Enter key", "Retry AI import", "Import without AI"];
        Assert.Equal(expected, renderer.Elements().Where(element => element.Name == "button").Select(element => element.Text.Trim()).Intersect(expected));
        Assert.Contains(renderer.Elements(), element => element.Attribute("id") == "score-file-error" && element.Text == expectedAlert);
        Assert.Empty(browser.Focused);

        await renderer.ClickAsync("Enter key");

        // The key field's reference id is gone by now: the renderer drops it when it draws the same element again.
        Assert.Contains(renderer.Elements(), element => element.Attribute("type") == "password");
        Assert.Single(browser.Focused);

        await renderer.TypeKeyAsync("sk-or-v1-test-0123456789abcdef");
        await renderer.RaiseAsync("onsubmit", EventArgs.Empty);

        Assert.Equal(expected[1..], renderer.Elements().Where(element => element.Name == "button").Select(element => element.Text.Trim()).Intersect(expected));
    }

    /// <summary>Cancel leaves the refused key in place, without a field to focus until the next press brings it back.</summary>
    [Fact]
    public async Task Piano_NewKeyCancelledAfterARefusal_EnterKeyBringsTheFieldBack()
    {
        var refusal = new HttpResponseMessage(HttpStatusCode.Unauthorized);
        refusal.Headers.Add(ScoreImageApi.AiRefusalHeader, nameof(ScoreImageAiRefusal.KeyRejected));
        var handler = new PageHandler(new SavedScorePage([], 0)) { Remembered = true, Conversion = Task.FromResult(refusal) };
        await using var services = CreatePageServices(handler, MinuetStore());
        var browser = (SilentPageRuntime)services.GetRequiredService<IJSRuntime>();
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await ImportWithAiAsync(renderer);
        await renderer.ClickAsync("Enter key");
        await renderer.ClickAsync("Cancel");
        Assert.DoesNotContain(renderer.Elements(), element => element.Attribute("type") == "password");

        await renderer.ClickAsync("Enter key");

        Assert.Contains(renderer.Elements(), element => element.Attribute("type") == "password");
        Assert.Equal(2, browser.Focused.Count);
    }

    /// <summary>The key field takes the focus after Forget, so options closed while the server answered open again.</summary>
    [Fact]
    public async Task ScoreFilePicker_OptionsClosedWhileForgetting_OpenAgainForTheFocus()
    {
        var browser = new BrowserRuntime();
        var answer = new TaskCompletionSource();
        var handler = new PageHandler(new SavedScorePage([], 0)) { Remembered = true, Forgetting = answer.Task };
        await using var services = CreateServices(handler, browser);
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        PickerWithOptions picker = await renderer.RenderAsync<PickerWithOptions>();
        Task forgetting = renderer.ClickAsync("Forget");
        await renderer.AnswerAsync(browser.ConfirmDialog, isConfirmed: true);
        await renderer.Dispatcher.InvokeAsync(() => picker.Show(areOptionsOpen: false));
        browser.Focused.Clear();

        answer.SetResult();
        await forgetting;

        Assert.Contains(renderer.Elements(), element => element.Attribute("type") == "password");
        Assert.Single(browser.Focused);
    }

    /// <summary>What went wrong with a key kept from an earlier visit shows without opening the options.</summary>
    [Fact]
    public async Task ScoreFilePicker_RememberedKeyUnavailable_ShowsAnImportAlert()
    {
        var handler = new PageHandler(new SavedScorePage([], 0)) { RestoreRefusal = ScoreImageAiRefusal.StorageUnavailable };
        await using var services = CreateServices(handler, new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await renderer.RenderPickerAsync();

        Assert.Equal("Remembered key storage is unavailable. Try again later.", Alert(renderer).Text);
    }

    [Fact]
    public async Task ConfirmDialog_QuestionThatDeletesNothing_ConfirmsWithThePrimaryButton()
    {
        await using var services = CreateServices(new PageHandler(new SavedScorePage([], 0)), new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        ConfirmDialog confirmDialog = await renderer.RenderAsync<ConfirmDialog>();

        _ = renderer.Dispatcher.InvokeAsync(() => confirmDialog.AskAsync(RunLossQuestions.Restart(3, 8, isChords: false)));

        IReadOnlyList<RenderedElement> page = renderer.Elements();
        RenderedElement dialog = Assert.Single(page, element => element.Name == "dialog");
        Assert.Equal("Restart practice?", Assert.Single(page, IsLabelOf(dialog, "aria-labelledby")).Text);
        Assert.Equal("button-primary", Assert.Single(page, element => element.Text == "Restart").Attribute("class"));
        Assert.DoesNotContain(page, element => element.Name == "a");
    }

    [Fact]
    public async Task ScoreFilePicker_Rendered_HasNoSupportedFilesDisclosure()
    {
        await using var services = CreateServices(new PageHandler(new SavedScorePage([], 0)));
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<PickerWithOptions>()).ToHtmlString());

        Assert.DoesNotContain("<details", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Supported score files", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ScoreFilePicker_Rendered_LoadsAFileThroughOneDropZoneAroundTheFileInput()
    {
        await using var services = CreateServices(new PageHandler(new SavedScorePage([], 0)));
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<PickerWithOptions>()).ToHtmlString());

        int start = html.IndexOf("<label class=\"score-drop-zone", StringComparison.Ordinal);
        Assert.True(start >= 0, html);
        string zone = html[start..html.IndexOf("</label>", start, StringComparison.Ordinal)];
        Assert.Contains("type=\"file\"", zone, StringComparison.Ordinal);
        Assert.Contains("id=\"score-file\"", zone, StringComparison.Ordinal);
        // Named by the line it shows, so a learner who uses voice control can say what they see; the formats describe it.
        Assert.DoesNotContain("aria-label=", zone, StringComparison.Ordinal);
        Assert.Contains("aria-labelledby=\"score-drop-line\"", zone, StringComparison.Ordinal);
        Assert.Contains("<strong id=\"score-drop-line\">", zone, StringComparison.Ordinal);
        Assert.Contains("aria-describedby=\"score-drop-note\"", zone, StringComparison.Ordinal);
        Assert.Contains("<span class=\"control-note\" id=\"score-drop-note\">", zone, StringComparison.Ordinal);
        Assert.Contains("accept=\".mxl,.musicxml,.xml,.jpg,.jpeg,.png,.pdf,", zone, StringComparison.Ordinal);
        Assert.Contains("<strong id=\"score-drop-line\">Import your score</strong>", zone, StringComparison.Ordinal);
        Assert.Contains("MusicXML, image or PDF, up to 10 MiB", zone, StringComparison.Ordinal);
        Assert.Contains("M10 13V3.5M6 7.5l4-4 4 4M3.5 13v3.5h13V13", zone, StringComparison.Ordinal);
        Assert.Equal(1, CountOf(html, "type=\"file\""));
        Assert.DoesNotContain("for=\"score-file\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Load score (MusicXML", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Image and PDF recognition requires the server", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ScoreFilePicker_FileDraggedAcrossTheDropZone_LightsItUntilTheFileLeavesOrIsDropped()
    {
        await using var services = CreateServices(new PageHandler(new SavedScorePage([], 0)), new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderPickerAsync();
        var file = new DragEventArgs { DataTransfer = new DataTransfer { Types = ["Files"] } };

        // Crossing the zone's border on to the file input inside enters the input before it leaves the border.
        await renderer.RaiseAsync("ondragenter", file);
        await renderer.RaiseAsync("ondragenter", file);
        await renderer.RaiseAsync("ondragleave", file);
        bool isLitBetweenParts = IsDropZoneLit(renderer);
        await renderer.RaiseAsync("ondragleave", file);
        bool isLitAfterLeaving = IsDropZoneLit(renderer);
        await renderer.RaiseAsync("ondragenter", file);
        await renderer.RaiseAsync("ondrop", file);

        Assert.True(isLitBetweenParts);
        Assert.False(isLitAfterLeaving);
        Assert.False(IsDropZoneLit(renderer));
    }

    [Fact]
    public async Task ScoreFilePicker_TextDraggedOverTheDropZone_LeavesItUnlit()
    {
        await using var services = CreateServices(new PageHandler(new SavedScorePage([], 0)), new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderPickerAsync();

        await renderer.RaiseAsync("ondragenter", new DragEventArgs { DataTransfer = new DataTransfer { Types = ["text/plain"] } });

        Assert.False(IsDropZoneLit(renderer));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScoreFilePicker_ImageImporting_DisablesEveryControlAndSaysWhichFileUntilItIsDone(bool hasRememberedKey)
    {
        var conversion = new TaskCompletionSource<HttpResponseMessage>();
        var handler = new PageHandler(new SavedScorePage([], 0)) { Remembered = hasRememberedKey, Conversion = conversion.Task };
        await using var services = CreateServices(handler, new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderAsync<PickerWithOptions>();
        Assert.Contains(Controls(renderer), control => !IsDisabled(control));
        Assert.Empty(DropZoneProgress(renderer).Text);

        Task importing = renderer.SelectFileAsync(new FileStub("prelude.png"));

        Assert.False(importing.IsCompleted);
        Assert.Equal("Cancel", Assert.Single(Controls(renderer), control => !IsDisabled(control)).Text);
        Assert.Contains("prelude.png", DropZoneProgress(renderer).Text, StringComparison.Ordinal);

        conversion.SetResult(ConvertedScore());
        await importing;

        Assert.False(IsDisabled(FileInput(renderer)));
        Assert.Empty(DropZoneProgress(renderer).Text);
        Assert.Contains("Imported prelude", ImportResult(renderer).Text, StringComparison.Ordinal);
    }

    /// <summary>Blazor renders only when a handler first waits, which the question has used up by the time the file is read.</summary>
    [Fact]
    public async Task ScoreFilePicker_ImportConfirmedDuringAnExercise_ShowsItsProgressAtOnce()
    {
        var answer = new TaskCompletionSource<bool>();
        var file = new Pipe();
        await using var services = CreateServices(new PageHandler(new SavedScorePage([], 0)), new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderPickerAsync(new() { [nameof(ScoreFilePicker.ConfirmReplaceAsync)] = () => answer.Task });

        Task importing = renderer.SelectFileAsync(new FileStub("prelude.musicxml") { Content = file.Reader.AsStream() });
        Assert.False(IsDisabled(FileInput(renderer)));
        await renderer.Dispatcher.InvokeAsync(() => answer.SetResult(true));

        Assert.False(importing.IsCompleted);
        Assert.True(IsDisabled(FileInput(renderer)));
        Assert.Contains("prelude.musicxml", DropZoneProgress(renderer).Text, StringComparison.Ordinal);

        await file.Writer.CompleteAsync();
        await importing;
        Assert.False(IsDisabled(FileInput(renderer)));
    }

    [Fact]
    public async Task ScoreFilePicker_WaitingInLine_ShowsThePlace()
    {
        var time = new FakeTimeProvider();
        var conversion = new TaskCompletionSource<HttpResponseMessage>();
        var handler = new PageHandler(new SavedScorePage([], 0)) { Conversion = conversion.Task, Ahead = 2 };
        await using var services = CreateServices(handler, new BrowserRuntime(), time: time);
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderPickerAsync();
        Task importing = renderer.SelectFileAsync(new FileStub("prelude.png"));
        Assert.Contains("Importing score…", DropZoneProgress(renderer).Text, StringComparison.Ordinal);

        time.Advance(ServerImport.FirstQuestion);
        await WaitForProgressAsync(renderer, "2 ahead of you");
        Assert.Contains("Waiting in line…", DropZoneProgress(renderer).Text, StringComparison.Ordinal);
        handler.Ahead = 0;
        time.Advance(ServerImport.QuestionInterval);
        await WaitForProgressAsync(renderer, "You're next");
        handler.Ahead = null;
        time.Advance(ServerImport.QuestionInterval);
        await WaitForProgressAsync(renderer, "Importing score…");

        conversion.SetResult(ConvertedScore());
        await importing;
        Assert.Contains("Imported prelude", ImportResult(renderer).Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScoreFilePicker_ImportCancelled_LeavesThePickerAsItWas(bool isAiImport)
    {
        var handler = new PageHandler(new SavedScorePage([], 0))
        {
            Remembered = true, Conversion = new TaskCompletionSource<HttpResponseMessage>().Task,
        };
        await using var services = CreateServices(handler, new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderPickerAsync();
        if (isAiImport)
        {
            await renderer.RequestAiAsync();
        }

        string before = Shown(renderer);
        Task importing = renderer.SelectFileAsync(new FileStub("prelude.png"));

        await renderer.ClickAsync("Cancel");
        await importing;

        Assert.EndsWith("/leave", handler.Paths[^1], StringComparison.Ordinal);
        Assert.Equal(before, Shown(renderer));
    }

    /// <summary>The recognizer did not fail, so a second one has nothing to offer.</summary>
    [Fact]
    public async Task ScoreFilePicker_LineIsFull_SaysSoAndOffersNoSecondAttempt()
    {
        var refusal = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("Too many people are waiting.") };
        var handler = new PageHandler(new SavedScorePage([], 0)) { Conversion = Task.FromResult(refusal) };
        await using var services = CreateServices(handler, new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderPickerAsync();

        await renderer.SelectFileAsync(new FileStub("prelude.png"));

        Assert.Contains("Too many people are waiting.", Alert(renderer).Text, StringComparison.Ordinal);
        Assert.DoesNotContain(renderer.Elements(), element => element.Text.Trim() == AlternateRecognizerButton);
        Assert.False(IsDisabled(FileInput(renderer)));
    }

    /// <summary>The same file would need as much again, also without the review and in the alternate recognizer.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScoreFilePicker_ServerStopsTheImport_SaysWhatToDoAndOffersNoSecondAttempt(bool isAi)
    {
        var handler = new PageHandler(new SavedScorePage([], 0)) { Remembered = true, Conversion = Task.FromResult(StoppedImport()) };
        await using var services = CreateServices(handler, new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderPickerAsync();
        if (isAi)
        {
            await renderer.RequestAiAsync();
        }

        await renderer.SelectFileAsync(new FileStub("prelude.png"));

        AssertOnlyAnotherFileHelps(renderer);
    }

    [Fact]
    public async Task ScoreFilePicker_ServerStopsTheImportWithoutAi_OffersNoSecondAttempt()
    {
        var refusal = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("Too many people are waiting.") };
        var handler = new PageHandler(new SavedScorePage([], 0)) { Remembered = true, Conversion = Task.FromResult(refusal) };
        await using var services = CreateServices(handler, new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderPickerAsync();
        await renderer.RequestAiAsync();
        await renderer.SelectFileAsync(new FileStub("prelude.png"));
        handler.Conversion = Task.FromResult(StoppedImport());

        await renderer.ClickAsync("Import without AI");

        AssertOnlyAnotherFileHelps(renderer);
    }

    private static HttpResponseMessage StoppedImport()
    {
        var response = new HttpResponseMessage(HttpStatusCode.GatewayTimeout) { Content = new StringContent("Import a smaller part.") };
        response.Headers.Add(ScoreImageApi.ImportStoppedHeader, "true");
        return response;
    }

    private static void AssertOnlyAnotherFileHelps(InteractiveRenderer renderer)
    {
        Assert.EndsWith("Import a smaller part.", Alert(renderer).Text.Trim(), StringComparison.Ordinal);
        Assert.DoesNotContain(renderer.Elements(), element =>
            element.Text.Trim() is AlternateRecognizerButton or "Retry AI import" or "Import without AI");
        Assert.False(IsDisabled(FileInput(renderer)));
    }

    [Fact]
    public async Task ScoreFilePicker_ImportEndsWhileTheLearnerPlays_WaitsUntilItIsOpened()
    {
        bool isPlaying = true;
        bool mayReplace = false;
        var opened = new List<ScoreImportSelection>();
        var announced = new List<string>();
        HttpResponseMessage converted = ConvertedScore();
        converted.Headers.Add(ScoreImageApi.ImportWarningsHeader, "measure 4 may be misread");
        var handler = new PageHandler(new SavedScorePage([], 0)) { Conversion = Task.FromResult(converted) };
        await using var services = CreateServices(handler, new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderPickerAsync(new()
        {
            [nameof(ScoreFilePicker.IsPlaying)] = () => isPlaying,
            [nameof(ScoreFilePicker.ConfirmReplaceAsync)] = () => Task.FromResult(mayReplace),
            [nameof(ScoreFilePicker.ScoreLoaded)] = EventCallback.Factory.Create<ScoreImportSelection>(this, opened.Add),
            [nameof(ScoreFilePicker.ImportReady)] = EventCallback.Factory.Create<string>(this, announced.Add),
        });

        await renderer.SelectFileAsync(new FileStub("prelude.png"));
        Assert.Empty(opened);
        Assert.Equal(["prelude is ready"], announced);
        Assert.Equal("prelude is ready", ImportResult(renderer).Text.Trim());

        // The learner keeps the exercise: the score waits on. It also outlasts another score.
        await renderer.ClickAsync("Open score");
        Assert.Empty(opened);
        mayReplace = true;
        await renderer.SelectFileAsync(new FileStub("other.mxl") { Content = await ConvertedScore().Content.ReadAsStreamAsync() });
        Assert.Single(opened);

        await renderer.ClickAsync("Open score");
        Assert.Equal(["other", "prelude"], opened.Select(selection => selection.Score.Title));
        Assert.Contains("Imported prelude", ImportResult(renderer).Text, StringComparison.Ordinal);
        Assert.Contains("measure 4 may be misread", ImportResult(renderer).Text, StringComparison.Ordinal);
        Assert.DoesNotContain(renderer.Elements(), element => element.Text.Trim() == "Open score");
    }

    [Fact]
    public async Task Piano_ImportEndsDuringAnExercise_KeepsTheExerciseUntilTheScoreIsOpened()
    {
        var conversion = new TaskCompletionSource<HttpResponseMessage>();
        var handler = new PageHandler(new SavedScorePage([], 0)) { Conversion = conversion.Task };
        await using var services = CreatePageServices(handler, new ScoreStoreStub(new SavedScorePage([], 0)));
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderAsync<Piano>();
        await renderer.ClickAsync(IsScoresOptions);
        Task importing = renderer.SelectFileAsync(new FileStub("prelude.png"));
        await renderer.ClickAsync(IsScoresOptions);
        await renderer.ClickAsync(IsRunButton("Start exercise"));

        await renderer.Dispatcher.InvokeAsync(() => conversion.SetResult(ConvertedScore()));
        await importing;

        Assert.Contains(renderer.Elements(), element => element.Name == "button" && IsRunButton("End exercise")(element));
        Assert.Contains(renderer.Elements(), element =>
            element.Attribute("role") == "status" && element.Text == "prelude is ready. Open it in Scores.");
        Assert.DoesNotContain(renderer.Elements(), element => element.Attribute("aria-labelledby") == "loaded-score-heading");

        await ConfirmClickAsync(renderer, button => button.Text.Trim() == "Open score");
        Assert.Contains("prelude", LoadedScore(renderer).Text, StringComparison.Ordinal);
    }

    /// <summary>The changes to make by hand would read as changes to the score that is on the staff until then.</summary>
    [Theory]
    [InlineData("Open score")]
    [InlineData(ImprovedTitle)]
    public async Task Piano_ReviewedImportEndsDuringAnExercise_ListsItsChangesToMakeByHandOnceItIsOpened(string opened)
    {
        await using var services = CreatePageServices(ReviewingServer(), MinuetStore());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderAsync<Piano>();
        await renderer.ClickAsync(IsScoresOptions);
        await renderer.RequestAiAsync();
        await renderer.ClickAsync(IsRunButton("Start exercise"));
        await renderer.SelectFileAsync(new FileStub("prelude.png"));
        Assert.Empty(ManualFixes(renderer));

        await ConfirmClickAsync(renderer, IsOpenMinuet);
        Assert.Empty(ManualFixes(renderer));
        await renderer.ClickAsync(opened == ImprovedTitle ? IsOpen(ImprovedTitle) : button => button.Text.Trim() == opened);

        Assert.Contains(ImprovedTitle, LoadedScore(renderer).Text, StringComparison.Ordinal);
        Assert.Equal([ManualFix], ManualFixes(renderer));
        Assert.DoesNotContain(renderer.Elements(), element => element.Text.Trim() == "Open score");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScoreFilePicker_RefusedAiImportRetriedAndCancelled_OffersBothWaysAgain(bool isWithoutAi)
    {
        var refusal = new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent("Too many people are waiting.") };
        var handler = new PageHandler(new SavedScorePage([], 0)) { Remembered = true, Conversion = Task.FromResult(refusal) };
        await using var services = CreateServices(handler, new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderPickerAsync();
        await renderer.RequestAiAsync();
        await renderer.SelectFileAsync(new FileStub("prelude.png"));
        Assert.Contains("Too many people are waiting.", Alert(renderer).Text, StringComparison.Ordinal);
        handler.Conversion = new TaskCompletionSource<HttpResponseMessage>().Task;

        Task importing = renderer.ClickAsync(isWithoutAi ? "Import without AI" : "Retry AI import");
        await renderer.ClickAsync("Cancel");
        await importing;

        Assert.Contains(Controls(renderer), control => control.Text.Trim() == "Import without AI" && !IsDisabled(control));
        Assert.Contains(Controls(renderer), control => control.Text.Trim() == "Retry AI import" && !IsDisabled(control));
    }

    [Theory]
    [InlineData("prelude.png", 10)]
    [InlineData("prelude.png", ScoreFilePicker.MaximumFileSizeBytes + 1)]
    [InlineData("prelude.txt", 10)]
    public async Task ScoreFilePicker_FileRefused_ExplainsWhyAndCanBeUsedAgain(string name, long size)
    {
        var refusal = new HttpResponseMessage(HttpStatusCode.UnprocessableEntity) { Content = new StringContent("No staves were found.") };
        var handler = new PageHandler(new SavedScorePage([], 0)) { Conversion = Task.FromResult(refusal) };
        await using var services = CreateServices(handler, new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderPickerAsync();

        await renderer.SelectFileAsync(new FileStub(name, size));

        Assert.StartsWith(
            "Could not load score",
            Assert.Single(renderer.Elements(), element => element.Attribute("role") == "alert").Text,
            StringComparison.Ordinal);
        Assert.False(IsDisabled(FileInput(renderer)));
        Assert.Empty(DropZoneProgress(renderer).Text);
        Assert.Empty(ImportResult(renderer).Text);
    }

    /// <summary>The library lists a saved score, and by then the import is old news.</summary>
    [Fact]
    public async Task ScoreFilePicker_ImportedScoreSaved_ClearsWhatTheImportReported()
    {
        HttpResponseMessage converted = ConvertedScore();
        converted.Headers.Add(ScoreImageApi.ImportWarningsHeader, "measure 4 may be misread");
        var handler = new PageHandler(new SavedScorePage([], 0)) { Conversion = Task.FromResult(converted) };
        await using var services = CreateServices(handler, new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        ScoreFilePicker picker = await renderer.RenderPickerAsync();
        await renderer.SelectFileAsync(new FileStub("prelude.png"));
        Assert.Contains("Imported prelude", ImportResult(renderer).Text, StringComparison.Ordinal);
        Assert.Contains("measure 4 may be misread", ImportResult(renderer).Text, StringComparison.Ordinal);

        await renderer.Dispatcher.InvokeAsync(picker.ClearImportMessage);

        Assert.Empty(ImportResult(renderer).Text.Trim());
    }

    /// <summary>The refused file is another one than the score that was saved, and its second attempt is still offered.</summary>
    [Fact]
    public async Task ScoreFilePicker_ScoreSavedAfterAnotherFileWasRefused_KeepsTheAlertWithItsSecondAttempt()
    {
        var refusal = new HttpResponseMessage(HttpStatusCode.UnprocessableEntity) { Content = new StringContent("No staves were found.") };
        var handler = new PageHandler(new SavedScorePage([], 0)) { Conversion = Task.FromResult(refusal) };
        await using var services = CreateServices(handler, new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        ScoreFilePicker picker = await renderer.RenderPickerAsync();
        await renderer.SelectFileAsync(new FileStub("prelude.png"));

        await renderer.Dispatcher.InvokeAsync(picker.ClearImportMessage);

        Assert.Contains("No staves were found.", Alert(renderer).Text, StringComparison.Ordinal);
        Assert.Contains(renderer.Elements(), element => element.Text.Trim() == AlternateRecognizerButton);
    }

    /// <summary>What the import reported is about the score that was replaced; one that stays open keeps its line.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Piano_AnotherScoreOpenedFromTheSavedScores_ClearsWhatTheImportReportedOnlyIfItOpens(bool opens)
    {
        ScoreStoreStub store = MinuetStore();
        if (!opens)
        {
            store.Find = _ => Task.FromException<SavedScoreDetails>(new InvalidDataException("The saved score could not be read."));
        }

        var handler = new PageHandler(new SavedScorePage([], 0)) { Conversion = Task.FromResult(ConvertedScore()) };
        await using var services = CreatePageServices(handler, store);
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderAsync<Piano>();
        await renderer.ClickAsync(IsScoresOptions);
        await renderer.SelectFileAsync(new FileStub("prelude.png"));
        Assert.Contains("Imported prelude", ImportResult(renderer).Text, StringComparison.Ordinal);

        await renderer.ClickAsync(IsOpenMinuet);

        Assert.Contains(opens ? "Minuet" : "prelude", LoadedScore(renderer).Text, StringComparison.Ordinal);
        Assert.Equal(!opens, ImportResult(renderer).Text.Contains("Imported prelude", StringComparison.Ordinal));
        Assert.Equal(opens, ImportResult(renderer).Text.Trim().Length == 0);
    }

    /// <summary>Both open a saved score too, but one the picker has just reported on.</summary>
    [Fact]
    public async Task Piano_ReviewedImportThenItsOriginalOpened_KeepsEachLineUntilAnotherScoreIsOpened()
    {
        var handler = new PageHandler(new SavedScorePage([], 0)) { Remembered = true, Conversion = Task.FromResult(ReviewedScore()) };
        await using var services = CreatePageServices(handler, MinuetStore());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderAsync<Piano>();
        await renderer.ClickAsync(IsScoresOptions);
        await renderer.RequestAiAsync();

        await renderer.SelectFileAsync(new FileStub("prelude.png"));
        Assert.Contains("Imported prelude", ImportResult(renderer).Text, StringComparison.Ordinal);

        await renderer.ClickAsync("Open original of last AI import");
        Assert.Contains("Opened the original recognized score", ImportResult(renderer).Text, StringComparison.Ordinal);

        await renderer.ClickAsync(IsOpenMinuet);
        Assert.Empty(ImportResult(renderer).Text.Trim());
    }

    /// <summary>The list is about the score the AI reviewed, and would read as changes to make in any other one.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Piano_AnotherScoreOpenedAfterAReviewedImport_ClearsItsChangesToMakeByHandOnlyIfItOpens(bool opens)
    {
        ScoreStoreStub store = MinuetStore();
        if (!opens)
        {
            store.Find = _ => Task.FromException<SavedScoreDetails>(new InvalidDataException("The saved score could not be read."));
        }

        await using var services = CreatePageServices(ReviewingServer(), store);
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await ImportWithAiAsync(renderer);
        Assert.Equal([ManualFix], ManualFixes(renderer));

        await renderer.ClickAsync(IsOpenMinuet);

        Assert.Contains(opens ? "Minuet" : ImprovedTitle, LoadedScore(renderer).Text, StringComparison.Ordinal);
        Assert.Equal(opens ? [] : [ManualFix], ManualFixes(renderer));
    }

    /// <summary>
    /// An import with AI review saves its versions by itself, so both are in the saved scores while its list shows, and the
    /// list holds for both: neither has the changes the AI could not make.
    /// </summary>
    [Fact]
    public async Task Piano_ReviewedImportSavedAndItsVersionsOpenedInTurn_KeepsItsChangesToMakeByHand()
    {
        await using var services = CreatePageServices(ReviewingServer(), MinuetStore());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await ImportWithAiAsync(renderer);

        await renderer.ClickAsync("Save changes");
        Assert.Equal([ManualFix], ManualFixes(renderer));

        await renderer.ClickAsync(IsOpen(ImprovedTitle));
        Assert.Equal([ManualFix], ManualFixes(renderer));

        await renderer.ClickAsync("Open original of last AI import");
        Assert.Equal([ManualFix], ManualFixes(renderer));

        await renderer.ClickAsync(IsOpen(ImprovedTitle));
        Assert.Contains(ImprovedTitle, LoadedScore(renderer).Text, StringComparison.Ordinal);
        Assert.Equal([ManualFix], ManualFixes(renderer));

        await renderer.ClickAsync(IsOpen("prelude"));
        Assert.DoesNotContain(ImprovedTitle, LoadedScore(renderer).Text, StringComparison.Ordinal);
        Assert.Equal([ManualFix], ManualFixes(renderer));
    }

    /// <summary>A score the device could not store gets its place in the library only when the learner saves it.</summary>
    [Fact]
    public async Task Piano_ReviewedImportSavedByHand_KeepsItsChangesToMakeByHandUntilAnotherScoreIsOpened()
    {
        ScoreStoreStub store = MinuetStore();
        store.FailImportSave = true;
        await using var services = CreatePageServices(ReviewingServer(), store);
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await ImportWithAiAsync(renderer);

        await renderer.ClickAsync("Save score");
        await renderer.ClickAsync(IsOpen(ImprovedTitle));
        Assert.Equal([ManualFix], ManualFixes(renderer));

        await renderer.ClickAsync(IsOpenMinuet);
        Assert.Empty(ManualFixes(renderer));
    }

    /// <summary>The page hears only of a score that was opened, so an import that stays on the staff keeps its line.</summary>
    [Fact]
    public async Task SavedScoreLibrary_LearnerKeepsTheRunningExercise_OpensNothing()
    {
        int loads = 0;
        await using var services = CreatePageServices(new PageHandler(new SavedScorePage([], 0)), MinuetStore());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderAsync<SavedScoreLibrary>(new()
        {
            [nameof(SavedScoreLibrary.ConfirmReplaceAsync)] = () => Task.FromResult(false),
            [nameof(SavedScoreLibrary.ScoreLoaded)] = EventCallback.Factory.Create<SavedScoreDetails>(this, _ => loads++),
        });

        await renderer.ClickAsync(IsOpenMinuet);

        Assert.Equal(0, loads);
    }

    /// <summary>The scores are below the staff, so the page goes there with the score; one that stays unread moves nothing.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Piano_SavedScorePicked_ScrollsToTheStaffOnlyIfItOpens(bool opens)
    {
        ScoreStoreStub store = MinuetStore();
        if (!opens)
        {
            store.Find = _ => Task.FromException<SavedScoreDetails>(new InvalidDataException("The saved score could not be read."));
        }

        await using var services = CreatePageServices(new PageHandler(new SavedScorePage([], 0)), store);
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderAsync<Piano>();
        Assert.Equal(0, StaffScrolls(services));

        await renderer.ClickAsync(IsOpenMinuet);
        Assert.Equal(opens ? 1 : 0, StaffScrolls(services));

        await renderer.ClickAsync(button => button.Text.Contains("Staff view", StringComparison.Ordinal));
        Assert.Equal(opens ? 1 : 0, StaffScrolls(services));
    }

    /// <summary>The info of a sound view opens and closes from its card's heading, like Staff view and Options, and leaves the other card's shut.</summary>
    [Theory]
    [InlineData("Waveform", "waveform", "spectrum", "signal\\s+amplitude, not pitch\\..*Signal")]
    [InlineData("Frequency spectrum", "spectrum", "waveform", "higher overtones shapes its piano-like tone\\..*Relative strength")]
    public async Task Piano_SoundPanelInfo_OpensAndClosesFromItsButton(string title, string id, string otherId, string expected)
    {
        await using var services = CreatePageServices(new PageHandler(new SavedScorePage([], 0)), MinuetStore());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderAsync<Piano>();
        string closed = GetCard(id);
        Assert.DoesNotMatch(new Regex(expected, RegexOptions.Singleline), closed);

        await renderer.ClickAsync(IsInfoButton);
        Assert.Matches(new Regex($"id=\"{id}-info\".*{expected}", RegexOptions.Singleline), GetCard(id));
        Assert.DoesNotContain($"id=\"{otherId}-info\"", GetCard(otherId), StringComparison.Ordinal);
        Assert.Equal(("true", $"{id}-info"), GetButtonState());

        await renderer.ClickAsync(IsInfoButton);
        Assert.Equal(closed, GetCard(id));
        Assert.Equal(("false", $"{id}-info"), GetButtonState());

        bool IsInfoButton(RenderedElement element) => element.Attribute("aria-label") == $"{title} info";

        // The info has no changing parts, so the renderer has it as the card's HTML and not as elements.
        string GetCard(string cardId) =>
            Assert.Single(renderer.Elements(), element => element.Attribute("id") == $"{cardId}-analysis-panel").Text;

        (string?, string?) GetButtonState()
        {
            RenderedElement button = Assert.Single(renderer.Elements(), IsInfoButton);
            return (button.Attribute("aria-expanded"), button.Attribute("aria-controls"));
        }
    }

    /// <summary>
    /// A phone shows the tempo in Staff view and wider screens in the staff's header (app.css hides the other one), so both
    /// are the tempo of the page, as the field in Timing &amp; metronome is.
    /// </summary>
    [Theory]
    [InlineData("Increase tempo", "91")]
    [InlineData("Decrease tempo", "89")]
    public async Task Piano_TempoSteppedInStaffView_ChangesItEverywhere(string step, string expected)
    {
        await using var services = CreatePageServices(new PageHandler(new SavedScorePage([], 0)), MinuetStore());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderAsync<Piano>();
        Assert.Equal(["90"], GetTempos());

        await renderer.ClickAsync(button => button.Text.Contains("Staff view", StringComparison.Ordinal));
        Assert.Equal(["90", "90"], GetTempos());

        ulong stepInStaffView = renderer.Elements()
            .SkipWhile(element => element.Attribute("id") != "grand-staff-view-options")
            .Single(element => element.Attribute("aria-label") == step)
            .Handlers["onclick"];
        await renderer.ClickAsync(button => button.Handlers.GetValueOrDefault("onclick") == stepInStaffView);

        Assert.Equal([expected, expected], GetTempos());
        Assert.Contains(renderer.Elements(), element => element.Name == "span" && element.Text == $"4/4 · {expected} BPM");

        string[] GetTempos() =>
            [.. renderer.Elements().Where(element => element.Attribute("aria-label") == "Tempo (BPM)").Select(element => element.Attribute("value")!)];
    }

    /// <summary>What the import reports, and the button that saves it, are where the file was chosen.</summary>
    [Fact]
    public async Task Piano_ScoreFromAFile_LeavesThePageWhereItIs()
    {
        var handler = new PageHandler(new SavedScorePage([], 0)) { Remembered = true, Conversion = Task.FromResult(ReviewedScore()) };
        await using var services = CreatePageServices(handler, MinuetStore());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await ImportWithAiAsync(renderer);
        Assert.Contains("prelude", LoadedScore(renderer).Text, StringComparison.Ordinal);

        await renderer.ClickAsync("Open original of last AI import");

        Assert.Equal(0, StaffScrolls(services));
    }

    /// <summary>The page reads the stored choices only after it is drawn, when the learner can already make one.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Piano_PanelHiddenWhileTheStoredChoicesAreRead_StaysHidden(bool fromMenu)
    {
        await using var services = CreatePageServices(new PageHandler(new SavedScorePage([], 0)), MinuetStore());
        var storageAnswer = new TaskCompletionSource();
        ((SilentPageRuntime)services.GetRequiredService<IJSRuntime>()).StorageAnswer = storageAnswer.Task;
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        Task rendering = renderer.RenderAsync<Piano>();
        Assert.False(IsScoresPanelHidden());

        Task hiding = fromMenu ? renderer.TogglePanelAsync("Scores") : renderer.HideScoresPanelAsync();
        // The press waits its turn while the page is still at work, so look only after it.
        await renderer.Dispatcher.InvokeAsync(() => Assert.True(IsScoresPanelHidden()));
        storageAnswer.SetResult();
        await Task.WhenAll(rendering, hiding);

        Assert.True(IsScoresPanelHidden());

        bool IsScoresPanelHidden() =>
            renderer.Elements().Single(element => element.Attribute("aria-labelledby") == "saved-scores-heading").Attribute("hidden") == bool.TrueString;
    }

    [Theory]
    [InlineData("prelude.png")]
    [InlineData("prelude.pdf")]
    public async Task ScoreFilePicker_ServerUnreachable_SaysSoInPlainWords(string name)
    {
        await using var services = CreateServices(UnreachableServer(), new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderPickerAsync();

        await renderer.SelectFileAsync(new FileStub(name));

        Assert.Equal(ScoreImportFailure.ServerUnreachableMessage, Alert(renderer).Text);
        Assert.False(IsDisabled(FileInput(renderer)));
    }

    /// <summary>The hosted site keeps serving the app while the server behind it, with both recognizers, is off.</summary>
    [Fact]
    public async Task ScoreFilePicker_ImageWhileTheServerIsOff_SaysSoAndOffersNoSecondAttempt()
    {
        var handler = new PageHandler(new SavedScorePage([], 0)) { IsServerOff = true };
        await using var services = CreateServices(handler, new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderPickerAsync();

        await renderer.SelectFileAsync(new FileStub("prelude.png"));

        Assert.Contains(ServerOff, Alert(renderer).Text, StringComparison.Ordinal);
        Assert.DoesNotContain(renderer.Elements(), element => element.Text.Trim() == AlternateRecognizerButton);
    }

    [Fact]
    public async Task ScoreFilePicker_KeyEnteredWhileTheServerIsOff_SaysSoAtTheKeyField()
    {
        var handler = new PageHandler(new SavedScorePage([], 0)) { IsServerOff = true };
        await using var services = CreateServices(handler, new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await EnterKeyAsync(renderer);

        Assert.Contains(ServerOff, Alert(renderer).Text, StringComparison.Ordinal);
    }

    /// <summary>The file stays ready, so it can go through once the server is back on.</summary>
    [Fact]
    public async Task Piano_AiImportWhileTheServerIsOff_SaysSoAndKeepsTheFile()
    {
        var handler = new PageHandler(new SavedScorePage([], 0)) { Remembered = true, Conversion = Task.FromResult(PageHandler.ServerOffPage()) };
        await using var services = CreatePageServices(handler, MinuetStore());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());

        await ImportWithAiAsync(renderer);

        Assert.Contains(renderer.Elements(), element =>
            element.Attribute("id") == "score-file-error" && element.Text.Contains(ServerOff, StringComparison.Ordinal));
        Assert.Contains(renderer.Elements(), element => element.Name == "button" && element.Text.Trim() == "Retry AI import");
    }

    [Fact]
    public async Task ScoreFilePicker_ServerUnreachableForTheAlternateRecognizer_SaysSoInPlainWords()
    {
        PageHandler handler = UnreachableServer();
        await using var services = CreateServices(handler, new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderPickerAsync();
        await renderer.SelectFileAsync(new FileStub("prelude.png"));

        await renderer.ClickAsync(AlternateRecognizerButton);

        Assert.Equal("/" + ScoreImageApi.AlternateConversionRoute, handler.Paths[^1]);
        Assert.Equal(ScoreImportFailure.ServerUnreachableMessage, Alert(renderer).Text);
    }

    /// <summary>The browser reports a file chooser closed without a file as a choice of no files.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    public async Task ScoreFilePicker_FileChooserClosedWithoutAFile_ChangesNothing(HttpStatusCode? earlierImport)
    {
        int questions = 0;
        int loads = 0;
        var conversion = earlierImport == HttpStatusCode.OK
            ? ConvertedScore()
            : new HttpResponseMessage(HttpStatusCode.UnprocessableEntity) { Content = new StringContent("No staves were found.") };
        var handler = new PageHandler(new SavedScorePage([], 0)) { Conversion = Task.FromResult(conversion) };
        await using var services = CreateServices(handler, new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderPickerAsync(new()
        {
            [nameof(ScoreFilePicker.ConfirmReplaceAsync)] = () =>
            {
                questions++;
                return Task.FromResult(true);
            },
            [nameof(ScoreFilePicker.ScoreLoaded)] = EventCallback.Factory.Create<ScoreImportSelection>(this, _ => loads++),
        });
        if (earlierImport is not null)
        {
            await renderer.SelectFileAsync(new FileStub("prelude.png"));
        }

        var before = (Shown(renderer), questions, loads, handler.Paths.Count);

        await renderer.SelectFileAsync();

        Assert.Equal(before, (Shown(renderer), questions, loads, handler.Paths.Count));
    }

    [Fact]
    public async Task ScoreFilePicker_AiImportFails_ReportsAProblemInsteadOfAResult()
    {
        var handler = new PageHandler(new SavedScorePage([], 0))
        {
            Remembered = true,
            Conversion = Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)),
        };
        await using var services = CreateServices(handler, new BrowserRuntime());
        await using var renderer = new InteractiveRenderer(services, services.GetRequiredService<ILoggerFactory>());
        await renderer.RenderPickerAsync();
        await renderer.RequestAiAsync();

        await renderer.SelectFileAsync(new FileStub("prelude.png"));

        Assert.Contains(
            "Could not complete the AI image import",
            Assert.Single(renderer.Elements(), element => element.Attribute("role") == "alert").Text,
            StringComparison.Ordinal);
        Assert.Empty(ImportResult(renderer).Text);
        Assert.Contains(renderer.Elements(), element => element.Name == "button" && element.Text.Trim() == "Retry AI import");
    }

    [Fact]
    public async Task SavedScoreLibrary_EveryRecord_OffersItsSourceFileOrAnExportAndARename()
    {
        Guid withSource = Guid.NewGuid();
        Guid withoutSource = Guid.NewGuid();
        var scores = new SavedScorePage([
            new SavedScoreSummary(withSource, "Original", 1, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch) { HasSource = true },
            new SavedScoreSummary(withoutSource, "Older score", 1, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch),
        ], 2);
        await using var services = CreateServices(new PageHandler(scores));
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<SavedScoreLibrary>()).ToHtmlString());

        // Both files come from this device, so no download is a server link.
        Assert.DoesNotContain("/api/", html, StringComparison.Ordinal);
        Assert.Contains("Download source MusicXML for Original", html, StringComparison.Ordinal);
        Assert.Contains("Download MusicXML for Older score", html, StringComparison.Ordinal);
        Assert.True(
            html.IndexOf("Rename Older score", StringComparison.Ordinal) is var rename and > 0 &&
            rename < html.IndexOf("Delete Older score", StringComparison.Ordinal));
    }

    private static ServiceProvider CreateServices(PageHandler handler, IJSRuntime? jsRuntime = null, string scheme = "https", TimeProvider? time = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var client = new HttpClient(handler) { BaseAddress = new Uri($"{scheme}://localhost/") };
        services.AddSingleton(new ScoreFileImporter(client));
        services.AddSingleton<ISavedScoreStore>(new ScoreStoreStub(handler.Page));
        services.AddSingleton(jsRuntime ?? new NoopJsRuntime());
        services.AddSingleton(time ?? TimeProvider.System);
        return services.BuildServiceProvider();
    }

    /// <summary>What the whole page needs, in a <see cref="SilentPageRuntime"/>.</summary>
    private static ServiceProvider CreatePageServices(PageHandler handler, ISavedScoreStore store)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(new ScoreFileImporter(new HttpClient(handler) { BaseAddress = new Uri("https://localhost/") }));
        services.AddSingleton(store);
        services.AddSingleton<IJSRuntime, SilentPageRuntime>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<PianoCanvasScript>();
        services.AddSingleton<WebAudioSession>();
        services.AddSingleton<IBrowserScoreAudio>(provider => provider.GetRequiredService<WebAudioSession>());
        services.AddSingleton<IBrowserMetronomeAudio>(provider => provider.GetRequiredService<WebAudioSession>());
        services.AddSingleton<BrowserScorePlayback>();
        services.AddSingleton<BrowserMetronome>();
        services.AddSingleton<ExerciseClick>();
        services.AddSingleton<LocalLibrary>();
        services.AddSingleton<ILocalProgressStorage, LocalProgressStorage>();
        services.AddSingleton<ProgressStore>();
        return services.BuildServiceProvider();
    }

    private static bool IsScoresOptions(RenderedElement element) => element.Attribute("aria-controls") == "score-options";

    private static bool IsEnterKey(RenderedElement element) => element.Name == "button" && element.Text.Trim() == "Enter key";

    /// <summary>The score picker with the options outlet where its import and key controls appear.</summary>
    private sealed class PickerWithOptions : ComponentBase
    {
        private bool areOptionsOpen = true;

        [Parameter]
        public Dictionary<string, object?> PickerParameters { get; set; } = [];

        internal void Show(bool areOptionsOpen)
        {
            this.areOptionsOpen = areOptionsOpen;
            StateHasChanged();
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "div");
            builder.AddAttribute(1, "hidden", !areOptionsOpen);
            builder.OpenComponent<SectionOutlet>(2);
            builder.AddComponentParameter(3, nameof(SectionOutlet.SectionId), SavedScoreLibrary.OptionsSection);
            builder.CloseComponent();
            builder.CloseElement();

            builder.OpenComponent<ScoreFilePicker>(4);
            builder.AddComponentParameter(5, nameof(ScoreFilePicker.KeyRequested), EventCallback.Factory.Create(this, () => Show(areOptionsOpen: true)));
            foreach ((string name, object? value) in PickerParameters)
            {
                builder.AddComponentParameter(6, name, value);
            }
            builder.CloseComponent();
        }
    }

    /// <summary>The saved scores the library lists, and a server that records every request it gets.</summary>
    private sealed class PageHandler(SavedScorePage page) : HttpMessageHandler
    {
        internal SavedScorePage Page { get; } = page;

        internal bool RejectKey { get; init; }
        internal bool Remembered { get; init; }
        internal bool FailForget { get; init; }

        /// <summary>The server forgets a key once this is done; at once if a test sets nothing.</summary>
        internal Task Forgetting { get; init; } = Task.CompletedTask;

        /// <summary>Whether CloudFront answers every request, because the server behind it is off.</summary>
        internal bool IsServerOff { get; init; }

        internal ScoreImageAiRefusal? RestoreRefusal { get; init; }
        /// <summary>The answer to an image sent for recognition: by either recognizer, with or without AI review.</summary>
        internal Task<HttpResponseMessage>? Conversion { get; set; }

        /// <summary>How many imports have their turn before the page's own, while that one waits.</summary>
        internal int? Ahead { get; set; }

        internal ScoreImageAiKeyRequest? Submission { get; private set; }
        internal string? Forgotten { get; private set; }

        internal List<string> Paths { get; } = [];

        internal static HttpResponseMessage ServerOffPage() => new(HttpStatusCode.GatewayTimeout)
        {
            Content = new StringContent("<HTML><H1>504 Gateway Timeout ERROR</H1></HTML>", Encoding.UTF8, "text/html"),
        };

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);
            if (IsServerOff)
            {
                return ServerOffPage();
            }

            switch (request.RequestUri.AbsolutePath)
            {
                case "/" + ScoreImageApi.RestoreAiKeyRoute:
                    Assert.Equal("restore", request.Headers.GetValues(ScoreImageApi.AiKeyHeader).Single());
                    if (RestoreRefusal is { } refusal)
                    {
                        var refused = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                        refused.Headers.Add(ScoreImageApi.AiRefusalHeader, refusal.ToString());
                        return refused;
                    }

                    return Remembered
                        ? new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = JsonContent.Create(new ScoreImageAiKey(SealedKey, null) { Remembered = true }),
                        }
                        : new HttpResponseMessage(HttpStatusCode.NoContent);
                case "/" + ScoreImageApi.ForgetAiKeyRoute:
                    Forgotten = request.Headers.GetValues(ScoreImageApi.AiKeyHeader).Single();
                    await Forgetting;
                    return new HttpResponseMessage(FailForget ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.NoContent);
                case "/" + ScoreImageApi.AiKeyRoute:
                    Submission = await request.Content!.ReadFromJsonAsync<ScoreImageAiKeyRequest>(cancellationToken);
                    return new HttpResponseMessage(RejectKey ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
                    {
                        Content = JsonContent.Create(new ScoreImageAiKey(SealedKey, 4.25m) { Remembered = Submission!.Remember }),
                    };
                case "/api/score-images/convert" or "/" + ScoreImageApi.AiConversionRoute or
                    "/" + ScoreImageApi.AlternateConversionRoute:
                    return await Conversion!.WaitAsync(cancellationToken);
                case string path when path.StartsWith("/" + ScoreImageApi.ImportLineRoute, StringComparison.Ordinal):
                    return request.Method == HttpMethod.Get
                        ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new ImportLinePosition(Ahead)) }
                        : new HttpResponseMessage(HttpStatusCode.NoContent);
                default:
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(Page) };
            }
        }
    }

    /// <summary>A browser whose storage does not work and whose other scripts answer nothing.</summary>
    private sealed class SilentPageRuntime : IJSInProcessRuntime, IJSObjectReference
    {
        /// <summary>How often the page was asked to go to the staff.</summary>
        internal int StaffScrolls { get; private set; }

        internal List<ElementReference> Focused { get; } = [];

        /// <summary>The storage fails once this is done; at once if a test sets nothing.</summary>
        internal Task StorageAnswer { get; set; } = Task.CompletedTask;

        public TResult Invoke<TResult>(string identifier, params object?[]? args) => default!;

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            if (identifier == FocusFunction)
            {
                Focused.Add((ElementReference)args![0]!);
            }

            return ValueTask.FromResult(this is TValue module ? module : default!);
        }

        // Modules are imported, and their functions called, with a cancellation token.
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            if (identifier == "scrollToStaff")
            {
                StaffScrolls++;
            }

            return identifier == "import" && args is ["./js/local-library.js"]
                ? FailStorageAsync<TValue>()
                : ValueTask.FromResult(this is TValue module ? module : default!);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private async ValueTask<TValue> FailStorageAsync<TValue>()
        {
            await StorageAnswer;
            throw new JSException("This browser stores nothing.");
        }
    }

    private sealed class NoopJsRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");
    }

    private static Predicate<RenderedElement> IsLabelOf(RenderedElement dialog, string ariaAttribute) =>
        element => element.Attribute("id") is { } id && id == dialog.Attribute(ariaAttribute);

    private static int CountOf(string text, string value)
    {
        int count = 0;
        for (int index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static HttpResponseMessage ConvertedScore() => new(HttpStatusCode.OK)
    {
        Content = new ByteArrayContent(FixtureBytes("clean-audiveris.mxl")),
    };

    private static byte[] FixtureBytes(string name) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", name));

    /// <summary>An import that AI review improved, so its original can be opened too.</summary>
    private static HttpResponseMessage ReviewedScore(params string[] manualFixes) => new(HttpStatusCode.OK)
    {
        Content = JsonContent.Create(new ScoreImageAiResult(
            manualFixes.Length == 0 ? ScoreImageAiStatus.Improved : ScoreImageAiStatus.PartiallyImproved,
            FixtureBytes("clean-audiveris.mxl"), FixtureBytes("dense-audiveris.mxl"),
            Guid.NewGuid(), Guid.NewGuid(), "Corrected measure 1.", manualFixes)),
    };

    /// <summary>A server whose AI review improves every image, with one change left for the learner to make.</summary>
    private static PageHandler ReviewingServer() =>
        new(new SavedScorePage([], 0)) { Remembered = true, Conversion = Task.FromResult(ReviewedScore(ManualFix)) };

    /// <summary>Opens the page and imports prelude.png with AI review.</summary>
    private static async Task ImportWithAiAsync(InteractiveRenderer renderer)
    {
        await renderer.RenderAsync<Piano>();
        await renderer.ClickAsync(IsScoresOptions);
        await renderer.RequestAiAsync();
        await renderer.SelectFileAsync(new FileStub("prelude.png"));
    }

    // The changes the AI review left for the learner, as listed under the import.
    private static string[] ManualFixes(InteractiveRenderer renderer) =>
        [.. renderer.Elements()
            .SkipWhile(element => element.Attribute("aria-labelledby") != "ai-manual-fixes-label")
            .Skip(1)
            .TakeWhile(element => element.Name == "li")
            .Select(element => element.Text)];

    /// <summary>A server that is down or out of reach, in the words Chromium's failed request carries.</summary>
    private static PageHandler UnreachableServer() => new(new SavedScorePage([], 0))
    {
        Conversion = Task.FromException<HttpResponseMessage>(new HttpRequestException("TypeError: Failed to fetch")),
    };

    private static RenderedElement Alert(InteractiveRenderer renderer) =>
        Assert.Single(renderer.Elements(), element => element.Attribute("role") == "alert");

    // Everything on the page that a learner can read or use.
    private static string Shown(InteractiveRenderer renderer) =>
        string.Join('\n', renderer.Elements().Select(element => $"{element.Name} {IsDisabled(element)} {element.Text}"));

    private static IEnumerable<RenderedElement> Controls(InteractiveRenderer renderer) =>
        renderer.Elements().Where(element => element.Name is "input" or "button" && element.Attribute("value") is not ("cancel" or "confirm"));

    private static RenderedElement FileInput(InteractiveRenderer renderer) =>
        Assert.Single(renderer.Elements(), element => element.Attribute("type") == "file");

    // The run button in the grand staff's header, whose text differs by the width of the page.
    private static Func<RenderedElement, bool> IsRunButton(string text) => button =>
        button.Attribute("class")?.Contains("run", StringComparison.Ordinal) == true && button.Text.Contains(text, StringComparison.Ordinal);

    // Presses a button that asks first, and says yes.
    private static async Task ConfirmClickAsync(InteractiveRenderer renderer, Func<RenderedElement, bool> isButton)
    {
        Task clicking = renderer.ClickAsync(isButton);
        await renderer.AnswerAsync(isConfirmed: true);
        await clicking;
    }

    private static async Task WaitForProgressAsync(InteractiveRenderer renderer, string expected)
    {
        for (int attempt = 0; !DropZoneProgress(renderer).Text.Contains(expected, StringComparison.Ordinal); attempt++)
        {
            Assert.True(attempt < 1000, $"The drop zone never said '{expected}': {DropZoneProgress(renderer).Text}");
            await Task.Delay(TimeSpan.FromMilliseconds(5));
        }
    }

    private static bool IsDisabled(RenderedElement control) => control.Attributes.GetValueOrDefault("disabled") is true;

    // Both live regions are on the page from the start, so a screen reader announces what appears in them.
    private static RenderedElement DropZoneProgress(InteractiveRenderer renderer) =>
        Assert.Single(renderer.Elements(), IsStatus("score-drop-zone-progress"));

    private static RenderedElement ImportResult(InteractiveRenderer renderer) =>
        Assert.Single(renderer.Elements(), IsStatus("score-import-result"));

    private static Predicate<RenderedElement> IsStatus(string className) =>
        element => element.Attribute("class") == className && element.Attribute("role") == "status";

    private static RenderedElement LoadedScore(InteractiveRenderer renderer) =>
        Assert.Single(renderer.Elements(), element => element.Attribute("aria-labelledby") == "loaded-score-heading");

    private static int StaffScrolls(ServiceProvider services) =>
        ((SilentPageRuntime)services.GetRequiredService<IJSRuntime>()).StaffScrolls;

    private static bool IsOpenMinuet(RenderedElement button) => IsOpen("Minuet")(button);

    private static Func<RenderedElement, bool> IsOpen(string title) => button => button.Attribute("aria-label") == $"Load {title}";

    // A library that holds one score, Minuet.
    private static ScoreStoreStub MinuetStore()
    {
        var minuet = new SavedScoreSummary(Guid.NewGuid(), "Minuet", 1, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
        var score = new Score(
            minuet.Title,
            new TimeSignature(3, new NoteValue(4)),
            new Tempo(120),
            0,
            [new ScoreMeasure([new ScoreNote(new Pitch(NoteLetter.D, 0, 5), new NoteValue(4), 0, 0, Staff.Treble)], [])]);
        return new ScoreStoreStub(new SavedScorePage([minuet], 1))
        {
            Find = id => Task.FromResult(new SavedScoreDetails(id, score, minuet.CreatedAt, minuet.UpdatedAt)),
        };
    }

    private static bool IsDropZoneLit(InteractiveRenderer renderer) =>
        Assert.Single(renderer.Elements(), element => element.Handlers.ContainsKey("ondrop"))
            .Attribute("class")!
            .Split(' ')
            .Contains("score-drop-zone-over");

    /// <summary>
    /// An element as the page has it now: its attributes, its event handlers, all the text inside it, and the id of the
    /// reference a component keeps to it, if any.
    /// </summary>
    private sealed record RenderedElement(
        string Name,
        IReadOnlyDictionary<string, object?> Attributes,
        IReadOnlyDictionary<string, ulong> Handlers,
        string Text,
        string? ReferenceId)
    {
        internal string? Attribute(string name) => Attributes.GetValueOrDefault(name)?.ToString();
    }

#pragma warning disable BL0006 // Reading the render tree is what this renderer is for; it is test code, not app code.
    /// <summary>
    /// Renders a component as the running app does, so a test can press its buttons and see what follows;
    /// <see cref="HtmlRenderer"/> renders once and dispatches no events.
    /// </summary>
    private sealed class InteractiveRenderer : Renderer
    {
        private int rootComponentId;

        // Lets components focus their elements through the page's script, as the running app's renderer does.
        internal InteractiveRenderer(IServiceProvider services, ILoggerFactory loggerFactory)
            : base(services, loggerFactory) =>
            ElementReferenceContext = new WebElementReferenceContext(services.GetRequiredService<IJSRuntime>());

        public override Dispatcher Dispatcher { get; } = Dispatcher.CreateDefault();

        internal Task<TComponent> RenderAsync<TComponent>(Dictionary<string, object?>? parameters = null)
            where TComponent : IComponent =>
            Dispatcher.InvokeAsync(async () =>
            {
                var component = (TComponent)InstantiateComponent(typeof(TComponent));
                rootComponentId = AssignRootComponentId(component);
                await RenderRootComponentAsync(rootComponentId, ParameterView.FromDictionary(parameters ?? []));
                return component;
            });

        internal async Task<ScoreFilePicker> RenderPickerAsync(Dictionary<string, object?>? parameters = null)
        {
            await RenderAsync<PickerWithOptions>(new() { [nameof(PickerWithOptions.PickerParameters)] = parameters ?? [] });
            return Components(rootComponentId).OfType<ScoreFilePicker>().Single();
        }

        /// <summary>
        /// Chooses <paramref name="files"/> in the score picker's file input, or closes its file chooser when there are none; the
        /// task ends when its handler does.
        /// </summary>
        internal Task SelectFileAsync(params IBrowserFile[] files) => Dispatcher.InvokeAsync(() =>
        {
            InputFile input = Components(rootComponentId)
                .OfType<InputFile>()
                .Single(input => input.AdditionalAttributes!.TryGetValue("id", out object? id) && id is "score-file");
            return input.OnChange.InvokeAsync(new InputFileChangeEventArgs(files));
        });

        /// <summary>Clicks the button that reads <paramref name="text"/>; the task ends when its handler does.</summary>
        internal Task ClickAsync(string text) => ClickAsync(button => button.Text.Trim() == text);

        /// <summary>Clicks the one button <paramref name="isButton"/> picks; the task ends when its handler does.</summary>
        internal Task ClickAsync(Func<RenderedElement, bool> isButton)
        {
            ulong onClick = Elements().Single(element => element.Name == "button" && isButton(element)).Handlers["onclick"];
            return Dispatcher.InvokeAsync(() => DispatchEventAsync(onClick, null, new MouseEventArgs()));
        }

        internal Task RememberAsync()
        {
            ulong handler = Elements().Single(e => e.Attribute("id") == "remember-openrouter").Handlers["onchange"];
            return Dispatcher.InvokeAsync(() => DispatchEventAsync(handler, null, new ChangeEventArgs { Value = true }));
        }

        /// <summary>Types the OpenRouter key, on a page with other text fields too.</summary>
        internal Task TypeKeyAsync(string key)
        {
            ulong handler = Elements().Single(element => element.Attribute("type") == "password").Handlers["oninput"];
            return Dispatcher.InvokeAsync(() => DispatchEventAsync(handler, null, new ChangeEventArgs { Value = key }));
        }

        /// <summary>Ticks "AI review for imports", on a page with other checkboxes too.</summary>
        internal Task RequestAiAsync()
        {
            ulong handler = Elements()
                .SkipWhile(element => element.Attribute("class") != "control-checkbox ai-import-choice")
                .First(element => element.Name == "input")
                .Handlers["onchange"];
            return Dispatcher.InvokeAsync(() => DispatchEventAsync(handler, null, new ChangeEventArgs { Value = true }));
        }

        /// <summary>Ticks or unticks <paramref name="panel"/> in the ☰ menu.</summary>
        internal Task TogglePanelAsync(string panel)
        {
            ulong handler = Elements()
                .SkipWhile(element => element.Attribute("id") != "panel-menu")
                .SkipWhile(element => element.Name != "label" || element.Text.Trim() != panel)
                .First(element => element.Name == "input")
                .Handlers["onchange"];
            return Dispatcher.InvokeAsync(() => DispatchEventAsync(handler, null, new ChangeEventArgs()));
        }

        internal Task HideScoresPanelAsync()
        {
            ulong onClick = Elements().Single(element => element.Attribute("aria-label") == "Hide Scores").Handlers["onclick"];
            return Dispatcher.InvokeAsync(() => DispatchEventAsync(onClick, null, new MouseEventArgs()));
        }

        /// <summary>Raises <paramref name="eventName"/> on the one element that handles it, as the browser would.</summary>
        internal Task RaiseAsync(string eventName, EventArgs eventArgs)
        {
            ulong handler = Elements().Single(element => element.Handlers.ContainsKey(eventName)).Handlers[eventName];
            return Dispatcher.InvokeAsync(() => DispatchEventAsync(handler, null, eventArgs));
        }

        /// <summary>Answers the confirmation <paramref name="module"/> opened, as its Keep or Forget button would.</summary>
        internal Task AnswerAsync(ConfirmDialogModule module, bool isConfirmed) =>
            Dispatcher.InvokeAsync(() => module.OpenedBy!.Value.HandleClosed(isConfirmed));

        /// <summary>Answers the page's own confirmation.</summary>
        internal Task AnswerAsync(bool isConfirmed) => Dispatcher.InvokeAsync(() =>
            Components(rootComponentId).OfType<ConfirmDialog>().Single(dialog => dialog.Id == "confirm-dialog").HandleClosed(isConfirmed));

        /// <summary>Every element on the page now, in document order, those of child components included.</summary>
        internal IReadOnlyList<RenderedElement> Elements()
        {
            var elements = new List<RenderedElement>();
            Collect(rootComponentId, elements);
            return elements;
        }

        protected override void HandleException(Exception exception) => ExceptionDispatchInfo.Throw(exception);

        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;

        // The components inside a component, those of child components included.
        private IEnumerable<IComponent> Components(int componentId)
        {
            ArrayRange<RenderTreeFrame> frames = GetCurrentRenderTreeFrames(componentId);
            return frames.Array.Take(frames.Count)
                .Where(frame => frame.FrameType == RenderTreeFrameType.Component)
                .SelectMany(frame => Components(frame.ComponentId).Prepend(frame.Component));
        }

        private void Collect(int componentId, List<RenderedElement> elements)
        {
            ArrayRange<RenderTreeFrame> frames = GetCurrentRenderTreeFrames(componentId);
            for (int index = 0; index < frames.Count; index++)
            {
                RenderTreeFrame frame = frames.Array[index];
                if (frame.FrameType == RenderTreeFrameType.Element)
                {
                    elements.Add(Describe(frames.Array, index));
                }
                else if (frame.FrameType == RenderTreeFrameType.Component)
                {
                    Collect(frame.ComponentId, elements);
                }
            }
        }

        // An element's attribute frames come straight after it, then its reference capture; the rest holds its content.
        private static RenderedElement Describe(RenderTreeFrame[] frames, int index)
        {
            var attributes = new Dictionary<string, object?>();
            var handlers = new Dictionary<string, ulong>();
            var text = new StringBuilder();
            int end = index + frames[index].ElementSubtreeLength;
            int child = index + 1;
            for (; child < end && frames[child].FrameType == RenderTreeFrameType.Attribute; child++)
            {
                RenderTreeFrame attribute = frames[child];
                if (attribute.AttributeEventHandlerId != 0)
                {
                    handlers[attribute.AttributeName] = attribute.AttributeEventHandlerId;
                }
                else
                {
                    attributes[attribute.AttributeName] = attribute.AttributeValue;
                }
            }

            string? referenceId = child < end && frames[child].FrameType == RenderTreeFrameType.ElementReferenceCapture
                ? frames[child].ElementReferenceCaptureId
                : null;
            for (; child < end; child++)
            {
                text.Append(frames[child].FrameType switch
                {
                    RenderTreeFrameType.Text => frames[child].TextContent,
                    RenderTreeFrameType.Markup => frames[child].MarkupContent,
                    _ => null,
                });
            }

            return new RenderedElement(frames[index].ElementName, attributes, handlers, text.ToString(), referenceId);
        }
    }
#pragma warning restore BL0006

    /// <summary>
    /// The browser under a clicked component: local storage answered synchronously, the confirmation's module, and the
    /// elements components asked to focus.
    /// </summary>
    private sealed class BrowserRuntime : IJSInProcessRuntime
    {
        internal Dictionary<string, string> Items { get; } = [];

        internal List<ElementReference> Focused { get; } = [];

        internal ConfirmDialogModule ConfirmDialog { get; } = new();

        public TResult Invoke<TResult>(string identifier, params object?[]? args)
        {
            string key = (string)args![0]!;
            switch (identifier)
            {
                case "localStorage.getItem":
                    return (TResult)(object?)Items.GetValueOrDefault(key)!;
                case "localStorage.setItem":
                    Items[key] = (string)args[1]!;
                    return default!;
                case "localStorage.removeItem":
                    Items.Remove(key);
                    return default!;
                default:
                    throw new InvalidOperationException($"Unexpected browser call {identifier}.");
            }
        }

        // Besides focusing, only InputFile's own set-up call comes here, and it needs no page.
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            if (identifier == FocusFunction)
            {
                Focused.Add((ElementReference)args![0]!);
            }

            return ValueTask.FromResult(default(TValue)!);
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            identifier == "import" && args is ["./js/confirm-dialog.js"] ? ValueTask.FromResult((TValue)(object)ConfirmDialog)
            : identifier == "import" && args is ["./js/import-line.js"] ? ValueTask.FromResult((TValue)(object)new ImportLineModule())
            : throw new InvalidOperationException($"Unexpected browser call {identifier}.");
    }

    /// <summary>import-line.js, on a page that never closes.</summary>
    private sealed class ImportLineModule : IJSObjectReference
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => ValueTask.FromResult(default(TValue)!);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            ValueTask.FromResult(default(TValue)!);

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    /// <summary>A chosen file. Its bytes do not matter: the server's answer is fixed.</summary>
    private sealed class FileStub(string name, long size = 1) : IBrowserFile
    {
        public string Name => name;

        public DateTimeOffset LastModified => DateTimeOffset.UnixEpoch;

        public long Size => size;

        public string ContentType => string.Empty;

        internal Stream Content { get; init; } = new MemoryStream(new byte[size]);

        public Stream OpenReadStream(long maxAllowedSize = 512000, CancellationToken cancellationToken = default) => Content;
    }

    /// <summary>confirm-dialog.js: remembers which dialog it opened, so a test can answer it as the learner would.</summary>
    private sealed class ConfirmDialogModule : IJSObjectReference
    {
        internal DotNetObjectReference<ConfirmDialog>? OpenedBy { get; private set; }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new InvalidOperationException("ConfirmDialog passes a cancellation token to its module.");

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            if (identifier == "open")
            {
                OpenedBy = (DotNetObjectReference<ConfirmDialog>)args![1]!;
            }

            return ValueTask.FromResult(default(TValue)!);
        }
    }
}
