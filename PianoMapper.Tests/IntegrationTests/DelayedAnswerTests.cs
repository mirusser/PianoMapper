using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using PianoMapper.Scores;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.IntegrationTests;

/// <summary>
/// Conversions that take longer than a proxy waits for an answer. The server listens on a real port, because the test
/// server does not send a response the way Kestrel does. No database and no recognizer: the converter waits until the
/// test lets it answer.
/// </summary>
public sealed class DelayedAnswerTests : IAsyncLifetime
{
    private const string UnreachableDatabase =
        "Host=127.0.0.1;Port=1;Database=pianomapper;Username=pianomapper;Password=unused;Timeout=1";

    private readonly PianoMapperServerFactory factory = new(UnreachableDatabase);
    private readonly WaitingConverter converter = new();
    private readonly FakeTimeProvider time = new();
    private HttpClient client = null!;

    public Task InitializeAsync()
    {
        var server = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IImageScoreConverter>(converter);
            services.AddSingleton<TimeProvider>(time);
        }));
        // UseKestrel(port: 0) would take port 5000, which only one test class can have at a time.
        server.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
        client = server.CreateClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        client.Dispose();
        await factory.DisposeAsync();
    }

    [Fact]
    public async Task Convert_SlowFailure_KeepsTheConnectionInUseAndSendsTheAnswerAtTheEnd()
    {
        using var request = await CreateRequestAsync(allowsDelayedAnswer: true);
        Task<HttpResponseMessage> pending = client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        await converter.Started;

        // The answer starts long before the converter has one.
        await AdvanceUntilAsync(pending);
        using var response = await pending;
        await using var body = await response.Content.ReadAsStreamAsync();
        await ReadSpaceAsync(body);
        await ReadSpaceAsync(body);
        converter.Answer.SetException(new InvalidDataException("unreadable"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(DelayedAnswer.MediaType, response.Content.Headers.ContentType?.MediaType);
        var answer = await JsonSerializer.DeserializeAsync<DelayedAnswer>(
            body, JsonSerializerOptions.Web);
        Assert.Equal((int)HttpStatusCode.UnprocessableEntity, answer!.StatusCode);
        Assert.StartsWith("text/plain", Assert.Single(answer.Headers["Content-Type"]), StringComparison.Ordinal);
        Assert.Contains("Could not read the score", Encoding.UTF8.GetString(answer.Body), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Convert_QuickAnswer_IsSentAsUsual()
    {
        converter.Answer.SetException(new InvalidDataException("unreadable"));
        using var request = await CreateRequestAsync(allowsDelayedAnswer: true);

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("Could not read the score", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Convert_SlowForAClientThatDidNotAsk_WaitsForTheRealAnswer()
    {
        using var request = await CreateRequestAsync(allowsDelayedAnswer: false);
        Task<HttpResponseMessage> pending = client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        await converter.Started;
        time.Advance(3 * DelayedAnswerMiddleware.Interval);
        converter.Answer.SetException(new InvalidDataException("unreadable"));

        using var response = await pending;

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Convert_ClientLeavesDuringADelayedAnswer_CancelsTheConversion()
    {
        using var request = await CreateRequestAsync(allowsDelayedAnswer: true);
        Task<HttpResponseMessage> pending = client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        await converter.Started;
        await AdvanceUntilAsync(pending);

        (await pending).Dispose();

        await converter.Cancelled.WaitAsync(TimeSpan.FromSeconds(10));
    }

    private async Task ReadSpaceAsync(Stream body)
    {
        byte[] one = new byte[1];
        ValueTask<int> read = body.ReadAsync(one);
        Task<int> pending = read.AsTask();
        await AdvanceUntilAsync(pending);
        Assert.Equal(1, await pending);
        Assert.Equal((byte)' ', one[0]);
    }

    /// <summary>Lets the server's clock pass one interval at a time, as often as it takes.</summary>
    private async Task AdvanceUntilAsync(Task task)
    {
        while (!task.IsCompleted)
        {
            time.Advance(DelayedAnswerMiddleware.Interval);
            await Task.WhenAny(task, Task.Delay(TimeSpan.FromMilliseconds(5)));
        }
    }

    private static async Task<HttpRequestMessage> CreateRequestAsync(bool allowsDelayedAnswer)
    {
        byte[] image = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", "clean.png"));
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/score-images/convert") { Content = new ByteArrayContent(image) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        request.Headers.Add(ScoreImageApi.SourceNameHeader, "photo.png");
        if (allowsDelayedAnswer)
        {
            request.Headers.Add(ScoreImageApi.AllowDelayedAnswerHeader, "true");
        }

        return request;
    }

    private sealed class WaitingConverter : IImageScoreConverter
    {
        private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private readonly TaskCompletionSource cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal Task Started => started.Task;

        internal Task Cancelled => cancelled.Task;

        internal TaskCompletionSource<AudiverisReading> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<AudiverisReading> ConvertAsync(
            Stream image, string sourceName, CancellationToken turn, CancellationToken cancellationToken)
        {
            cancellationToken.Register(cancelled.SetResult);
            started.TrySetResult();
            return Answer.Task.WaitAsync(cancellationToken);
        }
    }
}
