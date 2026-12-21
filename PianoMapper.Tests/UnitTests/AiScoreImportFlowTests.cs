using System.Net;
using System.Net.Http.Json;
using PianoMapper.Scores;
using PianoMapper.Tests.IntegrationTests;
using PianoMapper.Web.Importing;
using PianoMapper.Web.Scores;

namespace PianoMapper.Tests.UnitTests;

public sealed class AiScoreImportFlowTests
{
    private static readonly byte[] Image = [137, 80, 78, 71];
    private static readonly byte[] Original = Fixture("clean-audiveris.mxl");
    private static readonly byte[] Improved = Fixture("dense-audiveris.mxl");

    [Theory]
    [InlineData(true, true, "photo.png", true)]
    [InlineData(true, true, "photo.JPG", true)]
    [InlineData(true, true, "score.pdf", true)]
    [InlineData(true, false, "score.pdf", false)]
    [InlineData(false, true, "score.pdf", false)]
    [InlineData(true, true, "lesson.musicxml", false)]
    [InlineData(true, true, "lesson.mxl", false)]
    [InlineData(true, false, "photo.png", false)]
    [InlineData(false, true, "photo.png", false)]
    public async Task Handles_FileAndChoice_SendsOnlyRequestedImagesWhenTheServerReviews(
        bool isAvailable, bool isRequested, string sourceName, bool expected)
    {
        var server = new ServerFake { IsAiReviewAvailable = isAvailable };
        var flow = await CreateFlowAsync(server);

        flow.IsRequested = isRequested;

        Assert.Equal(isAvailable, flow.IsAvailable);
        Assert.Equal(expected, flow.Handles(sourceName));
    }

