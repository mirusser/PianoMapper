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
            return new ProgressCacheRead(SightReadingHistory.FromJson(recent.Json), true)
            {
                UnreadableEntries = recent.UnreadableEntries,
            };
        }
        catch (Exception exception) when (exception is JSException or InvalidDataException)
        {
            return new ProgressCacheRead(SightReadingHistory.Empty, false);
        }
    }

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
    private sealed record RecentHistory(string Json, int UnreadableEntries);
}
