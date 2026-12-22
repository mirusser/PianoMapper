using System.Net;
using System.Net.Http.Json;
using PianoMapper.Scores;
using PianoMapper.Tests.IntegrationTests;
using PianoMapper.Web.Importing;
using PianoMapper.Web.Scores;

namespace PianoMapper.Tests.UnitTests;

public sealed class AiScoreImportFlowTests
{
    private const string SealedKey = "CfDJ8-sealed-key";

    private static readonly byte[] Image = [137, 80, 78, 71];
    private static readonly byte[] Original = Fixture("clean-audiveris.mxl");
    private static readonly byte[] Improved = Fixture("dense-audiveris.mxl");

    [Theory]
    [InlineData(true, "photo.png", true)]
    [InlineData(true, "photo.JPG", true)]
    [InlineData(true, "score.pdf", true)]
    [InlineData(false, "score.pdf", false)]
    [InlineData(true, "lesson.musicxml", false)]
    [InlineData(true, "lesson.mxl", false)]
    [InlineData(false, "photo.png", false)]
    public void Handles_FileAndChoice_SendsOnlyRequestedImagesAndPdfsWithoutAskingTheServerFirst(
        bool isRequested, string sourceName, bool expected)
    {
        var server = new ServerFake();
        var flow = CreateFlow(server);

        flow.IsRequested = isRequested;

        Assert.Equal(expected, flow.Handles(sourceName));
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task ImportAsync_Accepted_SendsTheSealedKeyAndReportsTheCreditLeft()
    {
        var server = new ServerFake();
        server.Imports.Enqueue(() => Result(ScoreImageAiStatus.Improved, Guid.NewGuid(), Guid.NewGuid(), limitRemaining: 4.25m));
        var flow = CreateFlow(server);

        var outcome = await flow.ImportAsync(Image, "photo.png", SealedKey);

        Assert.Equal([SealedKey], server.Keys);
        Assert.Equal(4.25m, outcome.LimitRemaining);
        Assert.False(outcome.IsRefused);
    }

    [Fact]
    public async Task ImportAsync_NoKey_AsksForItWithoutARequestAndKeepsTheFileForRetry()
    {
        Guid improvedId = Guid.NewGuid();
        var server = new ServerFake();
        server.Imports.Enqueue(() => Result(ScoreImageAiStatus.Improved, Guid.NewGuid(), improvedId));
        var flow = CreateFlow(server);

        var refused = await flow.ImportAsync(Image, "photo.png", sealedKey: null);
        Assert.True(refused.IsRefused);
        Assert.True(refused.NeedsKey);
        Assert.True(refused.HasFailed);
        Assert.Null(refused.Selection);
        Assert.Equal(new AiImportRefusedException(ScoreImageAiRefusal.KeyNeeded).Message, refused.Status);
        Assert.Empty(server.Requests);
        Assert.True(flow.CanRetry);

        var retry = await flow.RetryAsync(SealedKey);

        Assert.Equal(improvedId, retry.Selection?.SavedScoreId);
        Assert.Equal([SealedKey], server.Keys);
        Assert.False(flow.CanRetry);
    }

    [Theory]
    [InlineData(ScoreImageAiRefusal.NotSetUp, HttpStatusCode.ServiceUnavailable, false)]
    [InlineData(ScoreImageAiRefusal.InsecureConnection, HttpStatusCode.Forbidden, false)]
    [InlineData(ScoreImageAiRefusal.KeyNeeded, HttpStatusCode.Unauthorized, true)]
    [InlineData(ScoreImageAiRefusal.KeyRejected, HttpStatusCode.Unauthorized, true)]
    [InlineData(ScoreImageAiRefusal.CreditUsedUp, HttpStatusCode.PaymentRequired, false)]
    [InlineData(ScoreImageAiRefusal.ProviderUnreachable, HttpStatusCode.BadGateway, false)]
    public async Task ImportAsync_ServerRefuses_SaysWhyAndKeepsTheFileForRetryWithTheSameImportId(
        ScoreImageAiRefusal refusal, HttpStatusCode status, bool needsKey)
    {
        var server = new ServerFake();
        server.Imports.Enqueue(() => new HttpResponseMessage(status) { Headers = { { ScoreImageApi.AiRefusalHeader, refusal.ToString() } } });
        server.Imports.Enqueue(() => Result(ScoreImageAiStatus.Improved, Guid.NewGuid(), Guid.NewGuid()));
        var flow = CreateFlow(server);

        var refused = await flow.ImportAsync(Image, "score.pdf", SealedKey);

        Assert.True(refused.IsRefused);
        Assert.True(refused.HasFailed);
        Assert.Equal(needsKey, refused.NeedsKey);
        Assert.Null(refused.Selection);
        Assert.Equal(new AiImportRefusedException(refusal).Message, refused.Status);
        Assert.True(flow.CanRetry);

        var retry = await flow.RetryAsync(SealedKey);

        Assert.False(retry.HasFailed);
        Assert.Equal(server.ImportIds[0], server.ImportIds[1]);
    }

    [Fact]
    public async Task ImportAsync_ServerUnreachable_OffersImportWithoutAiAndRetry()
    {
        var server = new ServerFake();
        server.Imports.Enqueue(() => throw new HttpRequestException("No route to host."));
        var flow = CreateFlow(server);

        var outcome = await flow.ImportAsync(Image, "photo.png", SealedKey);

        Assert.True(outcome.IsRefused);
        Assert.False(outcome.NeedsKey);
        Assert.True(flow.CanRetry);
    }

    [Fact]
    public async Task ImportAsync_PlainHttpServer_RefusesWithoutSendingTheKey()
    {
        var server = new ServerFake();
        var client = new HttpClient(server) { BaseAddress = new Uri("http://192.168.1.20:5080/") };
        var flow = new AiScoreImportFlow(new ScoreFileImporter(client), new ScoreStoreStub(new SavedScoreClient(client)));

        var outcome = await flow.ImportAsync(Image, "photo.png", SealedKey);

        Assert.True(outcome.IsRefused);
        Assert.Equal(new AiImportRefusedException(ScoreImageAiRefusal.InsecureConnection).Message, outcome.Status);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task ImportAsync_Improved_OpensTheImprovedVersionAndOffersTheOriginal()
    {
        Guid originalId = Guid.NewGuid();
        Guid improvedId = Guid.NewGuid();
        var server = new ServerFake();
        server.Imports.Enqueue(() => Result(ScoreImageAiStatus.Improved, originalId, improvedId));
        var flow = CreateFlow(server);

        var outcome = await flow.ImportAsync(Image, "photo.png", SealedKey);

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
        var flow = CreateFlow(server);
        var first = await flow.ImportAsync(Image, "score.pdf", SealedKey);
        var retry = await flow.RetryAsync(SealedKey);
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
        var flow = CreateFlow(server);

        var outcome = await flow.ImportAsync(Image, "photo.png", SealedKey);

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
        var flow = CreateFlow(server);

        var outcome = await flow.ImportAsync(Image, "photo.png", SealedKey);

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
        var flow = CreateFlow(server);
        await flow.ImportAsync(Image, "photo.png", SealedKey);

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
        var flow = CreateFlow(server);

        var outcome = await flow.ImportAsync(Image, "photo.png", SealedKey);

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
        var flow = CreateFlow(server);
        flow.IsRequested = true;

        await flow.ImportAsync(Image, "photo.png", SealedKey);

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
        var flow = CreateFlow(server);

        var first = await flow.ImportAsync(Image, "photo.png", SealedKey);
        Assert.True(flow.CanRetry);
        Assert.Null(first.Selection?.SavedScoreId);
        Assert.Equal(4, first.Selection?.Score.Measures.Count);
        var retry = await flow.RetryAsync(SealedKey);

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
        var flow = CreateFlow(server);

        var first = await flow.ImportAsync(Image, "photo.png", SealedKey);
        var retry = await flow.RetryAsync(SealedKey);

        Assert.True(first.HasFailed);
        Assert.False(first.IsRefused);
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
        var flow = CreateFlow(server);

        await flow.ImportAsync(Image, "first.png", SealedKey);
        await flow.ImportAsync(Image, "second.png", SealedKey);

        Assert.NotEqual(server.ImportIds[0], server.ImportIds[1]);
        Assert.False(flow.CanRetry);
    }

    [Fact]
    public async Task Reset_AfterAnImport_ForgetsTheOriginalAndTheRetry()
    {
        var server = new ServerFake();
        server.Imports.Enqueue(() => Result(ScoreImageAiStatus.Improved, Guid.NewGuid(), Guid.NewGuid()));
        var flow = CreateFlow(server);
        await flow.ImportAsync(Image, "photo.png", SealedKey);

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
        var first = await flow.ImportAsync(Image, "photo.png", SealedKey);
        Assert.True(flow.HasReceivedResult);
        Assert.True(flow.CanRetry);
        Assert.Null(first.Selection?.SavedScoreId);
        Assert.Equal(improvedId, first.Selection?.ReceivedIdentity?.ScoreId);
        Assert.Equal(Improved, first.Selection?.Source);
        Assert.Contains(warning, first.Status, StringComparison.Ordinal);

        storage.FailImportSave = false;
        var retry = await flow.RetryAsync(SealedKey);
        Assert.Equal(improvedId, retry.Selection?.SavedScoreId);
        Assert.Contains(warning, retry.Status, StringComparison.Ordinal);
        Assert.Equal(originalId, flow.OriginalScoreId);
        Assert.Single(server.ImportIds);
        Assert.False(flow.CanRetry);
    }

    private static AiScoreImportFlow CreateFlow(ServerFake server)
    {
        var client = new HttpClient(server) { BaseAddress = new Uri("https://localhost/") };
        return new AiScoreImportFlow(new ScoreFileImporter(client), new ScoreStoreStub(new SavedScoreClient(client)));
    }

    private static HttpResponseMessage Result(ScoreImageAiStatus status, Guid? originalId, Guid? improvedId,
        IReadOnlyList<string>? manualFixes = null, decimal? limitRemaining = null) =>
        new(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new ScoreImageAiResult(status, Original, improvedId is null ? null : Improved,
                originalId, improvedId, "One fingering corrected.", manualFixes ?? []) { LimitRemaining = limitRemaining }),
        };

    private static byte[] Fixture(string name) => File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", name));

    /// <summary>The hosted server's AI import and saved-score routes.</summary>
    private sealed class ServerFake : HttpMessageHandler
    {
        internal Queue<Func<HttpResponseMessage>> Imports { get; } = new();

        internal List<string> Requests { get; } = [];

        internal List<string> ImportIds { get; } = [];

        /// <summary>The sealed key each AI import carried.</summary>
        internal List<string> Keys { get; } = [];

        internal Dictionary<Guid, SavedScoreDetails> Saved { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            Requests.Add(path);
            if (path == "/" + ScoreImageApi.AiConversionRoute)
            {
                ImportIds.Add(request.Headers.GetValues(ScoreImageApi.ImportIdHeader).Single());
                Keys.Add(request.Headers.GetValues(ScoreImageApi.AiKeyHeader).Single());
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
