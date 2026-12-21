using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Npgsql;
using PianoMapper.Scores;
using PianoMapper.Server.Omr;
using PianoMapper.Server.Persistence;
using PianoMapper.Tests.UnitTests;

namespace PianoMapper.Tests.IntegrationTests;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class AiScoreImageEndpointsTests(PostgresFixture postgres)
{
    private static readonly byte[] Upload = [137, 80, 78, 71];

    [PdfRendererFact]
    public async Task ConvertWithAi_RealPdfRenderer_SendsEveryPageToModel()
    {
        var model = new FakeModel("changed");
        var renderer = new PdfBoxPageRenderer(new PdfRendererOptions(
            Environment.GetEnvironmentVariable("Omr__JavaExecutable"),
            Environment.GetEnvironmentVariable("Omr__PdfRendererClassPath"), TimeSpan.FromMinutes(1)),
            new AudiverisProcessRunner());
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, new FixtureConverter(), model,
            configure: services => { services.RemoveAll<IPdfPageRenderer>(); services.AddSingleton<IPdfPageRenderer>(renderer); });
        using var client = host.CreateClient();
        byte[] pdf = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", "multipage.pdf"));
        using var response = await client.SendAsync(CreatePdfRequest(Guid.NewGuid(), pdf));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<ScoreImageAiResult>();
        Assert.Equal(ScoreImageAiStatus.Improved, result!.Status);
        using var body = JsonDocument.Parse(Assert.Single(model.Bodies));
        var content = body.RootElement.GetProperty("messages")[1].GetProperty("content");
        Assert.Equal(7, content.GetArrayLength());
        Assert.All(new[] { 2, 4, 6 }, index =>
            Assert.StartsWith("data:image/png;base64,", content[index].GetProperty("image_url").GetProperty("url").GetString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task ConvertWithAi_Pdf_ReviewsAllPagesAndReusesTheSavedImport()
    {
        var renderer = new FakePdfRenderer();
        var model = new FakeModel("changed");
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, new FixtureConverter(), model,
            configure: services => { services.RemoveAll<IPdfPageRenderer>(); services.AddSingleton<IPdfPageRenderer>(renderer); });
        using var client = host.CreateClient();
        Guid id = Guid.NewGuid();
        using var firstResponse = await client.SendAsync(CreatePdfRequest(id, [1, 2]));
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        var first = await firstResponse.Content.ReadFromJsonAsync<ScoreImageAiResult>();
        using var retryResponse = await client.SendAsync(CreatePdfRequest(id, [1, 2]));
        var retry = await retryResponse.Content.ReadFromJsonAsync<ScoreImageAiResult>();
        Assert.Equal(ScoreImageAiStatus.Improved, first!.Status);
        Assert.Equal(first.OriginalId, retry!.OriginalId);
        Assert.Equal(first.ImprovedId, retry.ImprovedId);
        Assert.Equal(1, renderer.Count);
        using var body = JsonDocument.Parse(Assert.Single(model.Bodies));
        var content = body.RootElement.GetProperty("messages")[1].GetProperty("content");
        Assert.Equal(7, content.GetArrayLength());
        for (int index = 0; index < 3; index++)
        {
            Assert.Equal($"Page {index + 1} of 3", content[1 + index * 2].GetProperty("text").GetString());
            Assert.Equal("data:image/png;base64," + Convert.ToBase64String([(byte)(index + 1)]),
                content[2 + index * 2].GetProperty("image_url").GetProperty("url").GetString());
        }
        using var conflict = await client.SendAsync(CreatePdfRequest(id, [2, 3]));
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
    }

    [Theory]
    [InlineData("unavailable", ScoreImageAiStatus.Unavailable)]
    [InlineData("failure", ScoreImageAiStatus.ImprovementFailed)]
    [InlineData("timeout", ScoreImageAiStatus.ImprovementFailed)]
    public async Task ConvertWithAi_PdfRendererFails_SavesOriginal(string mode, ScoreImageAiStatus expected)
    {
        var renderer = new FakePdfRenderer(mode);
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, new FixtureConverter(), new FakeModel("changed"),
            configure: services => { services.RemoveAll<IPdfPageRenderer>(); services.AddSingleton<IPdfPageRenderer>(renderer); });
        using var client = host.CreateClient();
        using var response = await client.SendAsync(CreatePdfRequest(Guid.NewGuid(), [1]));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var result = await response.Content.ReadFromJsonAsync<ScoreImageAiResult>();
        Assert.Equal(expected, result!.Status);
        Assert.NotNull(result.OriginalId);
        Assert.NotNull(result.Original);
        Assert.Null(result.Improved);
    }

    [Theory]
    [InlineData("example.pdf", "image/png")]
    [InlineData("example.png", "application/pdf")]
    public async Task ConvertWithAi_MismatchedFileType_RejectsRequest(string name, string type)
    {
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, new FixtureConverter(), new FakeModel("changed"));
        using var client = host.CreateClient();
        using var request = CreatePdfRequest(Guid.NewGuid(), [1]);
        request.Headers.Remove(ScoreImageApi.SourceNameHeader);
        request.Headers.Add(ScoreImageApi.SourceNameHeader, name);
        request.Content!.Headers.ContentType = new MediaTypeHeaderValue(type);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConvertWithAi_ModelResult_SavesPairOrOriginalAndReusesTheImport(bool fail)
    {
        var converter = new FixtureConverter();
        var model = new FakeModel(fail ? "unavailable" : "changed");
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, converter, model);
        using var client = host.CreateClient();
        Guid importId = Guid.NewGuid();

