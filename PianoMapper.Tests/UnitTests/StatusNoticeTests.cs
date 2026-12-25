using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.HtmlRendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class StatusNoticeTests
{
    private const string Message = "Select Enable audio to start audio.";
    private static readonly TimeSpan almost = StatusNotice.Duration - TimeSpan.FromMilliseconds(1);

    [Fact]
    public async Task StatusNotice_EmptyOrClearedMessage_KeepsOnlyTheLiveRegion()
    {
        await using var page = await NoticePage.OpenAsync(string.Empty);
        await AssertClosedAsync(page);

        await page.SetAsync(Message);
        Assert.Contains(Message, await page.GetHtmlAsync(), StringComparison.Ordinal);

        await page.SetAsync(string.Empty);
        await AssertClosedAsync(page);
        await page.SetAsync(Message);
        Assert.Contains(Message, await page.GetHtmlAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task StatusNotice_NewMessage_ShowsItWithACloseButtonForTenSeconds()
    {
        await using var page = await NoticePage.OpenAsync(Message);

        Assert.Equal(TimeSpan.FromSeconds(10), StatusNotice.Duration);
        Assert.Contains(Message, await page.GetHtmlAsync(), StringComparison.Ordinal);
        Assert.Contains("aria-label=\"Close message\"", await page.GetHtmlAsync(), StringComparison.Ordinal);

        page.Time.Advance(almost);
        Assert.Contains(Message, await page.GetHtmlAsync(), StringComparison.Ordinal);

        page.Time.Advance(TimeSpan.FromMilliseconds(1));
        await AssertClosedAsync(page);
    }

    [Fact]
    public async Task StatusNotice_WarningThenInformation_ChangesTheNoticeStyle()
    {
        await using var page = await NoticePage.OpenAsync(Message);
        await page.SetAsync("MIDI piano disconnected.", isWarning: true);
        Assert.Contains("class=\"status-chip status-chip-warning\"", await page.GetHtmlAsync(), StringComparison.Ordinal);

        await page.SetAsync(Message);
        string html = await page.GetHtmlAsync();
        Assert.Contains("class=\"status-chip\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("status-chip-warning", html, StringComparison.Ordinal);
        Assert.Contains("role=\"status\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StatusNotice_NextMessage_StartsTheTenSecondsAgain()
    {
        await using var page = await NoticePage.OpenAsync(Message);
        page.Time.Advance(almost);

        await page.SetAsync("Audio is ready.");
        page.Time.Advance(almost);

        Assert.Contains("Audio is ready.", await page.GetHtmlAsync(), StringComparison.Ordinal);
        page.Time.Advance(TimeSpan.FromMilliseconds(1));
        await AssertClosedAsync(page);
    }

    [Fact]
    public async Task StatusNotice_Closed_HidesTheMessageUntilTheNextOneEvenWithTheSameText()
    {
        await using var page = await NoticePage.OpenAsync(Message);

        await page.CloseAsync();
        await AssertClosedAsync(page);

        await page.RenderAsync();
        await AssertClosedAsync(page);

        await page.SetAsync(Message);
        Assert.Contains(Message, await page.GetHtmlAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task StatusNotice_PageWithoutFocus_KeepsTheMessageUntilTheLearnerIsBack()
    {
        await using var page = await NoticePage.OpenAsync(Message);
        page.Focus.HasFocus = false;

        page.Time.Advance(StatusNotice.Duration);
        Assert.Contains(Message, await page.GetHtmlAsync(), StringComparison.Ordinal);

        page.Focus.HasFocus = true;
        page.Time.Advance(StatusNotice.Duration);
        await AssertClosedAsync(page);
    }

    private static async Task AssertClosedAsync(NoticePage page)
    {
        string html = await page.GetHtmlAsync();
        Assert.DoesNotContain(Message, html, StringComparison.Ordinal);
        Assert.DoesNotContain("class=\"status-chip\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<button", html, StringComparison.Ordinal);
        // The live region stays, so a screen reader announces the next message.
        Assert.Contains("role=\"status\"", html, StringComparison.Ordinal);
    }

    /// <summary>A page that shows one notice, as the piano page does, on a clock the test moves.</summary>
    private sealed class NoticePage : IAsyncDisposable
    {
        private readonly ServiceProvider services;
        private readonly HtmlRenderer renderer;
        private NoticeHost host = null!;
        private HtmlRootComponent root;

        private NoticePage()
        {
            services = new ServiceCollection()
                .AddLogging()
                .AddSingleton<TimeProvider>(Time)
                .AddSingleton<IJSRuntime>(Focus)
                .BuildServiceProvider();
            renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        }

        public FakeTimeProvider Time { get; } = new();

        public FocusRuntime Focus { get; } = new();

        public static async Task<NoticePage> OpenAsync(string message)
        {
            var page = new NoticePage();
            page.root = await page.renderer.Dispatcher.InvokeAsync(() =>
                page.renderer.RenderComponentAsync<NoticeHost>(ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    [nameof(NoticeHost.Created)] = (Action<NoticeHost>)(created => page.host = created),
                })));
            await page.SetAsync(message);
            return page;
        }

        public Task SetAsync(string message, bool isWarning = false) => renderer.Dispatcher.InvokeAsync(() => host.Set(message, isWarning));

        public Task RenderAsync() => renderer.Dispatcher.InvokeAsync(host.Render);

        // As a click on the button does: the notice renders after its own handler.
        public Task CloseAsync() => renderer.Dispatcher.InvokeAsync(() =>
            EventCallback.Factory.Create(host.Notice!, host.Notice!.Close).InvokeAsync());

        public Task<string> GetHtmlAsync() => renderer.Dispatcher.InvokeAsync(() => root.ToHtmlString());

        public async ValueTask DisposeAsync()
        {
            await renderer.DisposeAsync();
            await services.DisposeAsync();
        }
    }

    private sealed class NoticeHost : ComponentBase
    {
        private string message = string.Empty;
        private int version;
        private bool isWarning;

        [Parameter]
        public Action<NoticeHost>? Created { get; set; }

        public StatusNotice? Notice { get; private set; }

        public void Set(string text, bool warning)
        {
            message = text;
            isWarning = warning;
            version++;
            StateHasChanged();
        }

        public void Render() => StateHasChanged();

        protected override void OnInitialized() => Created?.Invoke(this);

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<StatusNotice>(0);
            builder.AddComponentParameter(1, nameof(StatusNotice.Message), message);
            builder.AddComponentParameter(2, nameof(StatusNotice.Version), version);
            builder.AddComponentParameter(3, nameof(StatusNotice.IsWarning), isWarning);
            builder.AddComponentReferenceCapture(4, notice => Notice = (StatusNotice)notice);
            builder.CloseComponent();
        }
    }

    private sealed class FocusRuntime : IJSRuntime
    {
        public bool HasFocus { get; set; } = true;

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            Assert.Equal("document.hasFocus", identifier);
            return ValueTask.FromResult((TValue)(object)HasFocus);
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            throw new NotSupportedException("The notice asks for the focus without a cancellation token.");
    }
}
