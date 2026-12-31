using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Pianoer.Scores;
using Pianoer.Server.Omr;
using Pianoer.Tests.UnitTests;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace Pianoer.Tests.IntegrationTests;

public sealed class ScoreUploadTests : IAsyncLifetime
{
    private const string Standard = "api/score-images/convert";
    private readonly PianoerServerFactory factory = new("Host=localhost;Database=unused");
    private readonly RecordingRunner runner = new();
    private HttpClient client = null!;

    public Task InitializeAsync()
    {
        client = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Omr:OemerExecutable", "test-oemer");
            builder.ConfigureTestServices(services => services.AddSingleton<IAudiverisProcessRunner>(runner));
        }).CreateClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        client.Dispose();
        await factory.DisposeAsync();
    }

    [Fact]
    public async Task Get_PickerPage_BlocksThirdPartyScriptsAndFraming()
    {
        using var response = await client.GetAsync("/");
        string policy = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("script-src 'self' 'wasm-unsafe-eval';", policy);
        Assert.Contains("frame-ancestors 'none'", policy);
        Assert.DoesNotContain("<script>", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData(Standard, "photo.png", "image/jpeg")]
    [InlineData(Standard, "../photo.png", "image/png")]
    [InlineData(Standard, "photo.png", "text/plain")]
    [InlineData(ScoreImageApi.AlternateConversionRoute, "photo.gif", "image/png")]
    [InlineData(ScoreImageApi.AlternateConversionRoute, "photo.jpg", "image/png")]
    [InlineData(ScoreImageApi.AlternateConversionRoute, ".png", "image/png")]
    [InlineData(Standard, "..%2Fphoto.png", "image/png")]
    [InlineData(Standard, "C%3A%5Cphoto.png", "image/png")]
    [InlineData(Standard, "photo%0A.png", "image/png")]
    [InlineData(Standard, "photo.png%00.gif", "image/png")]
    public async Task Convert_InvalidNameOrMediaType_RejectsBeforeRecognition(string route, string name, string mediaType)
    {
        using var request = Request(route, name, mediaType);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(runner.Started);
    }

    /// <summary>The app escapes the name. A page cached before it did so still sends plain ASCII names as they are.</summary>
    [Theory]
    [InlineData("%C5%BByczenie%20%E2%80%93%20100%25.png", "Życzenie – 100%.png")]
    [InlineData("My photo (100% done).png", "My photo (100% done).png")]
    public async Task ReadAsync_EscapedOrPlainName_KnowsTheRealName(string sent, string name)
    {
        var request = new DefaultHttpContext().Request;
        request.Headers[ScoreImageApi.SourceNameHeader] = sent;
        request.ContentType = "image/png";
        request.Body = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", "clean.png"));

        ScoreUpload upload = await ScoreUpload.ReadAsync(request, CancellationToken.None);

        Assert.Equal(name, upload.Name);
    }

    [Theory]
    [InlineData(250, true)]
    [InlineData(252, false)]
    public async Task ReadAsync_LongName_IsMeasuredUnescaped(int letters, bool isAccepted)
    {
        var request = new DefaultHttpContext().Request;
        request.Headers[ScoreImageApi.SourceNameHeader] = Uri.EscapeDataString(new string('ż', letters) + ".png");
        request.ContentType = "image/png";
        request.Body = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", "clean.png"));

        var exception = await Record.ExceptionAsync(() => ScoreUpload.ReadAsync(request, CancellationToken.None));

        Assert.Equal(isAccepted, exception is null);
    }

    [Theory]
    [InlineData(Standard)]
    [InlineData(ScoreImageApi.AlternateConversionRoute)]
    [InlineData(ScoreImageApi.AiKeyRoute)]
    [InlineData(ScoreImageApi.AiConversionRoute)]
    public async Task Post_CrossOriginBrowserRequest_RefusesBeforeProcessing(string route)
    {
        using var request = Request(route);
        request.Headers.Add("Origin", "https://other.example");
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.False(runner.Started);
    }

    [Theory]
    [InlineData(Standard)]
    [InlineData(ScoreImageApi.AlternateConversionRoute)]
    public async Task Convert_DecoderFormatDoesNotMatchName_RefusesBeforeRecognition(string route)
    {
        using var request = Request(route, "photo.jpg", "image/jpeg");
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.False(runner.Started);
    }

    [Theory]
    [InlineData(Standard)]
    [InlineData(ScoreImageApi.AlternateConversionRoute)]
    public async Task Convert_RecognizerFails_KeepsDiagnosticsPrivate(string route)
    {
        using var request = Request(route);
        using var response = await client.SendAsync(request);
        Assert.True(runner.Started);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.DoesNotContain("private diagnostic", await response.Content.ReadAsStringAsync());
        Assert.DoesNotContain(factory.Logs.Entries, entry => entry.FullText.Contains("private diagnostic"));
    }

    [Theory]
    [InlineData(Standard, false)]
    [InlineData(Standard, true)]
    [InlineData(ScoreImageApi.AlternateConversionRoute, false)]
    [InlineData(ScoreImageApi.AlternateConversionRoute, true)]
    public async Task Convert_NonMusicPictureEvenWithStaffLines_RefusesBeforeRecognition(string route, bool withMusic)
    {
        using var image = withMusic ? ScorePhotoGeometryTests.CreatePage(false) : new Image<L8>(640, 520, new L8(255));
        for (int y = 0; y < 150; y++)
        for (int x = 0; x < 170; x++)
        {
            image[x, y] = new L8((byte)(30 + x));
        }

        using var buffer = new MemoryStream();
        await image.SaveAsPngAsync(buffer);
        using var request = Request(route, bytes: buffer.ToArray());
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.False(runner.Started);
        Assert.True(response.Headers.Contains("X-PianoMapper-Upload-Rejected"));
    }

    [Theory]
    [InlineData("clean.png")]
    [InlineData("dense.png")]
    [InlineData("clean-blurred.png")]
    [InlineData("dense-blurred.png")]
    public async Task Convert_RealSheetMusic_PassesScreening(string fixture)
    {
        using var request = Request(Standard, bytes: File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", fixture)));
        using var response = await client.SendAsync(request);
        Assert.True(runner.Started);
    }

    [Theory]
    [InlineData(Standard, 1)]
    [InlineData(Standard, 2)]
    [InlineData(ScoreImageApi.AlternateConversionRoute, 2)]
    public async Task Convert_MelodyOnSingleStaves_PassesScreening(string route, int lines)
    {
        using var image = ScorePhotoGeometryTests.CreateMelody(lines);
        using var buffer = new MemoryStream();
        await image.SaveAsPngAsync(buffer);
        using var request = Request(route, bytes: buffer.ToArray());
        using var response = await client.SendAsync(request);

        Assert.True(runner.Started);
        Assert.False(response.Headers.Contains(ScoreImageApi.UploadRejectedHeader));
    }

    [Fact]
    public async Task Convert_Table_RefusesBeforeRecognition()
    {
        using var image = new Image<L8>(640, 520, new L8(255));
        for (int y = 60; y <= 340; y++)
        for (int x = 50; x <= 590; x++)
        {
            if (y % 20 == 0 || (x - 50) % 90 == 0) image[x, y] = new L8(0);
        }

        using var buffer = new MemoryStream();
        await image.SaveAsPngAsync(buffer);
        using var request = Request(Standard, bytes: buffer.ToArray());
        using var response = await client.SendAsync(request);

        Assert.False(runner.Started);
        Assert.True(response.Headers.Contains(ScoreImageApi.UploadRejectedHeader));
    }

    [Fact]
    public async Task Convert_TrailingContentAfterPng_RefusesBeforeRecognition()
    {
        byte[] image = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", "clean.png"));
        using var request = Request(Standard, bytes: [.. image, .. "extra payload"u8]);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.False(runner.Started);
    }

    [Fact]
    public async Task Convert_ExcessiveWidth_RefusesBeforeRecognition()
    {
        using var image = new Image<L8>(16000, 128, new L8(255));
        using var buffer = new MemoryStream();
        await image.SaveAsPngAsync(buffer);
        using var request = Request(Standard, bytes: buffer.ToArray());
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.False(runner.Started);
        Assert.True(response.Headers.Contains(ScoreImageApi.UploadRejectedHeader));
    }

    [Fact]
    public async Task Convert_UnexpectedProcessorError_RespondsWithoutExceptionOrHeaders()
    {
        runner.Failure = new InvalidOperationException("private diagnostic");
        using var request = Request(Standard);
        request.Headers.Add(ScoreImageApi.AiKeyHeader, "secret-test-token");
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain("private diagnostic", await response.Content.ReadAsStringAsync());
        Assert.DoesNotContain("secret-test-token", await response.Content.ReadAsStringAsync());
    }

    private static HttpRequestMessage Request(string route, string name = "page.png", string mediaType = "image/png",
        byte[]? bytes = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, route)
        {
            Content = new ByteArrayContent(bytes ?? File.ReadAllBytes(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", "clean.png"))),
        };
        request.Headers.Add(ScoreImageApi.SourceNameHeader, name);
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        return request;
    }

    private sealed class RecordingRunner : IAudiverisProcessRunner
    {
        internal Exception? Failure { get; set; }
        internal bool Started { get; private set; }

        public Task<AudiverisProcessResult> RunAsync(AudiverisCommand command, TimeSpan timeout, CancellationToken cancellationToken)
        {
            Started = true;
            if (Failure is not null) throw Failure;
            return Task.FromResult(new AudiverisProcessResult(1, "private diagnostic"));
        }
    }
}
