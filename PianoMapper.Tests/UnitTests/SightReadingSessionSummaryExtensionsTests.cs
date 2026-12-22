using PianoMapper.Practice;

namespace PianoMapper.Tests.UnitTests;

public sealed class SightReadingSessionSummaryExtensionsTests
{
    private const string V1Fixture = "sight-reading-history-v1.json";
    private const string V2Fixture = "sight-reading-history-v2.json";
    private const string V3Fixture = "sight-reading-history-v3.json";

    [Theory]
    [InlineData(V1Fixture, true)]
    [InlineData(V2Fixture, false)]
    [InlineData(V3Fixture, false)]
    public void IsLegacy_StoredEntries_OnlySchemaVersionOneIs(string fixture, bool expected)
    {
        Assert.All(Entries(fixture), entry => Assert.Equal(expected, entry.IsLegacy()));
    }

    [Fact]
    public void HasReliablePitchCounts_LegacyEntries_OnlyAPitchOnlyRunIs()
    {
        // The v1 fixture holds a hold-and-rhythm run, a hold run and a pitch-only run, newest first.
        Assert.Equal([false, false, true], Entries(V1Fixture).Select(entry => entry.HasReliablePitchCounts()));
    }

    [Theory]
    [InlineData(V2Fixture)]
    [InlineData(V3Fixture)]
    public void HasReliablePitchCounts_EntriesWithTheSeparatedPitchOutcome_AreReliableWhereverPitchIsGraded(string fixture)
    {
        Assert.All(Entries(fixture), entry => Assert.True(entry.HasReliablePitchCounts()));
    }

    [Fact]
    public void HasReliablePitchCounts_RhythmOnly_IsNotBecauseAnyKeyCounts()
    {
        Assert.False((Entries(V3Fixture)[0] with { Mode = NoteReadingMode.RhythmOnly }).HasReliablePitchCounts());
    }

    [Theory]
    [InlineData(V2Fixture)]
    [InlineData(V3Fixture)]
    public void CanBeMatchedToLevel_EntriesWithLayoutRhythmAndPitchOutcome_Can(string fixture)
    {
        Assert.All(Entries(fixture), entry => Assert.True(entry.CanBeMatchedToLevel()));
    }

    [Fact]
    public void CanBeMatchedToLevel_LegacyEntries_CannotBecauseTheyLackTheDetails()
    {
        Assert.All(Entries(V1Fixture), entry => Assert.False(entry.CanBeMatchedToLevel()));
    }

