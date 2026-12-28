namespace PianoMapper.Server.Omr;

/// <summary>One import's place in the <see cref="ImportLine"/>, from the start of its request to the end.</summary>
internal sealed class ImportPlace(ImportLine line, ImportVisitor visitor, ImportLane lane, Action leave) : IDisposable
{
    internal ImportVisitor Visitor { get; } = visitor;

    internal ImportLane Lane { get; } = lane;

    /// <summary>Ends the request. Only <see cref="ImportLine"/> calls it, while the request still runs.</summary>
    internal Action Leave { get; } = leave;

    internal ImportPlaceState State { get; set; }

    /// <summary>The lowest one is next. Known once the file has arrived.</summary>
    internal (long Turn, long Arrival) Order { get; set; }

    internal TaskCompletionSource Turn { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Runs out when the visitor's page has not asked for its place for too long.</summary>
    internal ITimer? Silence { get; set; }

    /// <summary>Lets <paramref name="upload"/> read the file.</summary>
    /// <exception cref="ImportStoppedException">It takes too long.</exception>
    internal Task<T> ReceiveAsync<T>(Func<CancellationToken, Task<T>> upload, CancellationToken cancellationToken) =>
        line.RunWithinAsync(ImportLimit.Upload, upload, cancellationToken);

    /// <summary>Waits for a turn and gives it back when <paramref name="work"/> ends, however it ends.</summary>
    /// <param name="work">Its token ends it when the time is up or the visitor is gone.</param>
    /// <exception cref="ImportStoppedException">The work takes too long.</exception>
    internal async Task<T> TakeTurnAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        line.Join(this);
        try
        {
            await Turn.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return await line.RunWithinAsync(ImportLimit.Time, work, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            line.EndTurn(this);
        }
    }

    public void Dispose() => line.Remove(this);
}