        ScoreImageAiResult first = await ImportAsync(client, importId);
        ScoreImageAiResult retry = await ImportAsync(client, importId);

        Assert.NotNull(first.Original);
        Assert.NotNull(first.OriginalId);
        Assert.Equal(first.OriginalId, retry.OriginalId);
        Assert.Equal(first.ImprovedId, retry.ImprovedId);
        Assert.Equal(first.Original, retry.Original);
        Assert.Equal(1, converter.Count);
        Assert.Equal(fail ? 2 : 1, model.Count);
        Assert.Equal(fail ? ScoreImageAiStatus.ImprovementFailed : ScoreImageAiStatus.Improved, first.Status);
        if (fail)
        {
            Assert.Null(first.Improved);
            Assert.Null(first.ImprovedId);
        }
        else
        {
            Assert.NotNull(first.Improved);
            Assert.NotNull(first.ImprovedId);
            Assert.Equal(first.Improved, await client.GetByteArrayAsync(SavedScoreApiRoutes.Source(first.ImprovedId.Value)));
        }

        Assert.Equal(first.Original, await client.GetByteArrayAsync(SavedScoreApiRoutes.Source(first.OriginalId.Value)));
        AssertNoContentLogged(factory, "secret");
    }

    [Fact]
    public async Task ConvertWithAi_Improved_AppliesTheChangeToACopyAndSendsTheUploadAndNormalizedBaseline()
    {
        var model = new FakeModel("changed");
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, new FixtureConverter(), model);
        using var client = host.CreateClient();
        var normalized = MusicXmlArchive.Open(new AudiverisMusicXmlNormalizer().Normalize(FixtureConverter.Baseline));
        string normalizedXml = normalized.XmlText;

        ScoreImageAiResult result = await ImportAsync(client, Guid.NewGuid());

        Assert.Equal(ScoreImageAiStatus.Improved, result.Status);
        Assert.Equal(normalizedXml, MusicXmlArchive.Open(result.Original!).XmlText);
        Assert.Equal("1", Fingering(result.Original!, noteIndex: 1));
        Assert.Equal("3", Fingering(result.Improved!, noteIndex: 1));
        Assert.Equal("Part P1, measure 1, event 2: fingering 1 → 3.", result.Summary);
        using var sent = JsonDocument.Parse(Assert.Single(model.Bodies));
        var content = sent.RootElement.GetProperty("messages")[1].GetProperty("content");
        Assert.Equal("Complete normalized MusicXML:\n" + normalized.BuildReviewXml(), content[0].GetProperty("text").GetString());
        Assert.DoesNotContain("review-index", MusicXmlArchive.Open(result.Original!).XmlText, StringComparison.Ordinal);
        Assert.Equal("data:image/png;base64," + Convert.ToBase64String(Upload),
            content[1].GetProperty("image_url").GetProperty("url").GetString());
        var page = await client.GetFromJsonAsync<SavedScorePage>(SavedScoreApiRoutes.List(1, 10, null));
        Assert.Equal(new[] { "example", "example - AI-improved" }, page!.Scores.Select(score => score.Title).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ConvertWithAi_OpeningDirections_SavesAndSummarizesCorrectedScore()
    {
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, new FixtureConverter(), new FakeModel("opening-directions"));
        using var client = host.CreateClient();

        ScoreImageAiResult result = await ImportAsync(client, Guid.NewGuid());

        Assert.Equal(ScoreImageAiStatus.Improved, result.Status);
        Assert.Contains("added quarter-note tempo 80", result.Summary, StringComparison.Ordinal);
        Assert.Contains("added an opening pedal mark", result.Summary, StringComparison.Ordinal);
        XElement score = MusicXmlArchive.Open(result.Improved!).Score.Root!;
        Assert.Equal("80", score.Descendants("sound").Single().Attribute("tempo")!.Value);
        Assert.Equal("start", score.Descendants("pedal").Single().Attribute("type")!.Value);
        Assert.Empty(MusicXmlArchive.Open(result.Original!).Score.Descendants("pedal"));
    }

    [Theory]
    [InlineData("none", ScoreImageAiStatus.NoChanges)]
    [InlineData("stale", ScoreImageAiStatus.ValidationFailed)]
    [InlineData("malformed", ScoreImageAiStatus.ImprovementFailed)]
    [InlineData("disabled", ScoreImageAiStatus.Unavailable)]
    [InlineData("timeout", ScoreImageAiStatus.TimedOut)]
    public async Task ConvertWithAi_NoImprovedVersion_SavesOnlyTheOriginalWithAnHonestStatus(string mode, ScoreImageAiStatus expected)
    {
        var model = new FakeModel(mode);
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, new FixtureConverter(), model, Options(isEnabled: mode != "disabled"));
        using var client = host.CreateClient();

        ScoreImageAiResult result = await ImportAsync(client, Guid.NewGuid());

        Assert.Equal(expected, result.Status);
        Assert.NotNull(result.OriginalId);
        Assert.NotNull(result.Original);
        Assert.Null(result.ImprovedId);
        Assert.Null(result.Improved);
        Assert.Equal(mode == "disabled" ? 0 : 1, model.Count);
        var page = await client.GetFromJsonAsync<SavedScorePage>(SavedScoreApiRoutes.List(1, 10, null));
        Assert.Equal("example", Assert.Single(page!.Scores).Title);
    }

    [Theory]
    [InlineData("stale", "AI score corrections were rejected (StaleValue)")]
    [InlineData("malformed", "AI score review failed (Malformed)")]
    [InlineData("timeout", "AI score review failed (Timeout)")]
    public async Task ConvertWithAi_RejectedOrFailedReview_LogsTheReasonWithoutContent(string mode, string expected)
    {
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, new FixtureConverter(), new FakeModel(mode));
        using var client = host.CreateClient();

        await ImportAsync(client, Guid.NewGuid());

        Assert.Contains(factory.Logs.Entries, entry =>
            entry.Level == LogLevel.Warning && entry.Message.Contains(expected, StringComparison.Ordinal));
        AssertNoContentLogged(factory, "secret");
        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.FullText.Contains("not json at all", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ConvertWithAi_PartialReview_SavesThePairWithTheValidOperationsAndListsTheChangesLeftToTheLearner()
    {
        var converter = new FixtureConverter("clean-blurred-audiveris.mxl");
        var model = new FakeModel("partial");
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, converter, model);
        using var client = host.CreateClient();
        Guid importId = Guid.NewGuid();

        ScoreImageAiResult result = await ImportAsync(client, importId);
        ScoreImageAiResult retry = await ImportAsync(client, importId);

        Assert.Equal(ScoreImageAiStatus.PartiallyImproved, result.Status);
        Assert.NotNull(result.OriginalId);
        Assert.NotNull(result.ImprovedId);
        Assert.Equal(["Part P1, measure 3, event 6: The staccato is not in the image."], result.ManualFixes);
        Assert.Equal(result.ManualFixes, retry.ManualFixes);
        Assert.Equal(result.ImprovedId, retry.ImprovedId);
        Assert.Equal(1, model.Count);
        Assert.StartsWith("Part P1, measure 1, event 3: removed a tuplet of 2 notes.", result.Summary, StringComparison.Ordinal);
        var measure = MusicXmlArchive.Open(result.Improved!).Score.Descendants("measure").First().Elements("note").ToArray();
        Assert.NotNull(measure[3].Element("rest"));
        Assert.Null(measure[2].Element("time-modification"));
        // Its first measure, which the review corrects, leaves the lower staff silent at the end.
        Assert.Equal(
            PdfRecognitionAccuracy.Import(new AudiverisReading(FixtureConverter.Read("clean-blurred-audiveris.mxl"), string.Empty)), result.Original);
        Assert.Equal([1], AudiverisReadingCheck.Find(result.Original!, string.Empty).SuspectMeasures);
        Assert.Equal(result.Improved, await client.GetByteArrayAsync(SavedScoreApiRoutes.Source(result.ImprovedId.Value)));
        var page = await client.GetFromJsonAsync<SavedScorePage>(SavedScoreApiRoutes.List(1, 10, null));
        Assert.Equal(new[] { "example", "example - AI-improved" }, page!.Scores.Select(score => score.Title).Order(StringComparer.Ordinal));
        AssertNoContentLogged(factory, "secret");
    }

    [Fact]
    public async Task ConvertWithAi_OnlyChangesTheAiCannotMake_SavesTheOriginalAloneWithTheManualFixes()
    {
        var model = new FakeModel("unsupported");
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, new FixtureConverter(), model);
        using var client = host.CreateClient();

        ScoreImageAiResult result = await ImportAsync(client, Guid.NewGuid());

        Assert.Equal(ScoreImageAiStatus.ImprovementFailed, result.Status);
        Assert.NotNull(result.OriginalId);
        Assert.Null(result.ImprovedId);
        Assert.Null(result.Improved);
        Assert.Equal(["Part P1, measure 2: A slur is not in the image."], result.ManualFixes);
        var page = await client.GetFromJsonAsync<SavedScorePage>(SavedScoreApiRoutes.List(1, 10, null));
        Assert.Equal("example", Assert.Single(page!.Scores).Title);
    }

    [Theory]
    [InlineData("partial-stale", "AI score corrections were rejected (StaleValue)")]
    [InlineData("unsupported-missing", "AI score corrections were rejected (MissingTarget)")]
    public async Task ConvertWithAi_PartialReviewWithAnInvalidPart_RejectsEveryOperationAndListsNothing(string mode, string log)
    {
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, new FixtureConverter("clean-blurred-audiveris.mxl"), new FakeModel(mode));
        using var client = host.CreateClient();

        ScoreImageAiResult result = await ImportAsync(client, Guid.NewGuid());

        Assert.Equal(ScoreImageAiStatus.ValidationFailed, result.Status);
        Assert.Null(result.Improved);
        Assert.Empty(result.ManualFixes);
        Assert.Contains(factory.Logs.Entries, entry =>
            entry.Level == LogLevel.Warning && entry.Message.Contains(log, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ConvertWithAi_StorageUnavailable_ReturnsUsableUnsavedOriginalAndLogsIt()
    {
        var model = new FakeModel("changed");
        await using var factory = new PianoMapperServerFactory("Host=127.0.0.1;Port=1;Database=missing;Username=missing;Password=missing;Timeout=1");
        using var host = CreateHost(factory, new FixtureConverter(), model);
        using var client = host.CreateClient();

        ScoreImageAiResult result = await ImportAsync(client, Guid.NewGuid());

        Assert.Equal(ScoreImageAiStatus.PersistenceFailed, result.Status);
        Assert.NotNull(result.Original);
        Assert.Null(result.OriginalId);
        Assert.Null(result.Improved);
        Assert.Equal(0, model.Count);
        using var stream = new MemoryStream(result.Original);
        Assert.Equal(4, new PianoMapper.Music.MusicXmlScoreReader().Read(stream, "example.mxl").Measures.Count);
        Assert.Contains(factory.Logs.Entries, entry =>
            entry.Level == LogLevel.Error && entry.Message.Contains("Could not look up the AI score import", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ConvertWithAi_SecondArtifactInsertFails_ReturnsOriginalAndLeavesNoPairOrImport()
    {
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, new FixtureConverter(), new FakeModel("changed"));
        using var client = host.CreateClient();
        var source = await host.Services.GetRequiredService<PostgresDatabase>().GetDataSourceAsync(CancellationToken.None);
        await using (var command = source.CreateCommand("""
            CREATE FUNCTION reject_improved_artifact() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF (SELECT title FROM scores WHERE id = NEW.score_id) LIKE '%AI-improved' THEN
                    RAISE EXCEPTION 'test failure';
                END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER reject_improved BEFORE INSERT ON score_artifacts
            FOR EACH ROW EXECUTE FUNCTION reject_improved_artifact();
            """))
        {
            await command.ExecuteNonQueryAsync();
        }

        ScoreImageAiResult result = await ImportAsync(client, Guid.NewGuid());

        Assert.Equal(ScoreImageAiStatus.PersistenceFailed, result.Status);
        Assert.NotNull(result.Original);
        Assert.Null(result.OriginalId);
        Assert.Null(result.Improved);
        var page = await client.GetFromJsonAsync<SavedScorePage>(SavedScoreApiRoutes.List(1, 10, null));
        Assert.Equal(0, page?.TotalCount);
        Assert.Equal(0, await CountImportsAsync(source));
        Assert.Contains(factory.Logs.Entries, entry =>
            entry.Level == LogLevel.Error && entry.Message.Contains("Could not save the AI score import (Improved)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ConvertWithAi_TraceLogging_DoesNotLogKeyImageOrScore()
    {
        const string secret = "private-test-key-not-for-logs";
        var model = new FakeModel("changed");
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("AiScoreReview:Enabled", "true");
            builder.UseSetting("AiScoreReview:ApiKey", secret);
            builder.UseSetting("AiScoreReview:Model", "example/vision");
            builder.ConfigureLogging(logging => logging.SetMinimumLevel(LogLevel.Trace));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IImageScoreConverter>();
                services.AddSingleton<IImageScoreConverter>(new FixtureConverter());
                services.AddHttpClient<OpenRouterScoreReviewClient>().ConfigurePrimaryHttpMessageHandler(() => model);
            });
        });
        using var client = host.CreateClient();

        var result = await ImportAsync(client, Guid.NewGuid());

        Assert.Equal(ScoreImageAiStatus.Improved, result.Status);
        Assert.Contains(factory.Logs.Entries, entry => entry.Message.StartsWith("AI score review completed", StringComparison.Ordinal));
        AssertNoContentLogged(factory, secret);
    }

    [Theory]
    [InlineData(true, "secret", "example/vision", true)]
    [InlineData(false, "secret", "example/vision", false)]
    [InlineData(true, null, "example/vision", false)]
    [InlineData(true, "secret", null, false)]
    public async Task Capabilities_AiReviewSettings_ReportWhetherReviewCanRunWithoutSecrets(
        bool isEnabled, string? key, string? model, bool expected)
    {
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, new FixtureConverter(), new FakeModel("changed"),
            Options(isEnabled) with { ApiKey = key, Model = model });
        using var client = host.CreateClient();

        string body = await client.GetStringAsync(ScoreImageApi.CapabilitiesRoute);

        Assert.Equal(expected, JsonSerializer.Deserialize<ScoreImageCapabilities>(body, JsonSerializerOptions.Web)!.IsAiReviewAvailable);
        Assert.DoesNotContain("secret", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConvertWithAi_SameImportIdAndDifferentImage_ReturnsConflict()
    {
        var converter = new FixtureConverter();
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, converter, new FakeModel("changed"));
        using var client = host.CreateClient();
        Guid importId = Guid.NewGuid();
        await ImportAsync(client, importId);
        using var request = CreateRequest(importId, [1, 2, 3]);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(1, converter.Count);
    }

    [Fact]
    public async Task ConvertWithAi_DeletedOriginalRetry_DoesNotRecreateIt()
    {
        var converter = new FixtureConverter();
        var model = new FakeModel("changed");
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, converter, model);
        using var client = host.CreateClient();
        Guid importId = Guid.NewGuid();
        ScoreImageAiResult first = await ImportAsync(client, importId);
        using var deleted = await client.DeleteAsync(SavedScoreApiRoutes.ById(first.OriginalId!.Value));
        deleted.EnsureSuccessStatusCode();

        ScoreImageAiResult retry = await ImportAsync(client, importId);

        Assert.Equal(ScoreImageAiStatus.PreviouslyDeleted, retry.Status);
        Assert.Null(retry.OriginalId);
        Assert.Null(retry.Original);
        Assert.Equal(first.ImprovedId, retry.ImprovedId);
        Assert.Equal(1, converter.Count);
        Assert.Equal(1, model.Count);
    }

    [Theory]
    [InlineData("example.png", "image/png", null, 4)]
    [InlineData("example.png", "image/png", "", 4)]
    [InlineData("example.png", "image/png", "00000000-0000-0000-0000-000000000000", 4)]
    [InlineData("example.png", "image/png", "not-a-guid", 4)]
    [InlineData("example.png", "image/jpeg", "new", 4)]
    [InlineData("example.jpg", "image/png", "new", 4)]
    [InlineData("example.gif", "image/gif", "new", 4)]
    [InlineData(".png", "image/png", "new", 4)]
    [InlineData(null, "image/png", "new", 4)]
    [InlineData("example.png", "image/png", "new", 0)]
    public async Task ConvertWithAi_InvalidRequest_ReturnsBadRequestWithoutConverting(
        string? name, string contentType, string? importId, int length)
    {
        var converter = new FixtureConverter();
        var model = new FakeModel("changed");
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, converter, model);
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, ScoreImageApi.AiConversionRoute)
        {
            Content = new ByteArrayContent(new byte[length]),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        if (name is not null)
        {
            request.Headers.Add(ScoreImageApi.SourceNameHeader, name);
        }

        if (importId is not null)
        {
            request.Headers.TryAddWithoutValidation(ScoreImageApi.ImportIdHeader, importId == "new" ? Guid.NewGuid().ToString() : importId);
        }

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(0, converter.Count);
        Assert.Equal(0, model.Count);
    }

    [Fact]
    public async Task ConvertWithAi_KnownLengthOverTheLimit_IsRejectedBeforeReading()
    {
        var converter = new FixtureConverter();
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, converter, new FakeModel("changed"));
        using var client = host.CreateClient();
        using var request = CreateRequest(Guid.NewGuid(), new byte[ScoreImageApi.MaximumImageBytes + 1]);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal(0, converter.Count);
    }

    [Fact]
    public async Task ConvertWithAi_UnknownLengthOversizedImage_IsRejectedBeforeConversion()
    {
        var converter = new FixtureConverter();
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, converter, new FakeModel("changed"));
        using var client = host.CreateClient();
        using var request = CreateRequest(Guid.NewGuid(), []);
        request.Content!.Dispose();
        request.Content = new UnknownLengthContent(new byte[ScoreImageApi.MaximumImageBytes + 1]);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal(0, converter.Count);
    }

    [Theory]
    [InlineData("unavailable", HttpStatusCode.ServiceUnavailable)]
    [InlineData("timeout", HttpStatusCode.GatewayTimeout)]
    [InlineData("invalid", HttpStatusCode.UnprocessableEntity)]
    [InlineData("unsupported", HttpStatusCode.UnprocessableEntity)]
    public async Task ConvertWithAi_RecognitionFails_MapsTheFailureWithoutReviewOrSaving(string failure, HttpStatusCode expected)
    {
        Exception exception = failure switch
        {
            "unavailable" => new AudiverisUnavailableException("Audiveris is missing.", new FileNotFoundException()),
            "timeout" => new TimeoutException("Audiveris timed out."),
            "invalid" => new InvalidDataException("No staff found."),
            _ => new NotSupportedException("Unsupported image."),
        };
        var model = new FakeModel("changed");
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, new ThrowingConverter(exception), model);
        using var client = host.CreateClient();
        using var request = CreateRequest(Guid.NewGuid(), Upload);

        using var response = await client.SendAsync(request);

        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(0, model.Count);
        var page = await client.GetFromJsonAsync<SavedScorePage>(SavedScoreApiRoutes.List(1, 10, null));
        Assert.Equal(0, page?.TotalCount);
    }

    [Fact]
    public async Task ConvertWithAi_CallerCancels_StopsConversionWithoutSaving()
    {
        var converter = new CancellableConverter();
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, converter, new FakeModel("changed"));
        using var client = host.CreateClient();
        using var cancellation = new CancellationTokenSource();
        using var request = CreateRequest(Guid.NewGuid(), Upload);
        Task<HttpResponseMessage> pending = client.SendAsync(request, cancellation.Token);
        await converter.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));

        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        await converter.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var scores = await client.GetFromJsonAsync<SavedScorePage>(SavedScoreApiRoutes.List(1, 10, null));
        Assert.Equal(0, scores?.TotalCount);
    }

    [Fact]
    public async Task ConvertWithAi_CallerCancelsDuringTheReview_ReportsCancellationNotTimeoutAndSavesNothing()
    {
        var model = new HangingModel();
        var completion = new RequestCompletion();
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, new FixtureConverter(), model, configure: services =>
            services.AddSingleton<IStartupFilter>(completion));
        using var client = host.CreateClient();
        using var cancellation = new CancellationTokenSource();
        using var request = CreateRequest(Guid.NewGuid(), Upload);
        Task<HttpResponseMessage> pending = client.SendAsync(request, cancellation.Token);
        await model.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));

        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        await model.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(10));
        int status = await completion.StatusCode.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(499, status);
        var source = await host.Services.GetRequiredService<PostgresDatabase>().GetDataSourceAsync(CancellationToken.None);
        Assert.Equal(0, await CountImportsAsync(source));
        var scores = await client.GetFromJsonAsync<SavedScorePage>(SavedScoreApiRoutes.List(1, 10, null));
        Assert.Equal(0, scores?.TotalCount);
        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.Message.Contains("(Timeout)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Convert_StandardRoute_StaysWithoutReviewOrSaving()
    {
        var converter = new FixtureConverter();
        var model = new FakeModel("changed");
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, converter, model);
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/score-images/convert") { Content = new ByteArrayContent(Upload) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        request.Headers.Add(ScoreImageApi.SourceNameHeader, "example.png");

        using var response = await client.SendAsync(request);

        response.EnsureSuccessStatusCode();
        Assert.Equal(ScoreImageApi.CompressedMusicXmlMediaType, response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(MusicXmlArchive.Open(new AudiverisMusicXmlNormalizer().Normalize(FixtureConverter.Baseline)).XmlText,
            MusicXmlArchive.Open(await response.Content.ReadAsByteArrayAsync()).XmlText);
        Assert.False(response.Headers.Contains(ScoreImageApi.ImportWarningsHeader));
        Assert.Equal(1, converter.Count);
        Assert.Equal(0, model.Count);
        var source = await host.Services.GetRequiredService<PostgresDatabase>().GetDataSourceAsync(CancellationToken.None);
        Assert.Equal(0, await CountImportsAsync(source));
        var page = await client.GetFromJsonAsync<SavedScorePage>(SavedScoreApiRoutes.List(1, 10, null));
        Assert.Equal(0, page?.TotalCount);
    }

    [Fact]
    public async Task Convert_DoubtfulReading_NamesWhatToCheckInTheWarningsHeader()
    {
        var converter = new DoubtfulConverter();
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, converter, new FakeModel("none"));
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/score-images/convert") { Content = new ByteArrayContent(Upload) };
        request.Headers.Add(ScoreImageApi.SourceNameHeader, "example.pdf");

        using var response = await client.SendAsync(request);

        response.EnsureSuccessStatusCode();
        Assert.Equal(
            string.Join(ScoreImageApi.ImportWarningSeparator, DoubtfulConverter.Warnings),
            Assert.Single(response.Headers.GetValues(ScoreImageApi.ImportWarningsHeader)));
    }

    // Only bar 17 of this Mozart reading still does not add up, but a repaired bar is a guess the learner should check.
    [Fact]
    public async Task Convert_ReadingWithRepairableBars_ReturnsThemRepairedAndStillNamesThem()
    {
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, new MozartConverter(), new FakeModel("none"));
        using var client = host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/score-images/convert") { Content = new ByteArrayContent(Upload) };
        request.Headers.Add(ScoreImageApi.SourceNameHeader, "example.pdf");

        using var response = await client.SendAsync(request);

        response.EnsureSuccessStatusCode();
        Assert.Equal(MozartConverter.Warning, Assert.Single(response.Headers.GetValues(ScoreImageApi.ImportWarningsHeader)));
        var left = AudiverisReadingCheck.Find(await response.Content.ReadAsByteArrayAsync(), string.Empty);
        Assert.Equal([17], left.OverfullMeasures);
        Assert.Empty(left.ShortMeasures);
    }

    // The saved score itself remembers which bars were repaired.
    [Fact]
    public async Task ConvertWithAi_ReadingWithRepairableBars_NamesThemAgainWhenRepeated()
    {
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, new MozartConverter(), new FakeModel("none"));
        using var client = host.CreateClient();
        Guid importId = Guid.NewGuid();

        ScoreImageAiResult result = await ImportAsync(client, importId);
        ScoreImageAiResult retry = await ImportAsync(client, importId);

        Assert.Equal([MozartConverter.Warning], result.ImportWarnings);
        Assert.Equal([MozartConverter.Warning], retry.ImportWarnings);
        Assert.Equal([17], AudiverisReadingCheck.Find(result.Original!, string.Empty).OverfullMeasures);
    }

    // A repeated import is answered from the saved scores, which do not keep what the log said is missing.
    [Fact]
    public async Task ConvertWithAi_DoubtfulReading_NamesWhatToCheck()
    {
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, new DoubtfulConverter(), new FakeModel("none"));
        using var client = host.CreateClient();
        Guid importId = Guid.NewGuid();

        ScoreImageAiResult result = await ImportAsync(client, importId);
        ScoreImageAiResult retry = await ImportAsync(client, importId);

        Assert.Equal(ScoreImageAiStatus.NoChanges, result.Status);
        Assert.Equal(DoubtfulConverter.Warnings, result.ImportWarnings);
        Assert.Equal(DoubtfulConverter.Warnings.Take(1), retry.ImportWarnings);
    }

    [Fact]
    public async Task ConvertWithAi_ImprovedVersionMendsAMeasure_NoLongerNamesIt()
    {
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var host = CreateHost(factory, new DoubtfulConverter(), new FakeModel("partial-measure"));
        using var client = host.CreateClient();

        ScoreImageAiResult result = await ImportAsync(client, Guid.NewGuid());

        Assert.Equal(ScoreImageAiStatus.Improved, result.Status);
        Assert.Equal(["measure 2 may be misread", .. DoubtfulConverter.Warnings.Skip(1)], result.ImportWarnings);
    }

    [Fact]
    public async Task ConvertWithAi_StorageUnavailable_StillNamesWhatToCheck()
    {
        await using var factory = new PianoMapperServerFactory("Host=127.0.0.1;Port=1;Database=missing;Username=missing;Password=missing;Timeout=1");
        using var host = CreateHost(factory, new DoubtfulConverter(), new FakeModel("none"));
        using var client = host.CreateClient();

        Assert.Equal(DoubtfulConverter.Warnings, (await ImportAsync(client, Guid.NewGuid())).ImportWarnings);
    }

    private static OpenRouterScoreReviewOptions Options(bool isEnabled = true) => new(
        isEnabled, "secret", "example/vision", new Uri(OpenRouterScoreReviewOptions.DefaultEndpoint), TimeSpan.FromSeconds(10));

    private static WebApplicationFactory<PostgresDatabase> CreateHost(
        PianoMapperServerFactory factory, IImageScoreConverter converter, HttpMessageHandler model,
        OpenRouterScoreReviewOptions? options = null, Action<IServiceCollection>? configure = null) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            OpenRouterScoreReviewOptions reviewOptions = options ?? Options();
            services.RemoveAll<IImageScoreConverter>();
            services.AddSingleton(converter);
            services.RemoveAll<OpenRouterScoreReviewOptions>();
            services.AddSingleton(reviewOptions);
            services.RemoveAll<OpenRouterScoreReviewClient>();
            services.AddSingleton(provider => new OpenRouterScoreReviewClient(new HttpClient(model), reviewOptions,
                TimeProvider.System, provider.GetRequiredService<ILogger<OpenRouterScoreReviewClient>>()));
            configure?.Invoke(services);
        }));

    private static async Task<ScoreImageAiResult> ImportAsync(HttpClient client, Guid importId)
    {
        using var request = CreateRequest(importId, Upload);
        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ScoreImageAiResult>())!;
    }

    private static HttpRequestMessage CreateRequest(Guid importId, byte[] image)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, ScoreImageApi.AiConversionRoute)
        {
            Content = new ByteArrayContent(image),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        request.Headers.Add(ScoreImageApi.SourceNameHeader, "example.png");
        request.Headers.Add(ScoreImageApi.ImportIdHeader, importId.ToString());
        return request;
    }

    private static HttpRequestMessage CreatePdfRequest(Guid importId, byte[] pdf)
    {
        var request = CreateRequest(importId, pdf);
        request.Content!.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        request.Headers.Remove(ScoreImageApi.SourceNameHeader);
        request.Headers.Add(ScoreImageApi.SourceNameHeader, "example.pdf");
        return request;
    }

    private sealed class FakePdfRenderer(string mode = "ok") : IPdfPageRenderer
    {
        internal int Count { get; private set; }
        public Task<IReadOnlyList<byte[]>> RenderAsync(byte[] pdf, CancellationToken cancellationToken)
        {
            Count++;
            return mode switch
            {
                "unavailable" => throw new PdfRendererUnavailableException("not configured"),
                "failure" => throw new PdfRendererException("failed"),
                "timeout" => throw new TimeoutException(),
                _ => Task.FromResult<IReadOnlyList<byte[]>>([[1], [2], [3]]),
            };
        }
    }

    private static string? Fingering(byte[] archive, int noteIndex) => MusicXmlArchive.Open(archive).Score
        .Descendants("measure").First().Elements("note").ElementAt(noteIndex)
        .Element("notations")?.Element("technical")?.Element("fingering")?.Value;

    private static async Task<long> CountImportsAsync(NpgsqlDataSource source)
    {
        await using var command = source.CreateCommand("SELECT count(*) FROM score_imports;");
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static void AssertNoContentLogged(PianoMapperServerFactory factory, string secret) =>
        Assert.DoesNotContain(factory.Logs.Entries, entry =>
            entry.FullText.Contains(secret, StringComparison.Ordinal) ||
            entry.FullText.Contains("score-partwise", StringComparison.Ordinal) ||
            entry.FullText.Contains("base64", StringComparison.Ordinal) ||
            entry.FullText.Contains("Correct the fingering", StringComparison.Ordinal));

    /// <summary>Answers every conversion with one fixture archive, by default the clean Audiveris baseline.</summary>
    private sealed class FixtureConverter(string fixture = "clean-audiveris.mxl") : IImageScoreConverter
    {
        private readonly byte[] archive = Read(fixture);

        internal static byte[] Baseline { get; } = Read("clean-audiveris.mxl");

        internal int Count { get; private set; }

        internal static byte[] Read(string name) =>
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", name));

        public Task<AudiverisReading> ConvertAsync(Stream image, string sourceName, CancellationToken cancellationToken)
        {
            Count++;
            return Task.FromResult(new AudiverisReading((byte[])archive.Clone(), string.Empty));
        }
    }

    /// <summary>Answers with a reading whose second and fourth bar do not add up, and whose log misses a bar and a clef.</summary>
    private sealed class DoubtfulConverter : IImageScoreConverter
    {
        internal static readonly string[] Warnings =
        [
            "measures 2, 4 may be misread",
            "measure 3 on page 1 is missing",
            "clef not read on 1 staff (its notes may be wrong)",
        ];

        public Task<AudiverisReading> ConvertAsync(Stream image, string sourceName, CancellationToken cancellationToken) =>
            Task.FromResult(new AudiverisReading(
                RecognizedScore.CreateThreeFour(("1", 3), ("2", 4), ("4", 3), ("5", 2), ("6", 3)),
                """
                WARN  [score]  ClefBuilder 658  | Staff#2 no recognized header clef.
                WARN  [score]  PartwiseBuilder 2228 | Error visiting Measure{#3} in {Page#1.1}
                """));
    }

    private sealed class MozartConverter : IImageScoreConverter
    {
        internal const string Warning = "measures 2, 3, 5, 6, 9, 10, 12, 13, 16, 17, 18, 19, 20, 23, 24, 25, 26, 27, 28, 29, 30, 31 may be misread";

        public Task<AudiverisReading> ConvertAsync(Stream image, string sourceName, CancellationToken cancellationToken) =>
            Task.FromResult(RecognizedScore.ReadStored("Mozart_K331_1st-mov"));
    }

    private sealed class ThrowingConverter(Exception exception) : IImageScoreConverter
    {
        public Task<AudiverisReading> ConvertAsync(Stream image, string sourceName, CancellationToken cancellationToken) =>
            Task.FromException<AudiverisReading>(exception);
    }

    /// <summary>
    /// A stand-in for OpenRouter. Modes: changed, none, stale, malformed, timeout, unavailable (503, retry now); for the
    /// doubtful reading, partial-measure (its fourth bar is short by design); and, for the blurred clean baseline, partial
    /// (a removed tuplet, a swap and a fingering with one unsupported change), partial-stale (the same with a stale
    /// fingering), unsupported (no operations, one unsupported change) and unsupported-missing (an unsupported change in a
    /// measure that does not exist).
    /// </summary>
    private sealed class FakeModel(string mode) : HttpMessageHandler
    {
        private readonly ConcurrentQueue<string> bodies = new();

        internal int Count => bodies.Count;

        internal IReadOnlyList<string> Bodies => [.. bodies];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            bodies.Enqueue(await request.Content!.ReadAsStringAsync(cancellationToken));
            if (mode == "timeout")
            {
                throw new TaskCanceledException();
            }

            if (mode == "unavailable")
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                {
                    Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero) },
                };
            }

            string result = mode switch
            {
                "none" => """
                    {"version":2,"coverage":"complete","uncertain":false,
                     "operations":[],"unsupportedChanges":[],"summary":"No differences found."}
                    """,
                "malformed" => "not json at all",
                "opening-directions" => """
                    {"version":2,"coverage":"complete","uncertain":false,
                     "operations":[
                       {"kind":"openingTempo","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":80,"explanation":"Tempo"},
                       {"kind":"openingPedal","target":{"partId":"P1","measureIndex":0,"noteIndex":0},"old":null,"new":1,"explanation":"Pedal"}],
                     "unsupportedChanges":[],"summary":"Added opening directions."}
                    """,
                "partial-measure" => """
                    {"version":2,"coverage":"complete","uncertain":false,
                     "operations":[
                       {"kind":"measureTiming","target":{"partId":"P1","measureIndex":3,"noteIndex":0},
                        "old":{"beats":null,"beatType":null,"implicit":false},
                        "new":{"beats":null,"beatType":null,"implicit":true},"explanation":"A short bar."}],
                     "unsupportedChanges":[],"summary":"Marked a short bar."}
                    """,
                "partial" or "partial-stale" => """
                    {"version":2,"coverage":"complete","uncertain":false,
                     "operations":[
                      {"kind":"removeTuplet","target":{"partId":"P1","measureIndex":0,"noteIndex":2},
                       "old":[{"duration":2,"type":"quarter","dots":0},{"duration":4,"type":"half","dots":0}],
                       "new":[{"duration":3,"type":"quarter","dots":0},{"duration":3,"type":"quarter","dots":0}],
                       "explanation":"The image has no triplet."},
                      {"kind":"swap","target":{"partId":"P1","measureIndex":0,"noteIndex":3},
                       "old":{"step":"G","alter":0,"octave":4},"new":null,"explanation":"A quarter rest."},
                      {"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":0},
                       "old":null,"new":1,"explanation":"Correct the fingering."}],
                     "unsupportedChanges":[{"target":{"partId":"P1","measureIndex":2,"noteIndex":5},
                      "description":"The staccato is not in the image."}],
                     "summary":"Three corrections and one unsupported change."}
                    """,
                "unsupported" or "unsupported-missing" => """
                    {"version":2,"coverage":"complete","uncertain":false,"operations":[],
                     "unsupportedChanges":[{"target":{"partId":"P1","measureIndex":1,"noteIndex":null},
                      "description":"A slur is not in the image."}],"summary":"One unsupported change."}
                    """,
                _ => """
                    {"version":2,"coverage":"complete","uncertain":false,
                     "operations":[{"kind":"fingering","target":{"partId":"P1","measureIndex":0,"noteIndex":1},
                      "old":1,"new":3,"explanation":"Correct the fingering."}],"unsupportedChanges":[],"summary":"Corrected one fingering."}
                    """,
            };
            if (mode == "stale")
            {
                result = result.Replace("\"old\":1", "\"old\":5", StringComparison.Ordinal);
            }

            if (mode == "partial-stale")
            {
                result = result.Replace("\"old\":null,\"new\":1", "\"old\":4,\"new\":1", StringComparison.Ordinal);
            }

            if (mode == "unsupported-missing")
            {
                result = result.Replace("\"measureIndex\":1", "\"measureIndex\":9", StringComparison.Ordinal);
            }

            string json = JsonSerializer.Serialize(new
            {
                model = "example/vision-1", usage = new { prompt_tokens = 10, completion_tokens = 5, cost = 0.0001m },
                choices = new[] { new { finish_reason = "stop", message = new { content = result } } },
            });
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class HangingModel : HttpMessageHandler
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Cancelled.TrySetResult();
                throw;
            }

            throw new InvalidOperationException("The review should have been cancelled.");
        }
    }

    /// <summary>Reports the status the server set once it has finished an AI import request, cancelled or not.</summary>
    private sealed class RequestCompletion : IStartupFilter
    {
        internal TaskCompletionSource<int> StatusCode { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (HttpContext context, RequestDelegate nextMiddleware) =>
            {
                try
                {
                    await nextMiddleware(context);
                }
                finally
                {
                    if (context.Request.Path == "/" + ScoreImageApi.AiConversionRoute)
                    {
                        StatusCode.TrySetResult(context.Response.StatusCode);
                    }
                }
            });
            next(app);
        };
    }

    private sealed class UnknownLengthContent(byte[] bytes) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(bytes).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private sealed class CancellableConverter : IImageScoreConverter
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<AudiverisReading> ConvertAsync(Stream image, string sourceName, CancellationToken cancellationToken)
        {
            var completion = new TaskCompletionSource<AudiverisReading>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
            Started.SetResult();
            try
            {
                return await completion.Task;
            }
            catch (OperationCanceledException)
            {
                Cancelled.SetResult();
                throw;
            }
        }
    }
}