    [Fact]
    public async Task ImportAsync_Improved_OpensTheImprovedVersionAndOffersTheOriginal()
    {
        Guid originalId = Guid.NewGuid();
        Guid improvedId = Guid.NewGuid();
        var server = new ServerFake();
        server.Imports.Enqueue(() => Result(ScoreImageAiStatus.Improved, originalId, improvedId));
        var flow = await CreateFlowAsync(server);

        var outcome = await flow.ImportAsync(Image, "photo.png");

        Assert.False(outcome.HasFailed);
        Assert.Equal(improvedId, outcome.Selection?.SavedScoreId);
        Assert.Equal(8, outcome.Selection?.Score.Measures.Count);
        Assert.Equal(originalId, flow.OriginalScoreId);
        Assert.False(flow.CanRetry);
        Assert.StartsWith("AI changes: One fingering corrected.", outcome.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ImportAsync_PdfFailure_OffersRetryWithoutAlternateRecognizer()
    {
        var server = new ServerFake();
        server.Imports.Enqueue(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        server.Imports.Enqueue(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var flow = await CreateFlowAsync(server);
        var first = await flow.ImportAsync(Image, "score.pdf");
        var retry = await flow.RetryAsync();
        Assert.True(first.HasFailed);
        Assert.DoesNotContain("alternate recognizer", first.Status, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("PDF", retry.Status, StringComparison.Ordinal);
        Assert.True(flow.CanRetry);
    }

    [Fact]
    public async Task ImportAsync_PartiallyImproved_OpensTheImprovedVersionListsTheManualFixesAndOffersTheOriginal()
    {
        Guid originalId = Guid.NewGuid();
        Guid improvedId = Guid.NewGuid();
        string[] fixes = ["Part P1, measure 1, event 4: Remove the slur.", "Part P1, measure 3: Remove the accent."];
        var server = new ServerFake();
        server.Imports.Enqueue(() => Result(ScoreImageAiStatus.PartiallyImproved, originalId, improvedId, fixes));
        var flow = await CreateFlowAsync(server);

        var outcome = await flow.ImportAsync(Image, "photo.png");

        Assert.False(outcome.HasFailed);
        Assert.Equal(improvedId, outcome.Selection?.SavedScoreId);
        Assert.Equal(originalId, flow.OriginalScoreId);
        Assert.Equal(fixes, outcome.ManualFixes);
    }

    [Fact]
    public async Task ImportAsync_OnlyChangesTheAiCannotMake_OpensTheOriginalAndListsTheManualFixes()
    {
        Guid originalId = Guid.NewGuid();
        string[] fixes = ["Part P1, measure 1: Remove the false triplet."];
        var server = new ServerFake();
        server.Imports.Enqueue(() => Result(ScoreImageAiStatus.ImprovementFailed, originalId, null, fixes));
        var flow = await CreateFlowAsync(server);

        var outcome = await flow.ImportAsync(Image, "photo.png");

        Assert.Equal(originalId, outcome.Selection?.SavedScoreId);
        Assert.Null(flow.OriginalScoreId);
        Assert.Equal(fixes, outcome.ManualFixes);
    }

    [Fact]
    public async Task OpenOriginalAsync_AfterAnImprovedImport_LoadsTheSavedOriginal()
    {
        Guid originalId = Guid.NewGuid();
        var server = new ServerFake();
        server.Imports.Enqueue(() => Result(ScoreImageAiStatus.Improved, originalId, Guid.NewGuid()));
        var flow = await CreateFlowAsync(server);
        await flow.ImportAsync(Image, "photo.png");

        var selection = await flow.OpenOriginalAsync();

        Assert.Equal(originalId, selection.SavedScoreId);
        Assert.Equal(4, selection.Score.Measures.Count);
    }

    [Theory]
    [InlineData(ScoreImageAiStatus.NoChanges)]
    [InlineData(ScoreImageAiStatus.ImprovementFailed)]
    public async Task ImportAsync_OriginalOnly_OpensTheOriginalWithoutOfferingItAgain(ScoreImageAiStatus status)
    {
        Guid originalId = Guid.NewGuid();
        var server = new ServerFake();
        server.Imports.Enqueue(() => Result(status, originalId, null));
        var flow = await CreateFlowAsync(server);

        var outcome = await flow.ImportAsync(Image, "photo.png");

        Assert.Equal(originalId, outcome.Selection?.SavedScoreId);
        Assert.Equal(4, outcome.Selection?.Score.Measures.Count);
        Assert.Null(flow.OriginalScoreId);
        Assert.False(flow.CanRetry);
        await Assert.ThrowsAsync<InvalidOperationException>(() => flow.OpenOriginalAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ImportAsync_AnyResult_ClearsTheOptInForTheNextImage(bool succeeds)
    {
        var server = new ServerFake();
        server.Imports.Enqueue(() => succeeds
            ? Result(ScoreImageAiStatus.Improved, Guid.NewGuid(), Guid.NewGuid())
            : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var flow = await CreateFlowAsync(server);
        flow.IsRequested = true;

        await flow.ImportAsync(Image, "photo.png");

        Assert.False(flow.IsRequested);
        Assert.False(flow.Handles("next.png"));
    }

    [Fact]
    public async Task RetryAsync_AfterAnUnconfirmedSave_ReusesTheImportIdUntilItIsSaved()
    {
        Guid originalId = Guid.NewGuid();
        Guid improvedId = Guid.NewGuid();
        var server = new ServerFake();
        server.Imports.Enqueue(() => Result(ScoreImageAiStatus.PersistenceFailed, null, null));
        server.Imports.Enqueue(() => Result(ScoreImageAiStatus.Improved, originalId, improvedId));
        var flow = await CreateFlowAsync(server);

        var first = await flow.ImportAsync(Image, "photo.png");
        Assert.True(flow.CanRetry);
        Assert.Null(first.Selection?.SavedScoreId);
        Assert.Equal(4, first.Selection?.Score.Measures.Count);
        var retry = await flow.RetryAsync();

        Assert.Equal(2, server.ImportIds.Count);
        Assert.Equal(server.ImportIds[0], server.ImportIds[1]);
        Assert.Equal(improvedId, retry.Selection?.SavedScoreId);
        Assert.Equal(originalId, flow.OriginalScoreId);
        Assert.False(flow.CanRetry);
    }

    [Fact]
    public async Task RetryAsync_AfterTheRequestFailed_ReusesTheImportIdAndKeepsTheRetry()
    {
        var server = new ServerFake();
        server.Imports.Enqueue(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        server.Imports.Enqueue(() => throw new HttpRequestException("The connection was lost."));
        var flow = await CreateFlowAsync(server);

        var first = await flow.ImportAsync(Image, "photo.png");
        var retry = await flow.RetryAsync();

        Assert.True(first.HasFailed);
        Assert.Null(first.Selection);
        Assert.True(retry.HasFailed);
        Assert.Contains("retry", retry.Status, StringComparison.OrdinalIgnoreCase);
        Assert.True(flow.CanRetry);
        Assert.Equal(server.ImportIds[0], server.ImportIds[1]);
    }

    [Fact]
    public async Task ImportAsync_NewImage_UsesANewImportIdAndForgetsTheLastOne()
    {
        var server = new ServerFake();
        server.Imports.Enqueue(() => Result(ScoreImageAiStatus.PersistenceFailed, null, null));
        server.Imports.Enqueue(() => Result(ScoreImageAiStatus.Improved, Guid.NewGuid(), Guid.NewGuid()));
        var flow = await CreateFlowAsync(server);

        await flow.ImportAsync(Image, "first.png");
        await flow.ImportAsync(Image, "second.png");

        Assert.NotEqual(server.ImportIds[0], server.ImportIds[1]);
        Assert.False(flow.CanRetry);
    }

    [Fact]
    public async Task Reset_AfterAnImport_ForgetsTheOriginalAndTheRetry()
    {
        var server = new ServerFake();
        server.Imports.Enqueue(() => Result(ScoreImageAiStatus.Improved, Guid.NewGuid(), Guid.NewGuid()));
        var flow = await CreateFlowAsync(server);
        await flow.ImportAsync(Image, "photo.png");

        flow.Reset();

        Assert.Null(flow.OriginalScoreId);
        Assert.False(flow.CanRetry);
    }

    [Fact]
    public async Task RetryAsync_LocalPairSaveFailed_ReusesReceivedVersionsWithoutAnotherServerRequest()
    {
        Guid originalId = Guid.NewGuid();
        Guid improvedId = Guid.NewGuid();
        var server = new ServerFake();
        const string warning = "measure 7 may be misread";
        server.Imports.Enqueue(() => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new ScoreImageAiResult(ScoreImageAiStatus.Improved, Original, Improved,
                originalId, improvedId, "One fingering corrected.", []) { ImportWarnings = [warning] }),
        });
        using var client = new HttpClient(server) { BaseAddress = new Uri("https://localhost/") };
        var storage = new ScoreStoreStub(new SavedScoreClient(client)) { FailImportSave = true };
        var flow = new AiScoreImportFlow(new ScoreFileImporter(client), storage);
        var first = await flow.ImportAsync(Image, "photo.png");
        Assert.True(flow.HasReceivedResult);
        Assert.True(flow.CanRetry);
        Assert.Null(first.Selection?.SavedScoreId);
        Assert.Equal(improvedId, first.Selection?.ReceivedIdentity?.ScoreId);
        Assert.Equal(Improved, first.Selection?.Source);
        Assert.Contains(warning, first.Status, StringComparison.Ordinal);

        storage.FailImportSave = false;
        var retry = await flow.RetryAsync();
        Assert.Equal(improvedId, retry.Selection?.SavedScoreId);
        Assert.Contains(warning, retry.Status, StringComparison.Ordinal);
        Assert.Equal(originalId, flow.OriginalScoreId);
        Assert.Single(server.ImportIds);
        Assert.False(flow.CanRetry);
    }

    private static async Task<AiScoreImportFlow> CreateFlowAsync(ServerFake server)
    {
        var client = new HttpClient(server) { BaseAddress = new Uri("https://localhost/") };
        var flow = new AiScoreImportFlow(new ScoreFileImporter(client), new ScoreStoreStub(new SavedScoreClient(client)));
        await flow.LoadAvailabilityAsync();
        return flow;
    }

    private static HttpResponseMessage Result(
        ScoreImageAiStatus status, Guid? originalId, Guid? improvedId, IReadOnlyList<string>? manualFixes = null) =>
        new(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new ScoreImageAiResult(status, Original, improvedId is null ? null : Improved,
                originalId, improvedId, "One fingering corrected.", manualFixes ?? [])),
        };

    private static byte[] Fixture(string name) => File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", name));

    /// <summary>The hosted server's capability, AI import and saved-score routes.</summary>
    private sealed class ServerFake : HttpMessageHandler
    {
        internal bool IsAiReviewAvailable { get; init; } = true;

        internal Queue<Func<HttpResponseMessage>> Imports { get; } = new();

        internal List<string> ImportIds { get; } = [];

        internal Dictionary<Guid, SavedScoreDetails> Saved { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            if (path == "/" + ScoreImageApi.CapabilitiesRoute)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new ScoreImageCapabilities(IsAiReviewAvailable)),
                });
            }

            if (path == "/" + ScoreImageApi.AiConversionRoute)
            {
                ImportIds.Add(request.Headers.GetValues(ScoreImageApi.ImportIdHeader).Single());
                return Task.FromResult(Imports.Dequeue()());
            }

            if (path.StartsWith(SavedScoreApiRoutes.Collection + "/", StringComparison.Ordinal) &&
                Guid.TryParse(path[(SavedScoreApiRoutes.Collection.Length + 1)..], out Guid id))
            {
                return Task.FromResult(Saved.TryGetValue(id, out var details)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(details) }
                    : new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            throw new InvalidOperationException($"Unexpected request to {path}.");
        }
    }
}
