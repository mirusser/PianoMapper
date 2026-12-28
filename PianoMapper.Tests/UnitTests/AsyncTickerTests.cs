using PianoMapper.Web.Async;

namespace PianoMapper.Tests.UnitTests;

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
}
