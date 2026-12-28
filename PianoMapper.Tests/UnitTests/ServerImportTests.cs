using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop;
using PianoMapper.Scores;
using PianoMapper.Web.Importing;

namespace PianoMapper.Tests.UnitTests;

public sealed class ServerImportTests
{
    private readonly FakeTimeProvider time = new();
    private readonly LineServer server = new();
    private readonly PageRuntime page = new();

    [Fact]
    public async Task RunAsync_WaitingInLine_FollowsThePlaceUntilTheImportEnds()
    {
        var import = CreateImport();
        var answer = new TaskCompletionSource();
        ImportTicket? ticket = null;
        Task running = import.RunAsync((sent, _) =>
        {
            ticket = sent;
            return answer.Task;
        });
        Assert.True(import.CanCancel);
        Assert.Null(import.Ahead);

        server.Ahead = 2;
        await AskAsync(ServerImport.FirstQuestion);
        await WaitForAsync(() => import.Ahead == 2);
        server.Ahead = 0;
        await AskAsync(ServerImport.QuestionInterval);
        await WaitForAsync(() => import.Ahead == 0);
        server.Ahead = null;
        await AskAsync(ServerImport.QuestionInterval);
        await WaitForAsync(() => import.Ahead is null);

        answer.SetResult();
        await running;
        Assert.False(import.CanCancel);
        time.Advance(3 * ServerImport.QuestionInterval);
        Assert.Equal(Enumerable.Repeat($"GET /{ScoreImageApi.ImportLineRoute}/{ticket!.Id}", 3), server.Requests);
    }

    [Fact]
    public async Task RunAsync_QuestionFails_KeepsTheLastPlaceAndAsksAgain()
    {
        var import = CreateImport();
        var answer = new TaskCompletionSource();
        Task running = import.RunAsync((_, _) => answer.Task);
        server.Ahead = 3;
        await AskAsync(ServerImport.FirstQuestion);
        await WaitForAsync(() => import.Ahead == 3);

        // As from a server without the line, which answers with the app's page.
        server.Answer = () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<!DOCTYPE html>") };
        await AskAsync(ServerImport.QuestionInterval);
        Assert.Equal(3, import.Ahead);
        server.Answer = () => throw new HttpRequestException("TypeError: Failed to fetch");
        await AskAsync(ServerImport.QuestionInterval);
        Assert.Equal(3, import.Ahead);
        server.Answer = null;
        server.Ahead = 1;
        await AskAsync(ServerImport.QuestionInterval);
        await WaitForAsync(() => import.Ahead == 1);

        answer.SetResult();
        await running;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cancel_WaitingImport_GivesThePlaceBack(bool isServerReachable)
    {
        if (!isServerReachable)
        {
            server.Answer = () => throw new HttpRequestException("TypeError: Failed to fetch");
        }

        var import = CreateImport();
        ImportTicket? ticket = null;
        Task<bool> running = import.RunAsync((sent, cancellationToken) =>
        {
            ticket = sent;
            return Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        });

        import.Cancel();
        Assert.False(import.CanCancel);

        Assert.False(await running);
        Assert.Equal([$"POST /{ScoreImageApi.ImportLineRoute}/{ticket!.Id}/leave"], server.Requests);
    }

    [Fact]
    public async Task RunAsync_ImportFails_PassesTheFailureOn()
    {
        var import = CreateImport();

        await Assert.ThrowsAsync<InvalidDataException>(() => import.RunAsync((_, _) => throw new InvalidDataException()));

        Assert.False(import.CanCancel);
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task RunAsync_PageCloses_LeavesTheLineOnlyDuringAnImport()
    {
        var import = CreateImport();
        string? duringImport = null;
        ImportTicket? ticket = null;

        await import.RunAsync((sent, _) =>
        {
            ticket = sent;
            duringImport = page.LeaveAddress;
            return Task.CompletedTask;
        });

        Assert.Equal($"{ScoreImageApi.ImportLineRoute}/{ticket!.Id}/leave", duringImport);
        Assert.Null(page.LeaveAddress);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunAsync_TwoImports_HaveTheirOwnTicketsAndShareTheBrowserIfItStoresAnything(bool isStorageAvailable)
    {
        page.IsStorageAvailable = isStorageAvailable;
        var tickets = new List<ImportTicket>();
        for (int i = 0; i < 2; i++)
        {
            await CreateImport().RunAsync((ticket, _) =>
            {
                tickets.Add(ticket);
                return Task.CompletedTask;
            });
        }

        Assert.NotEqual(tickets[0].Id, tickets[1].Id);
        Assert.Equal(isStorageAvailable, tickets[0].Browser == tickets[1].Browser);
    }

    private ServerImport CreateImport() => new(
        new ScoreFileImporter(new HttpClient(server) { BaseAddress = new Uri("https://localhost/") }), page, time, () => { });

    /// <summary>Lets the time pass until the page asks for its place again.</summary>
    private async Task AskAsync(TimeSpan duration)
    {
        int count = server.Requests.Count;
        time.Advance(duration);
        await WaitForAsync(() => server.Requests.Count > count);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (int attempt = 0; !condition(); attempt++)
        {
            Assert.True(attempt < 1000, "Nothing happened.");
            await Task.Delay(TimeSpan.FromMilliseconds(5));
        }
    }

    private sealed class LineServer : HttpMessageHandler
    {
        internal int? Ahead { get; set; }

        internal Func<HttpResponseMessage>? Answer { get; set; }

        internal List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add($"{request.Method} {request.RequestUri!.AbsolutePath}");
            return Task.FromResult(Answer?.Invoke() ??
                new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new ImportLinePosition(Ahead)) });
        }
    }

    /// <summary>The page's storage and its import-line.js.</summary>
    private sealed class PageRuntime : IJSInProcessRuntime, IJSObjectReference
    {
        private readonly Dictionary<string, string> items = [];

        internal bool IsStorageAvailable { get; set; } = true;

        internal string? LeaveAddress { get; private set; }

        public TResult Invoke<TResult>(string identifier, params object?[]? args)
        {
            if (!IsStorageAvailable)
            {
                throw new JSException("SecurityError: The operation is insecure.");
            }

            if (identifier == "localStorage.setItem")
            {
                items[(string)args![0]!] = (string)args[1]!;
                return default!;
            }

            return (TResult)(object?)items.GetValueOrDefault((string)args![0]!)!;
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            if (identifier == "import")
            {
                Assert.Equal(["./js/import-line.js"], args);
                return ValueTask.FromResult((TValue)(object)this);
            }

            Assert.Equal("leaveOnPageHide", identifier);
            LeaveAddress = (string?)args![0];
            return ValueTask.FromResult(default(TValue)!);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
