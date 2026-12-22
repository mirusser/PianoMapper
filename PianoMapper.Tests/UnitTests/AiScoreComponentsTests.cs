using System.Net;
using System.Net.Http.Json;
using System.Runtime.ExceptionServices;
using System.Text;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.RenderTree;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using PianoMapper.Scores;
using PianoMapper.Web.Components;
using PianoMapper.Web.Importing;
using PianoMapper.Web.Scores;

namespace PianoMapper.Tests.UnitTests;

public sealed class AiScoreComponentsTests
{
    private const string SealedKey = "CfDJ8-sealed-key";

    [Fact]
    public async Task ScoreFilePicker_NoKeySaved_ShowsTheAiChoiceAndAKeyFieldWithoutAskingTheServer()
    {
        var handler = new PageHandler(new SavedScorePage([], 0));
        await using var services = CreateServices(handler);
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<ScoreFilePicker>()).ToHtmlString());

        Assert.Contains("Improve image and PDF imports with AI", html, StringComparison.Ordinal);
        Assert.Contains("OpenRouter key", html, StringComparison.Ordinal);
        Assert.Contains("Sends pages and recognized music to OpenRouter and uses your credit.", html);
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
            (await renderer.RenderComponentAsync<ScoreFilePicker>()).ToHtmlString());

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

        await renderer.RenderAsync<ScoreFilePicker>();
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

        await renderer.RenderAsync<ScoreFilePicker>();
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

        await renderer.RenderAsync<ScoreFilePicker>();
        Task forgetting = renderer.ClickAsync("Forget");
        await renderer.AnswerAsync(browser.ConfirmDialog, isConfirmed: true);
        await forgetting;
        Assert.Contains(renderer.Elements(), e => e.Text == "Forget");
        Assert.Contains(renderer.Elements(), e => e.Attribute("role") == "alert" && e.Text.Contains("could not confirm", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task EnterKeyAsync(InteractiveRenderer renderer)
    {
        await renderer.RenderAsync<ScoreFilePicker>();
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
        RenderedElement keyField = Assert.Single(page, element => element.Name == "input" && element.Attribute("type") == "password");
        Assert.DoesNotContain(page, element => element.Name == "button" && element.Text == "Forget");
        Assert.Equal(keyField.ReferenceId, Assert.Single(browser.Focused).Id);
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
            (await renderer.RenderComponentAsync<ScoreFilePicker>()).ToHtmlString());

        Assert.DoesNotContain("<details", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Supported score files", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ScoreFilePicker_Rendered_LoadsAFileThroughOneDropZoneAroundTheFileInput()
    {
        await using var services = CreateServices(new PageHandler(new SavedScorePage([], 0)));
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<ScoreFilePicker>()).ToHtmlString());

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
        Assert.Contains("Drop a score here, or click to choose one", zone, StringComparison.Ordinal);
        Assert.Contains("Tap to choose a score", zone, StringComparison.Ordinal);
        Assert.Contains(
            "MusicXML, JPG, PNG or PDF, up to 10 MiB. MusicXML works offline; images and PDFs need the server.",
            zone,
            StringComparison.Ordinal);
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
        await renderer.RenderAsync<ScoreFilePicker>();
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
        await renderer.RenderAsync<ScoreFilePicker>();

        await renderer.RaiseAsync("ondragenter", new DragEventArgs { DataTransfer = new DataTransfer { Types = ["text/plain"] } });

        Assert.False(IsDropZoneLit(renderer));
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

    private static ServiceProvider CreateServices(PageHandler handler, IJSRuntime? jsRuntime = null, string scheme = "https")
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var client = new HttpClient(handler) { BaseAddress = new Uri($"{scheme}://localhost/") };
        services.AddSingleton(new ScoreFileImporter(client));
        services.AddSingleton<ISavedScoreStore>(new ScoreStoreStub(handler.Page));
        services.AddSingleton(jsRuntime ?? new NoopJsRuntime());
        return services.BuildServiceProvider();
    }

    /// <summary>The saved scores the library lists, and a server that records every request it gets.</summary>
    private sealed class PageHandler(SavedScorePage page) : HttpMessageHandler
    {
        internal SavedScorePage Page { get; } = page;

        internal bool RejectKey { get; init; }
        internal bool Remembered { get; init; }
        internal bool FailForget { get; init; }
        internal ScoreImageAiKeyRequest? Submission { get; private set; }
        internal string? Forgotten { get; private set; }

        internal List<string> Paths { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);
            switch (request.RequestUri.AbsolutePath)
            {
                case "/" + ScoreImageApi.RestoreAiKeyRoute:
                    Assert.Equal("restore", request.Headers.GetValues(ScoreImageApi.AiKeyHeader).Single());
                    return Remembered
                        ? new HttpResponseMessage(HttpStatusCode.OK)
                        {
                            Content = JsonContent.Create(new ScoreImageAiKey(SealedKey, null) { Remembered = true }),
                        }
                        : new HttpResponseMessage(HttpStatusCode.NoContent);
                case "/" + ScoreImageApi.ForgetAiKeyRoute:
                    Forgotten = request.Headers.GetValues(ScoreImageApi.AiKeyHeader).Single();
                    return new HttpResponseMessage(FailForget ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.NoContent);
                case "/" + ScoreImageApi.AiKeyRoute:
                    Submission = await request.Content!.ReadFromJsonAsync<ScoreImageAiKeyRequest>(cancellationToken);
                    return new HttpResponseMessage(RejectKey ? HttpStatusCode.BadRequest : HttpStatusCode.OK)
                    {
                        Content = JsonContent.Create(new ScoreImageAiKey(SealedKey, 4.25m) { Remembered = Submission!.Remember }),
                    };
                default:
                    return new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(Page) };
            }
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

        internal Task<TComponent> RenderAsync<TComponent>() where TComponent : IComponent =>
            Dispatcher.InvokeAsync(async () =>
            {
                var component = (TComponent)InstantiateComponent(typeof(TComponent));
                rootComponentId = AssignRootComponentId(component);
                await RenderRootComponentAsync(rootComponentId);
                return component;
            });

        /// <summary>Clicks the button that reads <paramref name="text"/>; the task ends when its handler does.</summary>
        internal Task ClickAsync(string text)
        {
            ulong onClick = Elements().Single(element => element.Name == "button" && element.Text == text).Handlers["onclick"];
            return Dispatcher.InvokeAsync(() => DispatchEventAsync(onClick, null, new MouseEventArgs()));
        }

        internal Task RememberAsync()
        {
            ulong handler = Elements().Single(e => e.Attribute("id") == "remember-openrouter").Handlers["onchange"];
            return Dispatcher.InvokeAsync(() => DispatchEventAsync(handler, null, new ChangeEventArgs { Value = true }));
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

        /// <summary>Every element on the page now, in document order, those of child components included.</summary>
        internal IReadOnlyList<RenderedElement> Elements()
        {
            var elements = new List<RenderedElement>();
            Collect(rootComponentId, elements);
            return elements;
        }

        protected override void HandleException(Exception exception) => ExceptionDispatchInfo.Throw(exception);

        protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;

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
        private const string FocusFunction = "Blazor._internal.domWrapper.focus";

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
            identifier == "import" && args is ["./js/confirm-dialog.js"]
                ? ValueTask.FromResult((TValue)(object)ConfirmDialog)
                : throw new InvalidOperationException($"Unexpected browser call {identifier}.");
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
