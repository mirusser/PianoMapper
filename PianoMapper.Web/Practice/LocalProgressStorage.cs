using System.Text.Json;
using Microsoft.JSInterop;
using PianoMapper.Practice;
using PianoMapper.Web.Storage;

namespace PianoMapper.Web.Practice;

internal sealed class LocalProgressStorage(LocalLibrary library) : ILocalProgressStorage
{
    public async ValueTask<ProgressCacheRead> ReadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var legacy = await library.InvokeAsync<LegacyHistory>("readLegacyHistory", cancellationToken);
            if (!legacy.IsMigrated && legacy.IsAvailable)
            {
                var (sessions, unreadable) = ReadLegacy(legacy.Json);
                await library.InvokeAsync<object?>("migrateSessions", cancellationToken, sessions, unreadable);
            }

            var recent = await library.InvokeAsync<RecentHistory>("recentSessions", cancellationToken);
            if (recent is { LastingIds: null, HasOthers: true })
            {
                // The first time, and after a restored backup: a level can have been passed by any run there is.
                string everyRun = await library.InvokeAsync<string>("allSessions", cancellationToken);
                await KeepAsync(SightReadingHistory.FromJson(everyRun), cancellationToken);
                recent = await library.InvokeAsync<RecentHistory>("recentSessions", cancellationToken);
            }

            SightReadingHistory history = SightReadingHistory.FromJson(recent.Json);
            if (recent.LastingIds is null || !recent.LastingIds.SequenceEqual(GetIds(history)))
            {
                await KeepAsync(history, cancellationToken);
            }

            return new ProgressCacheRead(history, true) { UnreadableEntries = recent.UnreadableEntries };
        }
        catch (Exception exception) when (exception is JSException or InvalidDataException)
        {
            return new ProgressCacheRead(SightReadingHistory.Empty, false);
        }
    }

    /// <summary>
    /// Has the browser hand out the history's lasting runs from now on, also when they are no longer among the newest. When
    /// it cannot store that, the next read tries again; the runs themselves are safe.
    /// </summary>
    private async ValueTask KeepAsync(SightReadingHistory history, CancellationToken cancellationToken)
    {
        try
        {
            await library.InvokeAsync<object?>("keepSessions", cancellationToken, GetIds(history));
        }
        catch (InvalidDataException)
        {
        }
    }

    private static Guid[] GetIds(SightReadingHistory history) => history.LastingRuns.Select(run => run.SessionId).ToArray();

    public async ValueTask<bool> AppendAsync(SightReadingSessionSummary session, CancellationToken cancellationToken = default)
    {
        try
        {
            await library.InvokeAsync<object?>("appendSession", cancellationToken, SightReadingSessionSerializer.Serialize(session));
            return true;
        }
        catch (Exception exception) when (exception is JSException or InvalidDataException)
        {
            return false;
        }
    }

    public async ValueTask<bool> ClearAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await library.InvokeAsync<object?>("clearSessions", cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is JSException or InvalidDataException)
        {
            return false;
        }
    }

    internal static (string[] Sessions, int Unreadable) ReadLegacy(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return ([], 0);
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return ([], 1);
            }

            var valid = new List<string>();
            int unreadable = 0;
            foreach (JsonElement element in document.RootElement.EnumerateArray())
            {
                if (SightReadingSessionSerializer.TryParse(element) is { } session)
                {
                    valid.Add(SightReadingSessionSerializer.Serialize(session));
                }
                else
                {
                    unreadable++;
                }
            }

            return (valid.ToArray(), unreadable);
        }
        catch (JsonException)
        {
            return ([], 1);
        }
    }

    private sealed record LegacyHistory(bool IsMigrated, bool IsAvailable, string? Json);
    private sealed record RecentHistory(string Json, IReadOnlyList<Guid>? LastingIds, bool HasOthers, int UnreadableEntries);
}
