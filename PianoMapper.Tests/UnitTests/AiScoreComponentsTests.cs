using System.Net;
using System.Net.Http.Json;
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
    [Fact]
    public async Task ScoreFilePicker_ServerOffersAiReview_RequiresExplicitAvailabilityCheck()
    {
        await using var services = CreateServices(new SavedScorePage([], 0), HttpStatusCode.OK, isAiReviewAvailable: true);
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<ScoreFilePicker>()).ToHtmlString());

        Assert.Contains("Check online AI review availability", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Improve image and PDF imports with AI", html, StringComparison.Ordinal);
        Assert.DoesNotContain("ai-score-note", html, StringComparison.Ordinal);
        Assert.DoesNotContain("external provider", html, StringComparison.Ordinal);
        Assert.DoesNotContain("checked", html, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task ScoreFilePicker_NoAiReviewOrNoServer_HidesTheOption(HttpStatusCode capabilityStatus)
    {
        await using var services = CreateServices(new SavedScorePage([], 0), capabilityStatus, isAiReviewAvailable: false);
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<ScoreFilePicker>()).ToHtmlString());

        Assert.DoesNotContain("Improve image and PDF imports with AI", html, StringComparison.Ordinal);
        Assert.DoesNotContain("external provider", html, StringComparison.Ordinal);
        Assert.Contains("Load score (MusicXML, JPG, PNG, PDF - maximum 10 MiB)", html, StringComparison.Ordinal);
        Assert.Contains(".pdf", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ScoreFilePicker_Rendered_HasNoSupportedFilesDisclosure()
    {
        await using var services = CreateServices(new SavedScorePage([], 0), HttpStatusCode.OK, isAiReviewAvailable: true);
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<ScoreFilePicker>()).ToHtmlString());

        Assert.DoesNotContain("<details", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Supported score files", html, StringComparison.Ordinal);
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
        await using var services = CreateServices(scores);
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<SavedScoreLibrary>()).ToHtmlString());

        Assert.DoesNotContain(SavedScoreApiRoutes.Source(withSource), html, StringComparison.Ordinal);
        Assert.DoesNotContain(SavedScoreApiRoutes.Export(withSource), html, StringComparison.Ordinal);
        Assert.DoesNotContain(SavedScoreApiRoutes.Export(withoutSource), html, StringComparison.Ordinal);
        Assert.DoesNotContain(SavedScoreApiRoutes.Source(withoutSource), html, StringComparison.Ordinal);
        Assert.Contains("Download source MusicXML for Original", html, StringComparison.Ordinal);
        Assert.Contains("Download MusicXML for Older score", html, StringComparison.Ordinal);
        Assert.True(
            html.IndexOf("Rename Older score", StringComparison.Ordinal) is var rename and > 0 &&
            rename < html.IndexOf("Delete Older score", StringComparison.Ordinal));
    }

    private static ServiceProvider CreateServices(
        SavedScorePage page, HttpStatusCode capabilityStatus = HttpStatusCode.NotFound, bool isAiReviewAvailable = false)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var client = new HttpClient(new PageHandler(page, capabilityStatus, isAiReviewAvailable)) { BaseAddress = new Uri("https://localhost/") };
        services.AddSingleton(new ScoreFileImporter(client));
        services.AddSingleton<ISavedScoreStore>(new ScoreStoreStub(new SavedScoreClient(client)));
        services.AddSingleton<IJSRuntime, NoopJsRuntime>();
        return services.BuildServiceProvider();
    }

    private sealed class PageHandler(SavedScorePage page, HttpStatusCode capabilityStatus, bool isAiReviewAvailable) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(request.RequestUri!.AbsolutePath == "/" + ScoreImageApi.CapabilitiesRoute
                ? new HttpResponseMessage(capabilityStatus)
                {
                    Content = JsonContent.Create(new ScoreImageCapabilities(isAiReviewAvailable)),
                }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(page) });
    }

    private sealed class NoopJsRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");
    }
}