    [Fact]
    public void CanBeMatchedToLevel_LegacySchemaEvenWithTheDetails_Cannot()
    {
        Assert.False((Entries(V3Fixture)[0] with { SchemaVersion = SightReadingSessionSummary.LegacySchemaVersion }).CanBeMatchedToLevel());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void CanBeMatchedToLevel_AnyMissingDetailOrNoPrompts_Cannot(int missing)
    {
        SightReadingSessionSummary complete = Entries(V3Fixture)[0];
        SightReadingSessionSummary incomplete = missing switch
        {
            0 => complete with { IsGrandStaff = null },
            1 => complete with { RhythmPreset = null },
            2 => complete with { PitchFirstTryCorrectCount = null },
            _ => complete with { PromptCount = 0 },
        };

        Assert.False(incomplete.CanBeMatchedToLevel());
    }

    [Fact]
    public void PitchFirstTryPercent_LegacyEntries_OnlyAPitchOnlyRunHasOne()
    {
        // 6 of 8 prompts were first-try correct in the legacy pitch-only run; the timed runs fused pitch with timing.
        Assert.Equal([null, null, 75.0], Entries(V1Fixture).Select(entry => entry.PitchFirstTryPercent()));
    }

    [Theory]
    [InlineData(V2Fixture)]
    [InlineData(V3Fixture)]
    public void PitchFirstTryPercent_EntriesWithTheSeparatedPitchOutcome_UseIt(string fixture)
    {
        // 6 of 8 and 7 of 8 prompts had the right key first.
        Assert.Equal([75.0, 87.5], Entries(fixture).Select(entry => entry.PitchFirstTryPercent()));
    }

    [Fact]
    public void PitchFirstTryPercent_NoPrompts_IsNull()
    {
        Assert.Null((Entries(V3Fixture)[1] with { PromptCount = 0 }).PitchFirstTryPercent());
    }

    [Theory]
    [InlineData(V1Fixture)]
    [InlineData(V2Fixture)]
    [InlineData(V3Fixture)]
    public void TimingCleanPercent_PitchOnlyEntries_IsNull(string fixture)
    {
        SightReadingSessionSummary pitchOnly = Entries(fixture).Single(entry => entry.Mode == NoteReadingMode.PitchAndOrder);

        Assert.Null(pitchOnly.TimingCleanPercent());
    }

    [Fact]
    public void TimingCleanPercent_LegacyTimedEntry_IsNullBecauseItNeverSplitTimingOut()
    {
        Assert.All(
            Entries(V1Fixture).Where(entry => entry.Mode != NoteReadingMode.PitchAndOrder),
            entry => Assert.Null(entry.TimingCleanPercent()));
    }

    [Theory]
    [InlineData(V2Fixture)]
    [InlineData(V3Fixture)]
    public void TimingCleanPercent_TimedEntry_IsThePromptsWithoutATimingMistake(string fixture)
    {
        // 2 timing mistakes in 8 prompts.
        SightReadingSessionSummary timed = Entries(fixture).Single(entry => entry.Mode == NoteReadingMode.PitchHoldAndRhythm);

        Assert.Equal(75, timed.TimingCleanPercent());
    }

    [Fact]
    public void TimingCleanPercent_TimedEntryWithoutTheMistakeCount_IsNull()
    {
        SightReadingSessionSummary timed = Entries(V3Fixture)[0] with { TimingMistakeCount = null };

        Assert.Null(timed.TimingCleanPercent());
    }

    [Fact]
    public void TimingCleanPercent_RhythmOnly_CountsEveryPromptThatWasNotCleanIncludingUnplayedNotes()
    {
        // Four of ten notes were never played: not timing mistakes in the stored counts, but not clean either.
        SightReadingSessionSummary rhythmOnly = Entries(V3Fixture)[0] with
        {
            Mode = NoteReadingMode.RhythmOnly,
            PromptCount = 10,
            FirstTryCorrectCount = 6,
            TimingMistakeCount = 0,
        };

        Assert.Equal(60, rhythmOnly.TimingCleanPercent());
    }

    [Fact]
    public void TimingCleanPercent_NoPrompts_IsNull()
    {
        Assert.Null((Entries(V3Fixture)[0] with { PromptCount = 0 }).TimingCleanPercent());
    }

    [Fact]
    public void GetPitchScore_CountsTheRightKeysOfRunsThatGradePitch()
    {
        SightReadingSessionSummary timed = Entries(V3Fixture)[0];

        Assert.Equal(new SessionScore(6, 8), timed.GetPitchScore());
        Assert.Equal(75, timed.GetPitchScore()!.Value.Percent);
        // Any key is right in a rhythm-only run, and a legacy timed run fused pitch with timing.
        Assert.Null((timed with { Mode = NoteReadingMode.RhythmOnly }).GetPitchScore());
        Assert.Equal([null, null, new SessionScore(6, 8)], Entries(V1Fixture).Select(entry => entry.GetPitchScore()));
    }

    [Fact]
    public void GetOnTimeScore_LeavesOutOnlyEarlyAndLateNotes()
    {
        SightReadingSessionSummary timed = Entries(V3Fixture)[0] with
        {
            Mode = NoteReadingMode.PitchHoldAndRhythm,
            EarlyCount = 2,
            LateCount = 1,
            TooShortCount = 4,
            TooLongCount = 0,
        };

        Assert.Equal(new SessionScore(5, 8), timed.GetOnTimeScore());
        Assert.Null((timed with { EarlyCount = null }).GetOnTimeScore());
        Assert.Null((timed with { LateCount = null }).GetOnTimeScore());
        Assert.Null((timed with { Mode = NoteReadingMode.PitchAndHold }).GetOnTimeScore());
        Assert.Null((timed with { Mode = NoteReadingMode.PitchAndOrder }).GetOnTimeScore());
    }

    [Fact]
    public void GetOnTimeScore_RhythmOnly_CountsNotesNeverPlayedAsMissed()
    {
        SightReadingSessionSummary rhythmOnly = Entries(V3Fixture)[0] with
        {
            Mode = NoteReadingMode.RhythmOnly,
            PromptCount = 10,
            FirstTryCorrectCount = 6,
            EarlyCount = 1,
            LateCount = 0,
        };

        Assert.Equal(new SessionScore(6, 10), rhythmOnly.GetOnTimeScore());
    }

    [Fact]
    public void GetHeldScore_LeavesOutOnlyShortAndLongNotes()
    {
        SightReadingSessionSummary held = Entries(V3Fixture)[0] with
        {
            Mode = NoteReadingMode.PitchAndHold,
            EarlyCount = 0,
            LateCount = 0,
            TooShortCount = 2,
            TooLongCount = 1,
        };

        Assert.Equal(new SessionScore(5, 8), held.GetHeldScore());
        Assert.Null((held with { TooShortCount = null }).GetHeldScore());
        Assert.Null((held with { TooLongCount = null }).GetHeldScore());
        Assert.Null((held with { Mode = NoteReadingMode.PitchAndRhythm }).GetHeldScore());
    }

    [Fact]
    public void Scores_NoPromptsOrAModeThisVersionDoesNotKnow_AreNull()
    {
        SightReadingSessionSummary timed = Entries(V3Fixture)[0];
        SightReadingSessionSummary[] silent = [timed with { PromptCount = 0 }, timed with { Mode = (NoteReadingMode)99 }];

        Assert.All(silent, entry =>
        {
            Assert.Null(entry.GetPitchScore());
            Assert.Null(entry.GetOnTimeScore());
            Assert.Null(entry.GetHeldScore());
            Assert.Null(entry.GetTimingCleanScore());
        });
    }

    private static IReadOnlyList<SightReadingSessionSummary> Entries(string fixture) =>
        SightReadingHistory.FromJson(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture))).Entries;
}
