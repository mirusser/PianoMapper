using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Practice;

namespace PianoMapper.Tests.UnitTests;

public sealed class ProgressStoreTests
{
    [Fact]
    public async Task RecordAsync_MoreThanOneHundredSessions_KeepsAllRecordsAndShowsNewestHundred()
    {
        var storage = new LocalProgressFake();
        var store = new ProgressStore(storage);
        await store.LoadAsync();
        for (int index = 0; index < 125; index++)
        {
            await store.RecordAsync(CreateSummary(index));
        }

        Assert.Equal(125, storage.Sessions.Count);
        Assert.Equal(100, store.History.Entries.Count);
        Assert.Equal(storage.Sessions.Values.OrderByDescending(s => s.CompletedAt).Take(100).Select(s => s.SessionId),
            store.History.Entries.Select(s => s.SessionId));
    }

    [Fact]
    public async Task RecordAsync_StorageUnavailable_KeepsTheSessionInMemoryAndReportsFailure()
    {
        var storage = new LocalProgressFake { IsAvailable = false };
        var store = new ProgressStore(storage);
        await store.LoadAsync();
        var summary = CreateSummary(1);
        await store.RecordAsync(summary);

        Assert.Equal(summary.SessionId, Assert.Single(store.History.Entries).SessionId);
        Assert.False(store.Status.IsCacheAvailable);
    }

    [Fact]
    public async Task ClearAsync_ThenReload_DoesNotRecoverOldHistory()
    {
        var storage = new LocalProgressFake();
        var store = new ProgressStore(storage);
        await store.RecordAsync(CreateSummary(1));
        await store.ClearAsync();

        var reopened = new ProgressStore(storage);
        await reopened.LoadAsync();
        Assert.Empty(reopened.History.Entries);
        Assert.Empty(storage.Sessions);
    }

    [Fact]
    public async Task ClearAsync_WriteFails_PreservesHistory()
    {
        var storage = new LocalProgressFake();
        var store = new ProgressStore(storage);
        await store.RecordAsync(CreateSummary(1));
        storage.IsAvailable = false;
        await store.ClearAsync();

        Assert.Single(store.History.Entries);
        Assert.True(store.Status.HasClearFailed);
    }

    [Fact]
    public void ReadLegacy_OldAndMalformedEntries_PreservesValidIdsAndReportsFailures()
    {
        string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sight-reading-history-v1.json"));
        var (sessions, unreadable) = LocalProgressStorage.ReadLegacy(json.TrimEnd()[..^1] + ",{}]");
        Assert.Equal(3, sessions.Length);
        Assert.Equal(1, unreadable);
        Assert.All(sessions, session => Assert.NotEqual(Guid.Empty, SightReadingSessionSerializer.TryParse(session)!.SessionId));
        Assert.Equal(sessions, LocalProgressStorage.ReadLegacy(json).Sessions);
    }

    private static SightReadingSessionSummary CreateSummary(int index) =>
        new(SightReadingSessionSummary.CurrentSchemaVersion, Guid.NewGuid(), DateTimeOffset.UnixEpoch.AddMinutes(index),
            "FiveNote", Staff.Treble, NoteReadingMode.PitchAndOrder, 8, TimeSpan.FromSeconds(20), 6, 2, []);

    private sealed class LocalProgressFake : ILocalProgressStorage
    {
        internal Dictionary<Guid, SightReadingSessionSummary> Sessions { get; } = [];
        internal bool IsAvailable { get; set; } = true;

        public ValueTask<ProgressCacheRead> ReadAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new ProgressCacheRead(
                SightReadingHistory.Empty.MergedWith(Sessions.Values), IsAvailable));

        public ValueTask<bool> AppendAsync(SightReadingSessionSummary session, CancellationToken cancellationToken = default)
        {
            if (IsAvailable)
            {
                Sessions.TryAdd(session.SessionId, session);
            }
            return ValueTask.FromResult(IsAvailable);
        }

        public ValueTask<bool> ClearAsync(CancellationToken cancellationToken = default)
        {
            if (IsAvailable)
            {
                Sessions.Clear();
            }
            return ValueTask.FromResult(IsAvailable);
        }
    }
}
