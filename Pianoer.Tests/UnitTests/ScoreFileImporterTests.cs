using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Pianoer.Music;
using Pianoer.Scores;
using Pianoer.Web.Importing;

namespace Pianoer.Tests.UnitTests;

public sealed class ScoreFileImporterTests
{
    private const string SealedKey = "CfDJ8-sealed-key";

    [Theory]
    [InlineData("score.pdf")]
    [InlineData("score.PDF")]
    public async Task ReadAsync_Pdf_PostsPdfAndParsesScore(string name)
    {
        var handler = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new AsyncOnlyReadStream(CreateCompressedScore())),
        });
        var importer = new ScoreFileImporter(new HttpClient(handler) { BaseAddress = new Uri("https://localhost/") });
        byte[] pdf = "%PDF-1.7"u8.ToArray();
        await using var source = new MemoryStream(pdf);

        var result = await importer.ReadAsync(source, name);

        Assert.Equal("score", result.Score.Title);
        Assert.Equal("application/pdf", handler.ContentType);
        Assert.Equal(name, handler.SourceName);
        Assert.Equal(pdf, handler.RequestContent);
        Assert.True(ScoreFileImporter.IsRecognizedFile(name));
        Assert.False(ScoreFileImporter.IsImageFile(name));
    }

    /// <summary>A browser refuses a header value outside Latin-1, and the server one outside ASCII.</summary>
    [Theory]
    [InlineData("Życzenie.pdf", false)]
    [InlineData("Für Elise – 100%.pdf", false)]
    [InlineData("Für Elise – 100%.pdf", true)]
    public async Task ReadAsync_NameWithSpecialLetters_SendsItEscaped(string name, bool withAi)
    {
        var handler = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = withAi
                ? JsonContent.Create(new ScoreImageAiResult(ScoreImageAiStatus.NoChanges, CreateCompressedScore(), null,
                    Guid.NewGuid(), null, "Summary", []))
                : new StreamContent(new AsyncOnlyReadStream(CreateCompressedScore())),
        });
        var importer = new ScoreFileImporter(new HttpClient(handler) { BaseAddress = new Uri("https://localhost/") });
        await using var source = new MemoryStream("%PDF-1.7"u8.ToArray());

        string? title = withAi
            ? (await importer.ReadWithAiAsync(source, name, Guid.NewGuid(), SealedKey)).Original?.Score.Title
            : (await importer.ReadAsync(source, name)).Score.Title;

        Assert.Equal(Path.GetFileNameWithoutExtension(name), title);
        Assert.All(handler.SourceName!, letter => Assert.True(char.IsAscii(letter)));
        Assert.Equal(name, Uri.UnescapeDataString(handler.SourceName!));
    }

    [Fact]
    public async Task ReadWithAlternateRecognizerAsync_Pdf_RejectsWithoutRequest()
    {
        var handler = new RecordingHttpMessageHandler(_ => throw new InvalidOperationException());
        var importer = new ScoreFileImporter(new HttpClient(handler) { BaseAddress = new Uri("https://localhost/") });
        await using var source = new MemoryStream("%PDF-1.7"u8.ToArray());

        await Assert.ThrowsAsync<NotSupportedException>(() => importer.ReadWithAlternateRecognizerAsync(source, "score.pdf"));
        Assert.Null(handler.Request);
    }

    [Fact]
    public async Task ReadWithAiAsync_Pdf_PostsPdfAndImportId()
    {
        Guid id = Guid.NewGuid();
        var payload = new ScoreImageAiResult(ScoreImageAiStatus.NoChanges, CreateCompressedScore(), null,
            Guid.NewGuid(), null, "Summary", []);
        var handler = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(payload) });
        var importer = new ScoreFileImporter(new HttpClient(handler) { BaseAddress = new Uri("https://localhost/") });
        await using var source = new MemoryStream("%PDF-1.7"u8.ToArray());
        await importer.ReadWithAiAsync(source, "score.pdf", id, SealedKey);
        Assert.Equal("application/pdf", handler.ContentType);
        Assert.Equal(id.ToString(), handler.Request!.Headers.GetValues(ScoreImageApi.ImportIdHeader).Single());
    }

    [Fact]
    public async Task ReadWithAiAsync_DelayedRefusal_SaysWhy()
    {
        var importer = CreateDelayedImporter(new DelayedAnswer(
            402,
            new() { [ScoreImageApi.AiRefusalHeader] = [nameof(ScoreImageAiRefusal.CreditUsedUp)] },
            []));
        await using var source = new MemoryStream("%PDF-1.7"u8.ToArray());

        var exception = await Assert.ThrowsAsync<AiImportRefusedException>(() =>
            importer.ReadWithAiAsync(source, "score.pdf", Guid.NewGuid(), SealedKey));

        Assert.Equal(ScoreImageAiRefusal.CreditUsedUp, exception.Refusal);
    }

    [Fact]
    public async Task ReadAsync_MusicXml_ParsesLocallyWithoutCallingOmrEndpoint()
    {
        var handler = new RecordingHttpMessageHandler(_ =>
            throw new InvalidOperationException("The OMR endpoint should not be called for MusicXML."));
        var importer = new ScoreFileImporter(new HttpClient(handler)
        {
            BaseAddress = new Uri("https://localhost/"),
        });
        await using var source = new MemoryStream(Encoding.UTF8.GetBytes(CreateScoreXml()));

        var result = await importer.ReadAsync(source, "lesson.musicxml");

        Assert.Equal("lesson", result.Score.Title);
        Assert.Single(Assert.Single(result.Score.Measures).Notes);
        Assert.Empty(result.Warnings);
        Assert.Null(handler.Request);
    }

    [Fact]
    public async Task ReadAsync_MusicXmlWithIgnoredContent_ReturnsTheWarningsWithTheScore()
    {
        var importer = new ScoreFileImporter(new HttpClient(new RecordingHttpMessageHandler(_ =>
            throw new InvalidOperationException("The OMR endpoint should not be called for MusicXML.")))
        {
            BaseAddress = new Uri("https://localhost/"),
        });
        string scoreXml = CreateScoreXml().Replace(
            "<duration>1</duration>",
            "<duration>1</duration><lyric><text>la</text></lyric>",
            StringComparison.Ordinal);
        await using var source = new MemoryStream(Encoding.UTF8.GetBytes(scoreXml));

        var result = await importer.ReadAsync(source, "lesson.musicxml");

        Assert.Single(Assert.Single(result.Score.Measures).Notes);
        Assert.Equal(1, Assert.Single(result.Warnings).Count);
        Assert.Equal("lyric", Assert.Single(result.Warnings).Construct);
    }

    [Fact]
    public async Task ReadAsync_Jpeg_PostsImageAndParsesReturnedMusicXml()
    {
        var handler = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new AsyncOnlyReadStream(CreateCompressedScore())),
        });
        var importer = new ScoreFileImporter(new HttpClient(handler)
        {
            BaseAddress = new Uri("https://localhost/"),
        });
        byte[] imageBytes = [0xff, 0xd8, 0xff, 0xd9];
        await using var source = new MemoryStream(imageBytes);

        var result = await importer.ReadAsync(source, "piano-example.jpg");

        Assert.Equal("piano-example", result.Score.Title);
        Assert.Equal(HttpMethod.Post, handler.Request?.Method);
        Assert.Equal("https://localhost/api/score-images/convert", handler.Request?.RequestUri?.ToString());
        Assert.Equal("image/jpeg", handler.ContentType);
        Assert.Equal("piano-example.jpg", handler.SourceName);
        Assert.Equal(imageBytes, handler.RequestContent);
    }

    [Fact]
    public async Task ReadAsync_RemotePlainHttp_RefusesBeforeSendingImage()
    {
        var handler = new RecordingHttpMessageHandler(_ => throw new InvalidOperationException());
        var importer = new ScoreFileImporter(new HttpClient(handler) { BaseAddress = new Uri("http://192.168.1.20/") });
        using var file = new MemoryStream([1, 2, 3]);

        await Assert.ThrowsAsync<InvalidDataException>(() => importer.ReadAsync(file, "photo.jpg"));
        Assert.Null(handler.Request);
    }

    [Fact]
    public async Task ReadAsync_OmrFailure_ThrowsServerMessage()
    {
        var handler = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
        {
            Content = new StringContent("Audiveris is not installed."),
        });
        var importer = new ScoreFileImporter(new HttpClient(handler)
        {
            BaseAddress = new Uri("https://localhost/"),
        });
        await using var source = new MemoryStream([0x89, 0x50, 0x4e, 0x47]);

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => importer.ReadAsync(source, "score.png"));

        Assert.Equal("Audiveris is not installed.", exception.Message);
    }

    [Fact]
    public async Task ReadAsync_DelayedAnswer_ReadsTheScoreAndItsWarnings()
    {
        var importer = CreateDelayedImporter(new DelayedAnswer(
            200,
            new() { [ScoreImageApi.ImportWarningsHeader] = ["measures 4, 10 may be misread"] },
            CreateCompressedScore()));
        await using var source = new MemoryStream([0x89, 0x50, 0x4e, 0x47]);

        var result = await importer.ReadAsync(source, "score.png");

        Assert.Single(Assert.Single(result.Score.Measures).Notes);
        Assert.Equal("measures 4, 10 may be misread", Assert.Single(result.Warnings).Construct);
    }

    [Fact]
    public async Task ReadAsync_DelayedFailure_ThrowsServerMessage()
    {
        var importer = CreateDelayedImporter(new DelayedAnswer(
            504,
            new() { ["Content-Type"] = ["text/plain; charset=utf-8"] },
            "Image recognition timed out."u8.ToArray()));
        await using var source = new MemoryStream([0x89, 0x50, 0x4e, 0x47]);

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() => importer.ReadAsync(source, "score.png"));

        Assert.Equal("Image recognition timed out.", exception.Message);
    }

    /// <summary>As when the server is switched off or gets a new version during a conversion.</summary>
    [Fact]
    public async Task ReadAsync_DelayedAnswerBreaksOff_ReportsTheServerAsUnreachable()
    {
        var importer = CreateDelayedImporter("     ");
        await using var source = new MemoryStream([0x89, 0x50, 0x4e, 0x47]);

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => importer.ReadAsync(source, "score.png"));

        Assert.Equal(ScoreImportFailure.ServerUnreachableMessage, ScoreImportFailure.Describe(exception));
    }

    // CloudFront answers for a server that is off with 502 or 504. Without a server route it would be 403 or 405.
    [Theory]
    [InlineData(HttpStatusCode.BadGateway, "text/html")]
    [InlineData(HttpStatusCode.GatewayTimeout, "text/html")]
    [InlineData(HttpStatusCode.Forbidden, "text/html")]
    [InlineData(HttpStatusCode.MethodNotAllowed, "text/html")]
    [InlineData(HttpStatusCode.Forbidden, "application/xml")]
    public async Task ReadAsync_NoServerBehindTheSite_SaysItIsSwitchedOff(HttpStatusCode status, string mediaType)
    {
        var importer = CreateHostErrorImporter(status, mediaType);
        await using var source = new MemoryStream([0x89, 0x50, 0x4e, 0x47]);

        var exception = await Assert.ThrowsAsync<ImportUnavailableException>(() => importer.ReadAsync(source, "score.png"));

        Assert.Equal(ImportUnavailableException.SwitchedOff, exception.Message);
    }

    /// <summary>What CloudFront shows when its firewall stops an address with too many requests.</summary>
    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "<HTML><H1>403 ERROR</H1><H2>The request could not be satisfied.</H2>Request blocked. We can't connect.</HTML>")]
    [InlineData(HttpStatusCode.TooManyRequests, "<html>Slow down</html>")]
    public async Task ReadAsync_BlockedByTheFirewall_SaysSo(HttpStatusCode status, string page)
    {
        var importer = CreateHostErrorImporter(status, "text/html", page);
        await using var source = new MemoryStream([0x89, 0x50, 0x4e, 0x47]);

        var exception = await Assert.ThrowsAsync<ImportUnavailableException>(() => importer.ReadAsync(source, "score.png"));

        Assert.Equal(ImportUnavailableException.Blocked, exception.Message);
    }

    [Theory]
    [InlineData("Too many people are waiting.", "Too many people are waiting.")]
    // A server from before the line existed.
    [InlineData("", ImportUnavailableException.Busy)]
    public async Task ReadAsync_ServerRefusesAnotherImport_SaysWhy(string answer, string expected)
    {
        var importer = CreateImporter(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Content = new StringContent(answer) });
        await using var source = new MemoryStream([0x89, 0x50, 0x4e, 0x47]);

        var exception = await Assert.ThrowsAsync<ImportUnavailableException>(() => importer.ReadAsync(source, "score.png"));

        Assert.Equal(expected, exception.Message);
    }

    [Fact]
    public async Task ReadAsync_UploadTookTooLong_SaysSo()
    {
        var importer = CreateImporter(_ => new HttpResponseMessage(HttpStatusCode.RequestTimeout) { Content = new StringContent("The upload took too long.") });
        await using var source = new MemoryStream([0x89, 0x50, 0x4e, 0x47]);

        var exception = await Assert.ThrowsAsync<ImportUnavailableException>(() => importer.ReadAsync(source, "score.png"));

        Assert.Equal("The upload took too long.", exception.Message);
    }

    [Fact]
    public async Task ReadAsync_ServerStopsTheImport_SaysWhy()
    {
        var importer = CreateImporter(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.GatewayTimeout) { Content = new StringContent("Import fewer pages.") };
            response.Headers.Add(ScoreImageApi.ImportStoppedHeader, "true");
            return response;
        });
        await using var source = new MemoryStream("%PDF-"u8.ToArray());

        var exception = await Assert.ThrowsAsync<ImportStoppedException>(() => importer.ReadAsync(source, "score.pdf"));

        Assert.Equal("Import fewer pages.", exception.Message);
    }

    [Fact]
    public async Task Read_WithATicket_TellsTheServerWhichImportAndBrowserItIs()
    {
        var ticket = new ImportTicket(Guid.NewGuid(), Guid.NewGuid());
        var requests = new List<HttpRequestMessage>();
        var importer = CreateImporter(request =>
        {
            requests.Add(request);
            return new HttpResponseMessage(HttpStatusCode.UnprocessableEntity);
        });

        await Assert.ThrowsAsync<InvalidDataException>(() => importer.ReadAsync(Image(), "score.png", ticket));
        await Assert.ThrowsAsync<InvalidDataException>(() => importer.ReadWithAlternateRecognizerAsync(Image(), "score.png", ticket));
        await Assert.ThrowsAsync<InvalidDataException>(() => importer.ReadWithAiAsync(Image(), "score.png", Guid.NewGuid(), SealedKey, ticket));

        Assert.Equal(3, requests.Count);
        Assert.All(requests, request =>
        {
            Assert.Equal(ticket.Id.ToString(), Assert.Single(request.Headers.GetValues(ScoreImageApi.ImportTicketHeader)));
            Assert.Equal(ticket.Browser.ToString(), Assert.Single(request.Headers.GetValues(ScoreImageApi.BrowserIdHeader)));
        });

        static MemoryStream Image() => new([0x89, 0x50, 0x4e, 0x47]);
    }

    [Theory]
    [InlineData(ScoreImageAiStatus.Improved, true)]
    [InlineData(ScoreImageAiStatus.PartiallyImproved, true)]
    [InlineData(ScoreImageAiStatus.NoChanges, false)]
    [InlineData(ScoreImageAiStatus.ImprovementFailed, false)]
    [InlineData(ScoreImageAiStatus.ValidationFailed, false)]
    [InlineData(ScoreImageAiStatus.TimedOut, false)]
    [InlineData(ScoreImageAiStatus.Unavailable, false)]
    [InlineData(ScoreImageAiStatus.PersistenceFailed, false)]
    public async Task ReadWithAiAsync_ResultState_LoadsOnlyReturnedVersions(ScoreImageAiStatus status, bool hasImproved)
    {
        Guid originalId = Guid.NewGuid();
        Guid improvedId = Guid.NewGuid();
        string[] fixes = status == ScoreImageAiStatus.PartiallyImproved ? ["Part P1, measure 3: Remove the slur."] : [];
        var payload = new ScoreImageAiResult(status, CreateCompressedScore("C"), hasImproved ? CreateCompressedScore("D") : null,
            status == ScoreImageAiStatus.PersistenceFailed ? null : originalId, hasImproved ? improvedId : null, "Review summary",
            fixes);
        var handler = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(payload),
        });
        var importer = new ScoreFileImporter(new HttpClient(handler) { BaseAddress = new Uri("https://localhost/") });
        await using var image = new MemoryStream([1, 2, 3]);
        Guid importId = Guid.NewGuid();

        var result = await importer.ReadWithAiAsync(image, "photo.png", importId, SealedKey);

        Assert.Equal(status, result.Status);
        Assert.Equal("photo", result.Original?.Score.Title);
        Assert.Equal(NoteLetter.C, Assert.Single(result.Original!.Score.Measures[0].Notes).Pitch.Letter);
        Assert.Equal(hasImproved ? "photo - AI-improved" : null, result.Improved?.Score.Title);
        Assert.Equal(hasImproved ? NoteLetter.D : null, result.Improved?.Score.Measures[0].Notes.Single().Pitch.Letter);
        Assert.Equal(payload.OriginalId, result.OriginalId);
        Assert.Equal(payload.ImprovedId, result.ImprovedId);
        Assert.Equal(fixes, result.ManualFixes);
        Assert.Equal("https://localhost/api/score-images/convert-with-ai", handler.Request?.RequestUri?.ToString());
        Assert.Equal(importId.ToString(), handler.Request?.Headers.GetValues(ScoreImageApi.ImportIdHeader).Single());
        Assert.Equal(SealedKey, handler.Request?.Headers.GetValues(ScoreImageApi.AiKeyHeader).Single());
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task ReadWithAiAsync_PreviouslyDeleted_LoadsWhicheverVersionRemains(bool hasOriginal, bool hasImproved)
    {
        var payload = new ScoreImageAiResult(ScoreImageAiStatus.PreviouslyDeleted,
            hasOriginal ? CreateCompressedScore("C") : null, hasImproved ? CreateCompressedScore("D") : null,
            hasOriginal ? Guid.NewGuid() : null, hasImproved ? Guid.NewGuid() : null, "A previously saved score version was deleted.",
            []);
        var importer = CreateAiImporter(payload);
        await using var image = new MemoryStream([1]);

        var result = await importer.ReadWithAiAsync(image, "photo.png", Guid.NewGuid(), SealedKey);

        Assert.Equal(ScoreImageAiStatus.PreviouslyDeleted, result.Status);
        Assert.Equal(hasOriginal, result.Original is not null);
        Assert.Equal(hasImproved, result.Improved is not null);
    }

    [Theory]
    [InlineData(ScoreImageAiStatus.Improved, true, false, true, false)]
    [InlineData(ScoreImageAiStatus.Improved, true, true, true, false)]
    [InlineData(ScoreImageAiStatus.PartiallyImproved, true, false, true, false)]
    [InlineData(ScoreImageAiStatus.NoChanges, true, true, true, true)]
    [InlineData(ScoreImageAiStatus.ImprovementFailed, true, false, false, false)]
    [InlineData(ScoreImageAiStatus.ValidationFailed, false, false, true, false)]
    [InlineData(ScoreImageAiStatus.PersistenceFailed, true, false, true, false)]
    [InlineData(ScoreImageAiStatus.PreviouslyDeleted, true, true, true, true)]
    [InlineData(ScoreImageAiStatus.PreviouslyDeleted, true, false, false, false)]
    [InlineData((ScoreImageAiStatus)99, true, false, true, false)]
    public async Task ReadWithAiAsync_InconsistentResponse_RejectsIt(
        ScoreImageAiStatus status, bool hasOriginal, bool hasImproved, bool hasOriginalId, bool hasImprovedId)
    {
        var payload = new ScoreImageAiResult(status,
            hasOriginal ? CreateCompressedScore("C") : null, hasImproved ? CreateCompressedScore("D") : null,
            hasOriginalId ? Guid.NewGuid() : null, hasImprovedId ? Guid.NewGuid() : null, "Summary",
            status == ScoreImageAiStatus.PartiallyImproved ? ["Fix by hand."] : []);
        var importer = CreateAiImporter(payload);
        await using var image = new MemoryStream([1]);

        await Assert.ThrowsAsync<InvalidDataException>(() => importer.ReadWithAiAsync(image, "photo.png", Guid.NewGuid(), SealedKey));
    }

    [Theory]
    [InlineData(" ", false)]
    [InlineData("Summary", true)]
    public async Task ReadWithAiAsync_BlankSummaryOrSharedIds_RejectsIt(string summary, bool sharesIds)
    {
        Guid id = Guid.NewGuid();
        var payload = new ScoreImageAiResult(ScoreImageAiStatus.Improved, CreateCompressedScore("C"), CreateCompressedScore("D"),
            id, sharesIds ? id : Guid.NewGuid(), summary, []);
        var importer = CreateAiImporter(payload);
        await using var image = new MemoryStream([1]);

        await Assert.ThrowsAsync<InvalidDataException>(() => importer.ReadWithAiAsync(image, "photo.png", Guid.NewGuid(), SealedKey));
    }

    [Theory]
    [InlineData(ScoreImageAiStatus.PartiallyImproved, "one", true)]
    [InlineData(ScoreImageAiStatus.ImprovementFailed, "one", true)]
    [InlineData(ScoreImageAiStatus.ImprovementFailed, "none", true)]
    [InlineData(ScoreImageAiStatus.PartiallyImproved, "none", false)]
    [InlineData(ScoreImageAiStatus.PartiallyImproved, "blank", false)]
    [InlineData(ScoreImageAiStatus.PartiallyImproved, "null", false)]
    [InlineData(ScoreImageAiStatus.Improved, "one", false)]
    [InlineData(ScoreImageAiStatus.NoChanges, "one", false)]
    [InlineData(ScoreImageAiStatus.ValidationFailed, "one", false)]
    [InlineData(ScoreImageAiStatus.PersistenceFailed, "one", false)]
    public async Task ReadWithAiAsync_ManualFixes_AreAcceptedOnlyWhereTheStatusAllowsThem(
        ScoreImageAiStatus status, string fixes, bool isConsistent)
    {
        bool hasImproved = status is ScoreImageAiStatus.Improved or ScoreImageAiStatus.PartiallyImproved;
        var payload = new ScoreImageAiResult(status, CreateCompressedScore("C"), hasImproved ? CreateCompressedScore("D") : null,
            status == ScoreImageAiStatus.PersistenceFailed ? null : Guid.NewGuid(), hasImproved ? Guid.NewGuid() : null, "Summary",
            fixes switch { "one" => ["Part P1, measure 1: Remove the triplet."], "blank" => [" "], "null" => null!, _ => [] });
        var importer = CreateAiImporter(payload);
        await using var image = new MemoryStream([1]);

        if (isConsistent)
        {
            Assert.Equal(payload.ManualFixes, (await importer.ReadWithAiAsync(image, "photo.png", Guid.NewGuid(), SealedKey)).ManualFixes);
        }
        else
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => importer.ReadWithAiAsync(image, "photo.png", Guid.NewGuid(), SealedKey));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReadWithAiAsync_ServerReportsMeasures_ListsThemForTheVersionThatOpens(bool hasImproved)
    {
        var payload = new ScoreImageAiResult(hasImproved ? ScoreImageAiStatus.Improved : ScoreImageAiStatus.NoChanges,
            CreateCompressedScore("C"), hasImproved ? CreateCompressedScore("D") : null,
            Guid.NewGuid(), hasImproved ? Guid.NewGuid() : null, "Summary", [])
        {
            ImportWarnings = ["measures 1, 9 may be misread", "measure 8 on page 1 is missing"],
        };
        await using var image = new MemoryStream([1]);

        var result = await CreateAiImporter(payload).ReadWithAiAsync(image, "photo.png", Guid.NewGuid(), SealedKey);

        MusicXmlReadResult opened = hasImproved ? result.Improved! : result.Original!;
        Assert.Equal(payload.ImportWarnings, opened.Warnings.Select(warning => warning.Construct));
        Assert.All(opened.Warnings, warning => Assert.Equal(1, warning.Count));
    }

    [Fact]
    public async Task ReadWithAiAsync_ServerRefuses_ReportsTheStatus()
    {
        var handler = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Conflict));
        var importer = new ScoreFileImporter(new HttpClient(handler) { BaseAddress = new Uri("https://localhost/") });
        await using var image = new MemoryStream([1]);

        var exception = await Assert.ThrowsAsync<InvalidDataException>(() => importer.ReadWithAiAsync(image, "photo.png", Guid.NewGuid(), SealedKey));

        Assert.Contains("409", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ScoreImageAiRefusal.NotSetUp, HttpStatusCode.ServiceUnavailable)]
    [InlineData(ScoreImageAiRefusal.InsecureConnection, HttpStatusCode.Forbidden)]
    [InlineData(ScoreImageAiRefusal.KeyNeeded, HttpStatusCode.Unauthorized)]
    [InlineData(ScoreImageAiRefusal.KeyRejected, HttpStatusCode.Unauthorized)]
    [InlineData(ScoreImageAiRefusal.CreditUsedUp, HttpStatusCode.PaymentRequired)]
    [InlineData(ScoreImageAiRefusal.ProviderUnreachable, HttpStatusCode.BadGateway)]
    public async Task ReadWithAiAsync_ServerRefusesBeforeRecognition_SaysWhy(ScoreImageAiRefusal refusal, HttpStatusCode status)
    {
        var importer = new ScoreFileImporter(new HttpClient(new RecordingHttpMessageHandler(_ => Refusal(refusal, status)))
        {
            BaseAddress = new Uri("https://localhost/"),
        });
        await using var image = new MemoryStream([1]);

        var exception = await Assert.ThrowsAsync<AiImportRefusedException>(() =>
            importer.ReadWithAiAsync(image, "photo.png", Guid.NewGuid(), SealedKey));

        Assert.Equal(refusal, exception.Refusal);
        Assert.False(string.IsNullOrWhiteSpace(exception.Message));
    }

    [Theory]
    [InlineData("http://192.168.1.20:5080/")]
    [InlineData(null)]
    public async Task ReadWithAiAsync_NoHttpsServer_RefusesWithoutSendingTheKey(string? baseAddress)
    {
        var handler = new RecordingHttpMessageHandler(_ => throw new InvalidOperationException("Nothing should be sent."));
        var importer = new ScoreFileImporter(new HttpClient(handler) { BaseAddress = baseAddress is null ? null : new Uri(baseAddress) });
        await using var image = new MemoryStream([1]);

        var exception = await Assert.ThrowsAsync<AiImportRefusedException>(() =>
            importer.ReadWithAiAsync(image, "photo.png", Guid.NewGuid(), SealedKey));

        Assert.Equal(ScoreImageAiRefusal.InsecureConnection, exception.Refusal);
        Assert.Null(handler.Request);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SealAiKeyAsync_AcceptedKey_PostsTheTrimmedKeyWithItsOriginAndLifetime(bool remember)
    {
        var handler = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new ScoreImageAiKey(SealedKey, 4.25m) { Remembered = remember }),
        });
        var importer = new ScoreFileImporter(new HttpClient(handler) { BaseAddress = new Uri("https://localhost/") });

        ScoreImageAiKey sealedKey = await importer.SealAiKeyAsync("  sk-or-v1-abcdef0123456789  ", remember);

        Assert.Equal(new ScoreImageAiKey(SealedKey, 4.25m) { Remembered = remember }, sealedKey);
        Assert.Equal(HttpMethod.Post, handler.Request?.Method);
        Assert.Equal("https://localhost/" + ScoreImageApi.AiKeyRoute, handler.Request?.RequestUri?.ToString());
        Assert.Equal("application/json", handler.ContentType);
        Assert.True(handler.Request!.Options.TryGetValue(
            new HttpRequestOptionsKey<Dictionary<string, object>>("WebAssemblyFetchOptions"), out var fetch));
        Assert.Equal("error", fetch["redirect"]);
        Assert.Equal("same-origin", fetch["mode"]);
        Assert.Equal("strict-origin", fetch["referrerPolicy"]);
        Assert.Equal(new ScoreImageAiKeyRequest("sk-or-v1-abcdef0123456789") { Remember = remember },
            JsonSerializer.Deserialize<ScoreImageAiKeyRequest>(handler.RequestContent, JsonSerializerOptions.Web));
    }

    [Theory]
    [InlineData(ScoreImageAiRefusal.NotSetUp, HttpStatusCode.ServiceUnavailable)]
    [InlineData(ScoreImageAiRefusal.KeyMalformed, HttpStatusCode.BadRequest)]
    [InlineData(ScoreImageAiRefusal.KeyRejected, HttpStatusCode.Unauthorized)]
    [InlineData(ScoreImageAiRefusal.CreditUsedUp, HttpStatusCode.PaymentRequired)]
    [InlineData(ScoreImageAiRefusal.ProviderUnreachable, HttpStatusCode.BadGateway)]
    public async Task SealAiKeyAsync_ServerRefuses_SaysWhy(ScoreImageAiRefusal refusal, HttpStatusCode status)
    {
        var importer = new ScoreFileImporter(new HttpClient(new RecordingHttpMessageHandler(_ => Refusal(refusal, status)))
        {
            BaseAddress = new Uri("https://localhost/"),
        });

        var exception = await Assert.ThrowsAsync<AiImportRefusedException>(() => importer.SealAiKeyAsync("sk-or-v1-abcdef0123456789"));

        Assert.Equal(refusal, exception.Refusal);
    }

    [Fact]
    public async Task SealAiKeyAsync_ServerWithoutTheRoute_ReportsItIsNotSetUp()
    {
        var importer = new ScoreFileImporter(new HttpClient(new RecordingHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.NotFound)))
        {
            BaseAddress = new Uri("https://localhost/"),
        });

        var exception = await Assert.ThrowsAsync<AiImportRefusedException>(() => importer.SealAiKeyAsync("sk-or-v1-abcdef0123456789"));

        Assert.Equal(ScoreImageAiRefusal.NotSetUp, exception.Refusal);
    }

    [Fact]
    public async Task SealAiKeyAsync_ServerSwitchedOff_SaysSo()
    {
        var importer = CreateHostErrorImporter(HttpStatusCode.GatewayTimeout, "text/html");

        await Assert.ThrowsAsync<ImportUnavailableException>(() => importer.SealAiKeyAsync("sk-or-v1-key"));
    }

    [Fact]
    public async Task SealAiKeyAsync_PlainHttpServer_NeverSendsTheKey()
    {
        var handler = new RecordingHttpMessageHandler(_ => throw new InvalidOperationException("Nothing should be sent."));
        var importer = new ScoreFileImporter(new HttpClient(handler) { BaseAddress = new Uri("http://192.168.1.20:5080/") });

        var exception = await Assert.ThrowsAsync<AiImportRefusedException>(() => importer.SealAiKeyAsync("sk-or-v1-abcdef0123456789"));

        Assert.Equal(ScoreImageAiRefusal.InsecureConnection, exception.Refusal);
        Assert.Null(handler.Request);
    }

    [Fact]
    public async Task ReadWithAlternateRecognizerAsync_Png_PostsToTheAlternateRoute()
    {
        var handler = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new AsyncOnlyReadStream(CreateCompressedScore())),
        });
        var importer = new ScoreFileImporter(new HttpClient(handler)
        {
            BaseAddress = new Uri("https://localhost/"),
        });
        byte[] imageBytes = [0x89, 0x50, 0x4e, 0x47];
        await using var source = new MemoryStream(imageBytes);

        var result = await importer.ReadWithAlternateRecognizerAsync(source, "photo.png");

        Assert.Equal("photo", result.Score.Title);
        Assert.Equal(HttpMethod.Post, handler.Request?.Method);
        Assert.Equal("https://localhost/api/score-images/convert-alternate", handler.Request?.RequestUri?.ToString());
        Assert.Equal("image/png", handler.ContentType);
        Assert.Equal("photo.png", handler.SourceName);
        Assert.Equal(imageBytes, handler.RequestContent);
    }

    [Fact]
    public async Task ReadWithAlternateRecognizerAsync_ServerReportsMeasures_ListsThemAfterTheRecognizerNotice()
    {
        var handler = new RecordingHttpMessageHandler(_ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new AsyncOnlyReadStream(CreateCompressedScore())),
            };
            response.Headers.Add(ScoreImageApi.ImportWarningsHeader, "measures 1, 9 may be misread|another note");
            return response;
        });
        var importer = new ScoreFileImporter(new HttpClient(handler)
        {
            BaseAddress = new Uri("https://localhost/"),
        });
        await using var source = new MemoryStream([0xff, 0xd8, 0xff, 0xd9]);

        var result = await importer.ReadWithAlternateRecognizerAsync(source, "photo.jpg");

        Assert.Equal(
            [ScoreFileImporter.AlternateRecognizerWarning, "measures 1, 9 may be misread", "another note"],
            result.Warnings.Select(warning => warning.Construct));
    }

    [Fact]
    public async Task ReadWithAlternateRecognizerAsync_ServerReportsNothing_StillNamesTheAlternateRecognizer()
    {
        var handler = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new AsyncOnlyReadStream(CreateCompressedScore())),
        });
        var importer = new ScoreFileImporter(new HttpClient(handler)
        {
            BaseAddress = new Uri("https://localhost/"),
        });
        await using var source = new MemoryStream([0xff, 0xd8, 0xff, 0xd9]);

        var result = await importer.ReadWithAlternateRecognizerAsync(source, "photo.jpg");

        var warning = Assert.Single(result.Warnings);
        Assert.Equal(ScoreFileImporter.AlternateRecognizerWarning, warning.Construct);
        Assert.Equal(1, warning.Count);
    }

    [Fact]
    public async Task ReadWithAlternateRecognizerAsync_AlternateUnavailable_ThrowsServerMessage()
    {
        var handler = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
        {
            Content = new StringContent("The alternate recognizer is not set up."),
        });
        var importer = new ScoreFileImporter(new HttpClient(handler)
        {
            BaseAddress = new Uri("https://localhost/"),
        });
        await using var source = new MemoryStream([0x89, 0x50, 0x4e, 0x47]);

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => importer.ReadWithAlternateRecognizerAsync(source, "score.png"));

        Assert.Equal("The alternate recognizer is not set up.", exception.Message);
    }

    [Fact]
    public async Task ReadWithAlternateRecognizerAsync_MusicXmlFile_ThrowsWithoutCallingTheServer()
    {
        var handler = new RecordingHttpMessageHandler(_ =>
            throw new InvalidOperationException("The OMR endpoint should not be called for MusicXML."));
        var importer = new ScoreFileImporter(new HttpClient(handler)
        {
            BaseAddress = new Uri("https://localhost/"),
        });
        await using var source = new MemoryStream(Encoding.UTF8.GetBytes(CreateScoreXml()));

        await Assert.ThrowsAsync<NotSupportedException>(
            () => importer.ReadWithAlternateRecognizerAsync(source, "lesson.musicxml"));

        Assert.Null(handler.Request);
    }

    [Theory]
    [InlineData("photo.jpg", true)]
    [InlineData("photo.JPEG", true)]
    [InlineData("photo.png", true)]
    [InlineData("lesson.mxl", false)]
    [InlineData("lesson.musicxml", false)]
    [InlineData("photo.gif", false)]
    [InlineData("photo", false)]
    public void IsImageFile_FileName_MatchesTheImagesTheServerRecognizes(string sourceName, bool expected)
    {
        Assert.Equal(expected, ScoreFileImporter.IsImageFile(sourceName));
    }

    private static string CreateScoreXml(string step = "C") => $"""
        <score-partwise>
          <part-list><score-part id="P1"><part-name /></score-part></part-list>
          <part id="P1">
            <measure number="1">
              <attributes><divisions>1</divisions></attributes>
              <note>
                <pitch><step>{step}</step><octave>4</octave></pitch>
                <duration>1</duration><type>quarter</type>
              </note>
            </measure>
          </part>
        </score-partwise>
        """;

    private static ScoreFileImporter CreateDelayedImporter(DelayedAnswer answer) =>
        CreateDelayedImporter("     " + JsonSerializer.Serialize(answer, JsonSerializerOptions.Web));

    private static ScoreFileImporter CreateDelayedImporter(string body) =>
        new(new HttpClient(new RecordingHttpMessageHandler(request =>
        {
            Assert.True(request.Headers.Contains(ScoreImageApi.AllowDelayedAnswerHeader));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, DelayedAnswer.MediaType),
            };
        }))
        {
            BaseAddress = new Uri("https://localhost/"),
        });

    // What serves the published files answers the app's POSTs with an error page of its own when no server does.
    private static ScoreFileImporter CreateHostErrorImporter(
        HttpStatusCode status, string mediaType, string page = "<HTML><H1>504 ERROR</H1></HTML>") =>
        CreateImporter(_ => new HttpResponseMessage(status) { Content = new StringContent(page, Encoding.UTF8, mediaType) });

    private static ScoreFileImporter CreateImporter(Func<HttpRequestMessage, HttpResponseMessage> answer) =>
        new(new HttpClient(new RecordingHttpMessageHandler(answer)) { BaseAddress = new Uri("https://d111111abcdef8.cloudfront.net/") });

    private static HttpResponseMessage Refusal(ScoreImageAiRefusal refusal, HttpStatusCode status) => new(status)
    {
        Headers = { { ScoreImageApi.AiRefusalHeader, refusal.ToString() } },
        Content = new StringContent("Refused.", Encoding.UTF8, "text/plain"),
    };

    private static ScoreFileImporter CreateAiImporter(ScoreImageAiResult payload) =>
        new(new HttpClient(new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(payload),
        }))
        {
            BaseAddress = new Uri("https://localhost/"),
        });

    private static byte[] CreateCompressedScore(string step = "C")
    {
        const string containerXml = """
            <container>
              <rootfiles>
                <rootfile full-path="score.xml" media-type="application/vnd.recordare.musicxml+xml" />
              </rootfiles>
            </container>
            """;
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(archive, "META-INF/container.xml", containerXml);
            WriteEntry(archive, "score.xml", CreateScoreXml(step));
        }

        return stream.ToArray();
    }

    private static void WriteEntry(ZipArchive archive, string name, string contents)
    {
        var entry = archive.CreateEntry(name);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(contents);
    }

    private sealed class RecordingHttpMessageHandler(
        Func<HttpRequestMessage, HttpResponseMessage> responseFactory) : HttpMessageHandler
    {
        internal HttpRequestMessage? Request { get; private set; }

        internal byte[]? RequestContent { get; private set; }

        internal string? ContentType { get; private set; }

        internal string? SourceName { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Request = request;
            ContentType = request.Content?.Headers.ContentType?.MediaType;
            SourceName = request.Headers.TryGetValues("X-PianoMapper-Source-Name", out var values)
                ? Assert.Single(values)
                : null;
            RequestContent = request.Content is null
                ? null
                : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            return responseFactory(request);
        }
    }

    private sealed class AsyncOnlyReadStream(byte[] contents) : Stream
    {
        private readonly MemoryStream inner = new(contents, writable: false);

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => inner.Length;

        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new InvalidOperationException("Synchronous reads are not supported.");

        public override Task<int> ReadAsync(
            byte[] buffer,
            int offset,
            int count,
            CancellationToken cancellationToken) =>
            inner.ReadAsync(buffer, offset, count, cancellationToken);

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default) =>
            inner.ReadAsync(buffer, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync();
            GC.SuppressFinalize(this);
        }
    }
}
