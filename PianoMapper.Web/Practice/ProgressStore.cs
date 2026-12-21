using PianoMapper.Practice;

namespace PianoMapper.Web.Practice;

/// <summary>Keeps all completed sessions in local storage and the newest hundred in the practice view.</summary>
internal sealed class ProgressStore(ILocalProgressStorage storage)
{
    internal event Action? Changed;
    internal SightReadingHistory History { get; private set; } = SightReadingHistory.Empty;
    internal ProgressStatus Status { get; private set; } = new(true);
    private readonly Dictionary<Guid, SightReadingSessionSummary> unsaved = [];
    private readonly SemaphoreSlim gate = new(1);

    internal async ValueTask LoadAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            await SavePendingAsync(cancellationToken);
            await ReloadAsync(cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    internal async ValueTask RecordAsync(SightReadingSessionSummary summary, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(summary);
        await gate.WaitAsync(cancellationToken);
        try
        {
            unsaved.TryAdd(summary.SessionId, summary);
            History = History.MergedWith([summary]);
            await SavePendingAsync(cancellationToken);
            await ReloadAsync(cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    internal async ValueTask ClearAsync(CancellationToken cancellationToken = default)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (await storage.ClearAsync(cancellationToken))
            {
                unsaved.Clear();
                History = SightReadingHistory.Empty;
                Status = new(true);
            }
            else
            {
                Status = Status with { IsCacheAvailable = false, HasClearFailed = true };
            }

            Changed?.Invoke();
        }
        finally
        {
            gate.Release();
        }
    }

    private async ValueTask SavePendingAsync(CancellationToken cancellationToken)
    {
        foreach (SightReadingSessionSummary pending in unsaved.Values.ToArray())
        {
            if (await storage.AppendAsync(pending, cancellationToken))
            {
                unsaved.Remove(pending.SessionId);
            }
        }
    }

    private async ValueTask ReloadAsync(CancellationToken cancellationToken)
    {
        ProgressCacheRead read = await storage.ReadAsync(cancellationToken);
        if (read.IsAvailable)
        {
            History = read.History.MergedWith(unsaved.Values);
        }

        Status = new(read.IsAvailable && unsaved.Count == 0, read.UnreadableEntries);
        Changed?.Invoke();
    }
}
