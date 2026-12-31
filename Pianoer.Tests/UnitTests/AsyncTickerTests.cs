using Pianoer.Web.Async;

namespace Pianoer.Tests.UnitTests;

public sealed class AsyncTickerTests
{
    // Pressing a button during a practice run takes the focus from the staff, which stops the run, and so does the button.
    [Fact]
    public async Task StopAsync_CalledAgainWhileItStops_BothEnd()
    {
        var tick = new TaskCompletionSource<bool>();
        var ticker = new AsyncTicker();
        ticker.Start(_ => tick.Task, TimeSpan.FromMinutes(1));

        Task first = ticker.StopAsync();
        Task second = ticker.StopAsync();
        tick.SetResult(true);

        await Task.WhenAll(first, second);
        Assert.False(ticker.IsRunning);
    }

    /// <summary>Play and Start practice stop the ticker first, so an error that came back each time kept them broken.</summary>
    [Fact]
    public async Task StopAsync_TickFailed_ThrowsOnceAndTheNextRunWorks()
    {
        var ticker = new AsyncTicker();
        ticker.Start(_ => throw new InvalidOperationException("tick"), TimeSpan.FromMinutes(1));

        await Assert.ThrowsAsync<InvalidOperationException>(ticker.StopAsync);
        await ticker.StopAsync();

        ticker.Start(_ => Task.FromResult(true), TimeSpan.FromMinutes(1));
        Assert.True(ticker.IsRunning);
        await ticker.StopAsync();
        Assert.False(ticker.IsRunning);
    }
}
