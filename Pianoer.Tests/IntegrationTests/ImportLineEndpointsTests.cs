using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Pianoer.Scores;
using Pianoer.Server.Omr;

namespace Pianoer.Tests.IntegrationTests;

/// <summary>
/// The line for image and PDF import, as several visitors behind a proxy see it. The server listens on a real port, because
/// visitors who leave close their connection. No database and no recognizer: a conversion lasts until the test ends it.
/// </summary>
public sealed class ImportLineEndpointsTests : IAsyncLifetime
{
    private const string ProxySecret = "the proxy's secret";
    private const string UnreachableDatabase =
        "Host=127.0.0.1;Port=1;Database=pianomapper;Username=pianomapper;Password=unused;Timeout=1";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    // Shorter than the line waits for a silent page, so that only the limit under test ends an import.
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(60);

    private readonly PianoerServerFactory factory = new(UnreachableDatabase);
    private readonly HeldConverter converter = new();
    private readonly FakeTimeProvider time = new();
    private HttpClient client = null!;

    public Task InitializeAsync()
    {
        var server = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ScoreImports:ProxySecret", ProxySecret);
            builder.UseSetting("ScoreImports:PerAddress", "3");
            builder.UseSetting("ScoreImports:Waiting", "2");
            builder.UseSetting("ScoreImports:TimeLimitSeconds", $"{TimeLimit.TotalSeconds}");
            builder.UseSetting("ScoreImports:UploadTimeLimitSeconds", $"{TimeLimit.TotalSeconds}");
            builder.UseSetting("FORWARDEDHEADERS_ENABLED", "true");
            builder.UseSetting("ForwardedHeaders:ForwardedHeaders", "XForwardedProto");
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IImageScoreConverter>(converter);
                services.AddSingleton<IPdfPageRenderer>(new OnePageRenderer());
                services.AddSingleton<TimeProvider>(time);
            });
        });
        // UseKestrel(port: 0) would take port 5000, which only one test class can have at a time.
        server.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
        server.StartServer();
        // Unlike the factory's own client, this one sends a file while it reads it.
        client = new HttpClient { BaseAddress = server.ClientOptions.BaseAddress };
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        client.Dispose();
        await factory.DisposeAsync();
    }

    [Fact]
    public async Task Convert_OneVisitorSendsSeveral_AnotherVisitorIsServedNext()
    {
        var first = await SendAsync("busy 1", "192.0.2.1");
        await converter.StartedAsync("busy 1");
        var second = await SendAsync("busy 2", "192.0.2.1");
        await WaitForPlaceAsync(second, 0);
        var other = await SendAsync("other", "192.0.2.2");
        await WaitForPlaceAsync(other, 0);
        await WaitForPlaceAsync(second, 1);

        converter.Finish("busy 1");

        await converter.StartedAsync("other");
        await WaitForPlaceAsync(other, null);
        await WaitForPlaceAsync(second, 0);
        converter.Finish("other");
        await converter.StartedAsync("busy 2");
        converter.Finish("busy 2");
        foreach (var import in new[] { first, second, other })
        {
            using var response = await import.Answer;
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task Convert_PdfsRunAndWait_AnImageStartsAtOnce()
    {
        await SendAsync("long.pdf", "192.0.2.1");
        await converter.StartedAsync("long");
        var second = await SendAsync("second.pdf", "192.0.2.2");
        await WaitForPlaceAsync(second, 0);
        var third = await SendAsync("third.pdf", "192.0.2.3");
        await WaitForPlaceAsync(third, 1);

        var image = await SendAsync("image", "192.0.2.4");

        await converter.StartedAsync("image");
        await WaitForPlaceAsync(third, 1);
        converter.Finish("image");
        using var response = await image.Answer;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("slow.png", "smaller part of the page")]
    [InlineData("slow.pdf", "fewer pages")]
    public async Task Convert_LongerThanTheTimeLimit_SaysWhatToDoAndLetsTheNextOneStart(string name, string advice)
    {
        var slow = await SendAsync(name, "192.0.2.1");
        await converter.StartedAsync("slow");
        var next = await SendAsync(name.Replace("slow", "next", StringComparison.Ordinal), "192.0.2.2");
        await WaitForPlaceAsync(next, 0);

        time.Advance(TimeLimit);

        using var response = await slow.Answer.WaitAsync(Patience);
        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
        Assert.True(response.Headers.Contains(ScoreImageApi.ImportStoppedHeader));
        Assert.Contains(advice, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        await converter.StartedAsync("next");
        converter.Finish("next");
        using var served = await next.Answer;
        Assert.Equal(HttpStatusCode.OK, served.StatusCode);
    }

    [Theory]
    [InlineData("dense.png", "smaller part of the page")]
    [InlineData("dense.pdf", "fewer pages")]
    public async Task Convert_NeedsTooMuchMemory_SaysWhatToDo(string name, string advice)
    {
        converter.Fail("dense", new ImportStoppedException(ImportLimit.Memory));

        using var response = await (await SendAsync(name, "192.0.2.1")).Answer;

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.True(response.Headers.Contains(ScoreImageApi.ImportStoppedHeader));
        string message = await response.Content.ReadAsStringAsync();
        Assert.Contains("memory", message, StringComparison.Ordinal);
        Assert.Contains(advice, message, StringComparison.Ordinal);
    }

    // The limit of a single reading, which the alternate recognizer doesn't share: the app may still offer that one.
    [Fact]
    public async Task Convert_ReadingTimesOut_IsNoImportThatWasStopped()
    {
        converter.Fail("slow", new TimeoutException());

        using var response = await (await SendAsync("slow", "192.0.2.1")).Answer;

        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
        Assert.False(response.Headers.Contains(ScoreImageApi.ImportStoppedHeader));
        Assert.Contains("took too long", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    // Written by hand, because HttpClient reads no answer before it has sent the whole file. Browsers do.
    [Fact]
    public async Task Convert_FileTakesTooLongToArrive_SaysSo()
    {
        using var connection = new TcpClient();
        await connection.ConnectAsync(IPAddress.Loopback, client.BaseAddress!.Port);
        await connection.GetStream().WriteAsync(Encoding.ASCII.GetBytes($"""
            POST /api/score-images/convert HTTP/1.1
            Host: localhost
            Content-Type: image/png
            Content-Length: 100000
            {ScoreImageApi.SourceNameHeader}: slow.png
            {ScoreImageApi.ProxySecretHeader}: {ProxySecret}
            {ScoreImageApi.VisitorAddressHeader}: 192.0.2.1

            the first bytes
            """.ReplaceLineEndings("\r\n")));
        using var reader = new StreamReader(connection.GetStream());
        Task<string> answer = ReadAnswerAsync(reader);

        // The upload's own clock may not run yet the first time.
        for (int attempt = 0; attempt < 200 && !answer.IsCompleted; attempt++)
        {
            time.Advance(TimeLimit);
            await Task.WhenAny(answer, Task.Delay(TimeSpan.FromMilliseconds(20)));
        }

        string response = await answer.WaitAsync(Patience);
        Assert.StartsWith("HTTP/1.1 408 ", response, StringComparison.Ordinal);
        Assert.Contains("upload took too long", response, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Convert_TwoSlowUploads_BlockNobody()
    {
        using var stalled = new CancellationTokenSource();
        Task[] uploads = [.. new[] { "192.0.2.1", "192.0.2.2" }.Select(async address =>
        {
            using var request = CreateRequest("slow", address, new StalledContent());
            using var response = await client.SendAsync(request, stalled.Token);
        })];
        await StalledContent.WaitForAsync(2);

        var quick = await SendAsync("quick", "192.0.2.3");

        await converter.StartedAsync("quick");
        converter.Finish("quick");
        using var response = await quick.Answer.WaitAsync(Patience);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await stalled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Task.WhenAll(uploads));
    }

    [Theory]
    [InlineData(ScoreImageApi.RestoreAiKeyRoute, HttpStatusCode.NoContent)]
    [InlineData(ScoreImageApi.AiKeyRoute, HttpStatusCode.ServiceUnavailable)]
    public async Task KeyRequest_WhileTheLineIsFull_IsAnswered(string route, HttpStatusCode expected)
    {
        await FillLineAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, route);
        AddProxyHeaders(request, "192.0.2.1");
        request.Headers.Add(ScoreImageApi.AiKeyHeader, ScoreImageApi.RestoreAiKeyHeaderValue);

        using var response = await client.SendAsync(request);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Convert_FullLine_SaysSo()
    {
        await FillLineAsync();
        using var request = CreateRequest("late", "192.0.2.9", await ReadFixtureAsync("clean.png"));

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Too many people are waiting", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RefuseAsync_BrowserStillSends_ReadsTheFileToItsEnd()
    {
        var context = new DefaultHttpContext();
        context.Request.Body = new MemoryStream(new byte[300_000]);

        await ImportLineEndpoints.RefuseAsync(context.Request, new ImportRefusedException("Not now."));

        Assert.Equal(context.Request.Body.Length, context.Request.Body.Position);
    }

    [Theory]
    [InlineData(true)]
    // Through a proxy that does not pass on that the visitor closed the connection.
    [InlineData(false)]
    public async Task Convert_VisitorLeaves_FreesThePlace(bool closesConnection)
    {
        var leaving = await SendAsync("leaving", "192.0.2.1");
        await converter.StartedAsync("leaving");
        await SendAsync("next", "192.0.2.2");

        if (closesConnection)
        {
            await leaving.Cancellation.CancelAsync();
        }
        else
        {
            using var leave = new HttpRequestMessage(HttpMethod.Post, $"{ScoreImageApi.ImportLineRoute}/{leaving.Ticket}/leave");
            AddProxyHeaders(leave, "192.0.2.1");
            using var response = await client.SendAsync(leave);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        await converter.StartedAsync("next");
        await Assert.ThrowsAnyAsync<Exception>(() => leaving.Answer);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("a guess")]
    public async Task Convert_NotThroughTheProxy_IsForbidden(string? secret)
    {
        using var request = CreateRequest("photo", "192.0.2.1", await ReadFixtureAsync("clean.png"));
        request.Headers.Remove(ScoreImageApi.ProxySecretHeader);
        if (secret is not null)
        {
            request.Headers.Add(ScoreImageApi.ProxySecretHeader, secret);
        }

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Convert_OlderPage_WaitsForItsScoreAsBefore()
    {
        await FillLineAsync(waiting: 1);
        using var request = CreateRequest("older", "192.0.2.9", await ReadFixtureAsync("clean.png"));

        Task<HttpResponseMessage> answer = client.SendAsync(request);
        converter.Finish("running");
        converter.Finish("waiting 1");
        await converter.StartedAsync("older");
        converter.Finish("older");

        using var response = await answer;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task FillLineAsync(int waiting = 2)
    {
        await SendAsync("running", "192.0.2.1");
        await converter.StartedAsync("running");
        for (int number = 1; number <= waiting; number++)
        {
            await WaitForPlaceAsync(await SendAsync($"waiting {number}", $"192.0.2.{number + 1}"), number - 1);
        }
    }

    /// <param name="name">Without an extension, it is an image.</param>
    private async Task<Import> SendAsync(string name, string address)
    {
        var ticket = Guid.NewGuid();
        var cancellation = new CancellationTokenSource();
        var request = CreateRequest(name, address, await ReadFixtureAsync(IsPdf(name) ? "clean.pdf" : "clean.png"));
        request.Headers.Add(ScoreImageApi.BrowserIdHeader, Guid.NewGuid().ToString());
        request.Headers.Add(ScoreImageApi.ImportTicketHeader, ticket.ToString());
        return new Import(ticket, address, client.SendAsync(request, cancellation.Token), cancellation);
    }

    private async Task WaitForPlaceAsync(Import import, int? expected)
    {
        int? ahead = -1;
        for (int attempt = 0; attempt < 200 && ahead != expected; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20));
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{ScoreImageApi.ImportLineRoute}/{import.Ticket}");
            AddProxyHeaders(request, import.Address);
            using var response = await client.SendAsync(request);
            ahead = (await response.Content.ReadFromJsonAsync<ImportLinePosition>())!.Ahead;
        }

        Assert.Equal(expected, ahead);
    }

    /// <summary>
    /// Reads to the end of the answer, not of the connection. With the file still incomplete, the server may close that with a
    /// reset, and reading on would then fail although the answer is there.
    /// </summary>
    private static async Task<string> ReadAnswerAsync(StreamReader reader)
    {
        const string contentLength = "Content-Length: ";
        var answer = new StringBuilder();
        int length = 0;
        while (await reader.ReadLineAsync() is { Length: > 0 } line)
        {
            answer.AppendLine(line);
            if (line.StartsWith(contentLength, StringComparison.OrdinalIgnoreCase))
            {
                length = int.Parse(line.AsSpan(contentLength.Length), CultureInfo.InvariantCulture);
            }
        }

        char[] body = new char[length];
        int count = await reader.ReadBlockAsync(body);
        return answer.Append(body, 0, count).ToString();
    }

    private static HttpRequestMessage CreateRequest(string name, string address, HttpContent content)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/score-images/convert") { Content = content };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(IsPdf(name) ? ScoreImageApi.PdfMediaType : "image/png");
        request.Headers.Add(ScoreImageApi.SourceNameHeader, Path.HasExtension(name) ? name : name + ".png");
        AddProxyHeaders(request, address);
        return request;
    }

    private static void AddProxyHeaders(HttpRequestMessage request, string address)
    {
        request.Headers.Add(ScoreImageApi.ProxySecretHeader, ProxySecret);
        request.Headers.Add(ScoreImageApi.VisitorAddressHeader, address);
        request.Headers.Add("X-Forwarded-Proto", "https");
    }

    private static bool IsPdf(string name) => Path.GetExtension(name) == ".pdf";

    private static async Task<ByteArrayContent> ReadFixtureAsync(string name) =>
        new(await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", name)));

    private sealed record Import(Guid Ticket, string Address, Task<HttpResponseMessage> Answer, CancellationTokenSource Cancellation);

    /// <summary>A file that never arrives in full.</summary>
    private sealed class StalledContent : HttpContent
    {
        private static readonly Channel<bool> Started = Channel.CreateUnbounded<bool>();

        internal static async Task WaitForAsync(int count)
        {
            for (int i = 0; i < count; i++)
            {
                await Started.Reader.ReadAsync().AsTask().WaitAsync(Patience);
            }
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
        {
            await stream.WriteAsync(new byte[1000], cancellationToken);
            await stream.FlushAsync(cancellationToken);
            await Started.Writer.WriteAsync(true, cancellationToken);
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 100_000;
            return true;
        }
    }

    private sealed class OnePageRenderer : IPdfPageRenderer
    {
        public async Task<IReadOnlyList<byte[]>> RenderAsync(byte[] pdf, CancellationToken cancellationToken) =>
            [await (await ReadFixtureAsync("clean.png")).ReadAsByteArrayAsync(cancellationToken)];
    }

    private sealed class HeldConverter : IImageScoreConverter
    {
        private readonly ConcurrentDictionary<string, TaskCompletionSource> started = new();
        private readonly ConcurrentDictionary<string, TaskCompletionSource> finished = new();

        internal Task StartedAsync(string name) => Source(started, name).Task.WaitAsync(Patience);

        internal void Finish(string name) => Source(finished, name).TrySetResult();

        internal void Fail(string name, Exception exception) => Source(finished, name).TrySetException(exception);

        public async Task<AudiverisReading> ConvertAsync(
            Stream image, string sourceName, CancellationToken turn, CancellationToken cancellationToken)
        {
            string name = Path.GetFileNameWithoutExtension(sourceName);
            Source(started, name).TrySetResult();
            await Source(finished, name).Task.WaitAsync(turn);
            return new AudiverisReading(await File.ReadAllBytesAsync(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", "clean-audiveris.mxl"), cancellationToken), string.Empty);
        }

        private static TaskCompletionSource Source(ConcurrentDictionary<string, TaskCompletionSource> sources, string name) =>
            sources.GetOrAdd(name, _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
    }
}
