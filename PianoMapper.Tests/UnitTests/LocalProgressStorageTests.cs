using System.Text.Json;
using Microsoft.JSInterop;
using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Practice;
using PianoMapper.Web.Storage;

namespace PianoMapper.Tests.UnitTests;

/// <summary>What the learner keeps from runs the browser stored long ago, read back by a page that was just opened.</summary>
public sealed class LocalProgressStorageTests
{
    private static readonly DateTimeOffset Start = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);

    /// <summary>The runs of someone who used the app before passes were kept: only the browser still knows about the pass.</summary>
    [Fact]
    public async Task ReadAsync_PassEarnedLongBeforeTheNewestHundredRuns_IsRestored()
    {
        var browser = new BrowserSessions();
        browser.Add([.. Runs("FiveNote", 0, 3), .. Runs("CMajorScale", 3, 150)]);

        SightReadingHistory history = await ReadAsync(browser);

        Assert.True(IsFirstLevelPassed(history));
        Assert.Equal(100, history.Entries.Count);
    }

    [Fact]
    public async Task ReadAsync_OldRetriesOfTheMissedNotes_AreNotTakenForAPass()
    {
        var browser = new BrowserSessions();
        browser.Add([.. Runs("FiveNote", 0, 3).Select(run => run with { IsMissedNotesRetry = true }), .. Runs("CMajorScale", 3, 150)]);

        Assert.False(IsFirstLevelPassed(await ReadAsync(browser)));
        Assert.Equal(1, browser.CompleteReadCount);
    }

    [Fact]
    public async Task ReadAsync_OldWeakNoteDrills_AreNotTakenForAPass()
    {
        var browser = new BrowserSessions();
        browser.Add([.. Runs("FiveNote", 0, 3).Select(run => run with { IsWeakNoteDrill = true }), .. Runs("CMajorScale", 3, 150)]);

        Assert.False(IsFirstLevelPassed(await ReadAsync(browser)));
        Assert.Equal(1, browser.CompleteReadCount);
    }

    [Fact]
    public async Task ReadAsync_AfterThePassWasFoundOnce_DoesNotGoThroughEveryRunAgain()
    {
        var browser = new BrowserSessions();
        browser.Add([.. Runs("FiveNote", 0, 3), .. Runs("CMajorScale", 3, 150)]);
        await ReadAsync(browser);
        browser.Add(Runs("CMajorScale", 153, 150));

        Assert.True(IsFirstLevelPassed(await ReadAsync(browser)));
        Assert.Equal(1, browser.CompleteReadCount);
    }

    [Fact]
    public async Task RecordAsync_MoreThanAHundredScaleRunsAfterAPass_KeepsItForTheNextVisit()
    {
        var browser = new BrowserSessions();
        var store = new ProgressStore(new LocalProgressStorage(new LocalLibrary(browser)));
        await store.LoadAsync();
        foreach (SightReadingSessionSummary run in (SightReadingSessionSummary[])[.. Runs("FiveNote", 0, 3), .. Runs("CMajorScale", 3, 130)])
        {
            await store.RecordAsync(run);
        }

        Assert.True(IsFirstLevelPassed(store.History));
        Assert.True(IsFirstLevelPassed(await ReadAsync(browser)));
        Assert.Equal(0, browser.CompleteReadCount);
    }

    [Fact]
    public async Task ClearAsync_PassedLevel_IsNotPassedAnyMore()
    {
        var browser = new BrowserSessions();
        browser.Add([.. Runs("FiveNote", 0, 3), .. Runs("CMajorScale", 3, 150)]);
        var store = new ProgressStore(new LocalProgressStorage(new LocalLibrary(browser)));
        await store.LoadAsync();
        Assert.True(IsFirstLevelPassed(store.History));

        await store.ClearAsync();

        Assert.False(IsFirstLevelPassed(store.History));
        Assert.False(IsFirstLevelPassed(await ReadAsync(browser)));
    }

    /// <summary>The runs could be read, so the card must not say that they could not.</summary>
    [Fact]
    public async Task ReadAsync_WhatToKeepCannotBeWritten_StillReturnsTheHistory()
    {
        var browser = new BrowserSessions { CanKeep = false };
        browser.Add(Runs("FiveNote", 0, 3));

        ProgressCacheRead read = await new LocalProgressStorage(new LocalLibrary(browser)).ReadAsync();

        Assert.True(read.IsAvailable);
        Assert.True(IsFirstLevelPassed(read.History));
    }

    private static async Task<SightReadingHistory> ReadAsync(BrowserSessions browser)
    {
        ProgressCacheRead read = await new LocalProgressStorage(new LocalLibrary(browser)).ReadAsync();
        Assert.True(read.IsAvailable);
        return read.History;
    }

    private static bool IsFirstLevelPassed(SightReadingHistory history) =>
        LevelProgression.Evaluate(history).Levels[0].Status == LevelStatus.Passed;

    private static SightReadingSessionSummary[] Runs(string presetId, int firstIndex, int count) =>
        Enumerable.Range(firstIndex, count)
            .Select(index => new SightReadingSessionSummary(
                SightReadingSessionSummary.CurrentSchemaVersion,
                Guid.NewGuid(),
                Start.AddMinutes(index),
                presetId,
                Staff.Treble,
                NoteReadingMode.PitchAndOrder,
                8,
                TimeSpan.FromSeconds(30),
                8,
                0,
                [])
            {
                RhythmPreset = "Fixed",
                IsGrandStaff = false,
                PitchFirstTryCorrectCount = 8,
                TimingMistakeCount = 0,
            })
            .ToArray();

    /// <summary>The stored sessions as <c>local-library.js</c> hands them out, which the browser script tests for real.</summary>
    private sealed class BrowserSessions : IJSRuntime, IJSObjectReference
    {
        private readonly List<SightReadingSessionSummary> stored = [];
        private Guid[]? lastingIds;

        internal bool CanKeep { get; init; } = true;

        internal int CompleteReadCount { get; private set; }

        internal void Add(IEnumerable<SightReadingSessionSummary> runs) => stored.AddRange(runs);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            object? answer = identifier switch
            {
                "import" => this,
                "readLegacyHistory" => new { IsMigrated = true, IsAvailable = true },
                "appendSession" => Append((string)args![0]!),
                "recentSessions" => ReadRecent(),
                "allSessions" => ReadAll(),
                "keepSessions" => Keep((IEnumerable<Guid>)args![0]!),
                "clearSessions" => Clear(),
                _ => throw new InvalidOperationException($"Unexpected call: {identifier}."),
            };
            return ValueTask.FromResult(answer is TValue value
                ? value
                : JsonSerializer.Deserialize<TValue>(JsonSerializer.Serialize(answer, JsonSerializerOptions.Web), JsonSerializerOptions.Web)!);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private object? Append(string document)
        {
            stored.Add(SightReadingSessionSerializer.TryParse(document)!);
            return null;
        }

        private object ReadRecent()
        {
            SightReadingSessionSummary[] newestFirst = stored.OrderByDescending(run => run.CompletedAt).ToArray();
            IEnumerable<SightReadingSessionSummary> older = newestFirst.Skip(100).Where(run => lastingIds?.Contains(run.SessionId) == true);
            return new
            {
                Json = SightReadingSessionSerializer.SerializeAll(newestFirst.Take(100).Concat(older)),
                LastingIds = lastingIds,
                HasOthers = newestFirst.Length > 100,
                UnreadableEntries = 0,
            };
        }

        private string ReadAll()
        {
            CompleteReadCount++;
            return SightReadingSessionSerializer.SerializeAll(stored);
        }

        private object? Keep(IEnumerable<Guid> ids)
        {
            lastingIds = CanKeep ? ids.ToArray() : throw new JSException("Quota exceeded.");
            return null;
        }

        private object? Clear()
        {
            stored.Clear();
            lastingIds = null;
            return null;
        }
    }
}
