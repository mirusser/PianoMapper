using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Practice;

namespace Pianoer.Tests.UnitTests;

public sealed class LevelProgressionTests
{
    private static readonly DateTimeOffset Start = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Evaluate_NoHistory_RecommendsLevelOneAndNothingIsPassed()
    {
        LevelProgressionReport report = LevelProgression.Evaluate(SightReadingHistory.Empty);

        Assert.Equal(1, report.Recommended.Level.Number);
        Assert.Equal(LevelStatus.Recommended, report.Levels[0].Status);
        Assert.All(report.Levels.Skip(1), level => Assert.Equal(LevelStatus.NotTried, level.Status));
        Assert.False(report.AllLevelsPassed);
    }

    [Fact]
    public void Evaluate_ThreePassingMatchingSessions_PassesTheLevelAndRecommendsTheNext()
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
            Session(1, pitchCorrect: 8),
            Session(2, pitchCorrect: 8),
            Session(3, pitchCorrect: 8)));

        Assert.Equal(LevelStatus.Passed, report.Levels[0].Status);
        Assert.Equal(2, report.Recommended.Level.Number);
        Assert.Equal(3, report.Levels[0].WindowSessionCount);
        Assert.Equal(100, report.Levels[0].AveragePitchPercent);
    }

    [Fact]
    public void FindNewlyPassed_ThirdPassingRunInARow_IsItsLevelAndOnlyThatOnce()
    {
        LevelProgressionReport[] reports = Enumerable.Range(2, 3)
            .Select(count => LevelProgression.Evaluate(
                History(Enumerable.Range(1, count).Select(index => Session(index)).ToArray())))
            .ToArray();

        Assert.Null(reports[0].FindNewlyPassed(reports[0]));
        Assert.Equal(1, reports[1].FindNewlyPassed(reports[0])?.Number);
        Assert.Null(reports[2].FindNewlyPassed(reports[1]));
    }

    [Fact]
    public void Evaluate_TwoPassingSessionsOnly_KeepsTheLevelRecommended()
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
            Session(1, pitchCorrect: 8),
            Session(2, pitchCorrect: 8)));

        Assert.Equal(1, report.Recommended.Level.Number);
        Assert.Equal(LevelStatus.Recommended, report.Levels[0].Status);
    }

    [Fact]
    public void Evaluate_LastRuns_AreTheThreeNewestMatchingSessionsWithTheirOwnResult()
    {
        SightReadingSessionSummary[] sessions =
        [
            Session(1, pitchCorrect: 2),
            Session(2, pitchCorrect: 8),
            Session(3, pitchCorrect: 6),
            Session(4, pitchCorrect: 8),
            Session(5, staff: Staff.Bass),
        ];

        LevelProgressionReport report = LevelProgression.Evaluate(History(sessions));

        Assert.Equal(
            [new LevelRun(sessions[3], true), new LevelRun(sessions[2], false), new LevelRun(sessions[1], true)],
            report.Levels[0].LastRuns);
        Assert.Equal([new LevelRun(sessions[4], true)], report.Levels[1].LastRuns);
        Assert.Empty(report.Levels[2].LastRuns);
    }

    [Fact]
    public void Evaluate_AllThreeLatestSessionsMustPass_NotJustAnyThree()
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
            Session(1, pitchCorrect: 8),
            Session(2, pitchCorrect: 8),
            Session(3, pitchCorrect: 6),
            Session(4, pitchCorrect: 8),
            Session(5, pitchCorrect: 8)));

        Assert.Equal(1, report.Recommended.Level.Number);
        Assert.Equal(LevelStatus.Recommended, report.Levels[0].Status);
        Assert.Equal(3, report.Levels[0].WindowSessionCount);
    }

    [Fact]
    public void Evaluate_BadRunsAfterAPass_KeepTheLevelPassed()
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
            Session(1),
            Session(2),
            Session(3),
            Session(4, pitchCorrect: 2),
            Session(5, pitchCorrect: 2)));

        Assert.Equal(LevelStatus.Passed, report.Levels[0].Status);
        Assert.Equal(2, report.Recommended.Level.Number);
        Assert.Equal([false, false, true], report.Levels[0].LastRuns.Select(run => run.IsPassed));
    }

    [Fact]
    public void Evaluate_MoreThanAHundredScaleRunsAfterAPass_KeepTheLevelPassed()
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
            [Session(1), Session(2), Session(3), Session(4, pitchCorrect: 2), .. ScaleRuns(firstIndex: 5, count: 120)]));

        Assert.Equal(LevelStatus.Passed, report.Levels[0].Status);
        Assert.Equal(2, report.Recommended.Level.Number);
    }

    /// <summary>What is practised in between does not break a row of three, however much it is.</summary>
    [Fact]
    public void Evaluate_ThreePassingRunsWithHundredsOfOtherRunsBetweenThem_PassTheLevel()
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
        [
            Session(0),
            .. ScaleRuns(firstIndex: 1, count: 110),
            Session(200),
            .. ScaleRuns(firstIndex: 201, count: 110),
            Session(400),
        ]));

        Assert.Equal(LevelStatus.Passed, report.Levels[0].Status);
    }

    [Fact]
    public void Evaluate_ThreeCleanRetriesOfTheMissedNotes_PassNothing()
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
            Session(1, pitchCorrect: 5),
            Session(2, promptCount: 3, pitchCorrect: 3) with { IsMissedNotesRetry = true },
            Session(3, promptCount: 3, pitchCorrect: 3) with { IsMissedNotesRetry = true },
            Session(4, promptCount: 3, pitchCorrect: 3) with { IsMissedNotesRetry = true }));

        Assert.Equal(LevelStatus.Recommended, report.Levels[0].Status);
        Assert.False(Assert.Single(report.Levels[0].LastRuns).IsPassed);
    }

    /// <summary>However it went, a retry of the missed notes says nothing about the whole exercise.</summary>
    [Fact]
    public void Evaluate_MissedNotesRetryBetweenPassingRuns_DoesNotBreakTheirRow()
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
            Session(1),
            Session(2, promptCount: 2, pitchCorrect: 0) with { IsMissedNotesRetry = true },
            Session(3),
            Session(4)));

        Assert.Equal(LevelStatus.Passed, report.Levels[0].Status);
    }

    /// <summary>Runs stored before retries were marked do not say what they are, so they count as they always did.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    public void Evaluate_RunsNotKnownToBeMissedNotesRetries_Count(bool? isMissedNotesRetry)
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
            Session(1) with { IsMissedNotesRetry = isMissedNotesRetry },
            Session(2) with { IsMissedNotesRetry = isMissedNotesRetry },
            Session(3) with { IsMissedNotesRetry = isMissedNotesRetry }));

        Assert.Equal(LevelStatus.Passed, report.Levels[0].Status);
    }

    [Fact]
    public void Evaluate_ThreeCleanWeakNoteDrills_PassNothing()
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
            Session(1, pitchCorrect: 5),
            Session(2) with { IsWeakNoteDrill = true },
            Session(3) with { IsWeakNoteDrill = true },
            Session(4) with { IsWeakNoteDrill = true }));

        Assert.Equal(LevelStatus.Recommended, report.Levels[0].Status);
        Assert.False(Assert.Single(report.Levels[0].LastRuns).IsPassed);
    }

    /// <summary>However it went, a drill of the weak notes says nothing about the whole exercise.</summary>
    [Fact]
    public void Evaluate_WeakNoteDrillBetweenPassingRuns_DoesNotBreakTheirRow()
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
            Session(1),
            Session(2, pitchCorrect: 0) with { IsWeakNoteDrill = true },
            Session(3),
            Session(4)));

        Assert.Equal(LevelStatus.Passed, report.Levels[0].Status);
    }

    /// <summary>Runs stored before drills were marked do not say what they are, so they count as they always did.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    public void Evaluate_RunsNotKnownToBeWeakNoteDrills_Count(bool? isWeakNoteDrill)
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
            Session(1) with { IsWeakNoteDrill = isWeakNoteDrill },
            Session(2) with { IsWeakNoteDrill = isWeakNoteDrill },
            Session(3) with { IsWeakNoteDrill = isWeakNoteDrill }));

        Assert.Equal(LevelStatus.Passed, report.Levels[0].Status);
    }

    [Fact]
    public void Evaluate_PassThreshold_IsNinetyPercentInclusive()
    {
        // 9 of 10 prompts is exactly 90%.
        LevelProgressionReport atThreshold = LevelProgression.Evaluate(History(
            Session(1, promptCount: 10, pitchCorrect: 9),
            Session(2, promptCount: 10, pitchCorrect: 9),
            Session(3, promptCount: 10, pitchCorrect: 9)));
        LevelProgressionReport below = LevelProgression.Evaluate(History(
            Session(1, promptCount: 16, pitchCorrect: 14),
            Session(2, promptCount: 16, pitchCorrect: 14),
            Session(3, promptCount: 16, pitchCorrect: 14)));

        Assert.Equal(LevelStatus.Passed, atThreshold.Levels[0].Status);
        Assert.NotEqual(LevelStatus.Passed, below.Levels[0].Status);
    }

    [Fact]
    public void Evaluate_SessionsOfOtherLevels_AreIgnored()
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
            Session(1, pitchCorrect: 8, preset: SightReadingPresetId.OneOctave),
            Session(2, pitchCorrect: 8, staff: Staff.Bass),
            Session(3, pitchCorrect: 8, isGrandStaff: true),
            Session(4, pitchCorrect: 8, mode: NoteReadingMode.PitchAndHold),
            Session(5, pitchCorrect: 8, rhythmPreset: "Basic")));

        Assert.Equal(1, report.Recommended.Level.Number);
        Assert.Equal(0, report.Levels[0].WindowSessionCount);
        Assert.Null(report.Levels[0].AveragePitchPercent);
        Assert.Equal(LevelStatus.Recommended, report.Levels[0].Status);
    }

    [Theory]
    [InlineData("Melodic")]
    [InlineData("Intervallic")]
    [InlineData("Random")]
    [InlineData(null)]
    public void Evaluate_SessionsOfAnyMotion_CountTowardTheLevelOfTheirRange(string? motion)
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
            Session(1, pitchCorrect: 8) with { Motion = motion },
            Session(2, pitchCorrect: 8) with { Motion = motion },
            Session(3, pitchCorrect: 8) with { Motion = motion }));

        Assert.Equal(LevelStatus.Passed, report.Levels[0].Status);
        Assert.Equal(2, report.Recommended.Level.Number);
    }

    [Fact]
    public void Evaluate_OutOfOrderPractice_RecommendsTheFirstUnpassedLevelAndStillMarksTheOtherPassed()
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
            Session(1, pitchCorrect: 8, staff: Staff.Bass),
            Session(2, pitchCorrect: 8, staff: Staff.Bass),
            Session(3, pitchCorrect: 8, staff: Staff.Bass)));

        Assert.Equal(1, report.Recommended.Level.Number);
        Assert.Equal(LevelStatus.Passed, report.Levels[1].Status);
        Assert.Equal(LevelStatus.Recommended, report.Levels[0].Status);
    }

    [Fact]
    public void Evaluate_GrandStaffLevel_MatchesOnlyGrandStaffSessions()
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
            Session(1, pitchCorrect: 8, isGrandStaff: true),
            Session(2, pitchCorrect: 8, isGrandStaff: true),
            Session(3, pitchCorrect: 8, isGrandStaff: true)));

        NoteReadingLevel grand = ExerciseLevelCatalog.NoteReadingLevels.First(level => level.IsGrandStaff && level.PresetId == SightReadingPresetId.FiveNote);
        Assert.Equal(LevelStatus.Passed, report.Levels.Single(level => level.Level == grand).Status);
        Assert.Equal(1, report.Recommended.Level.Number);
    }

    [Fact]
    public void Evaluate_LegacyEntriesWithoutRhythmOrLayout_AreIgnoredBecauseTheyCannotBeMatched()
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
            Session(1, pitchCorrect: 8) with { SchemaVersion = 1, RhythmPreset = null, IsGrandStaff = null, PitchFirstTryCorrectCount = null },
            Session(2, pitchCorrect: 8) with { SchemaVersion = 1, RhythmPreset = null, IsGrandStaff = null, PitchFirstTryCorrectCount = null },
            Session(3, pitchCorrect: 8) with { SchemaVersion = 1, RhythmPreset = null, IsGrandStaff = null, PitchFirstTryCorrectCount = null }));

        Assert.Equal(1, report.Recommended.Level.Number);
        Assert.Equal(0, report.Levels[0].WindowSessionCount);
    }

    [Fact]
    public void Evaluate_EntriesStoredBeforeSessionIds_StillCountTowardTheirLevel()
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
            Session(1, pitchCorrect: 8) with { SchemaVersion = SightReadingSessionSummary.DetailedSchemaVersion },
            Session(2, pitchCorrect: 8) with { SchemaVersion = SightReadingSessionSummary.DetailedSchemaVersion },
            Session(3, pitchCorrect: 8) with { SchemaVersion = SightReadingSessionSummary.DetailedSchemaVersion }));

        Assert.Equal(LevelStatus.Passed, report.Levels[0].Status);
        Assert.Equal(3, report.Levels[0].WindowSessionCount);
    }

    [Fact]
    public void Evaluate_TimedLevel_NeedsEightyPercentTimingCleanAsWellAsPitch()
    {
        NoteReadingLevel timed = ExerciseLevelCatalog.NoteReadingLevels.First(level => level.Mode == NoteReadingMode.PitchAndRhythm);
        SightReadingSessionSummary[] cleanPitchSloppyTiming = Enumerable.Range(1, 3)
            .Select(index => TimedSession(timed, index, pitchCorrect: 10, timingMistakes: 3, promptCount: 10, tempo: 60))
            .ToArray();
        SightReadingSessionSummary[] clean = Enumerable.Range(1, 3)
            .Select(index => TimedSession(timed, index, pitchCorrect: 10, timingMistakes: 2, promptCount: 10, tempo: 60))
            .ToArray();

        LevelProgress sloppy = LevelProgression.Evaluate(History(cleanPitchSloppyTiming)).Levels.Single(level => level.Level == timed);
        LevelProgress good = LevelProgression.Evaluate(History(clean)).Levels.Single(level => level.Level == timed);

        Assert.NotEqual(LevelStatus.Passed, sloppy.Status);
        Assert.Equal(LevelStatus.Passed, good.Status);
        Assert.Equal(80, good.AverageTimingCleanPercent);
    }

    [Fact]
    public void Evaluate_RhythmOnlyLevel_TreatsAnyNonCleanPromptAsATimingMiss()
    {
        NoteReadingLevel rhythmOnly = ExerciseLevelCatalog.NoteReadingLevels.First(level => level.Mode == NoteReadingMode.RhythmOnly);
        // Four skipped prompts of ten are not timing "mistakes" in the counts, but they are not clean either.
        SightReadingSessionSummary[] skipping = Enumerable.Range(1, 3)
            .Select(index => TimedSession(rhythmOnly, index, pitchCorrect: 10, timingMistakes: 0, promptCount: 10, tempo: 60, firstTryCorrect: 6))
            .ToArray();

        LevelProgress progress = LevelProgression.Evaluate(History(skipping)).Levels.Single(level => level.Level == rhythmOnly);

        Assert.NotEqual(LevelStatus.Passed, progress.Status);
        Assert.Equal(60, progress.AverageTimingCleanPercent);
    }

    [Fact]
    public void Evaluate_RhythmOnlySessionsOnTheBassStaff_CountTowardTheRhythmOnlyLevel()
    {
        // Rhythm only plays every note on the staff's centre line without grading pitch, so the staff is cosmetic.
        NoteReadingLevel rhythmOnly = ExerciseLevelCatalog.NoteReadingLevels.First(level => level.Mode == NoteReadingMode.RhythmOnly);
        SightReadingSessionSummary[] onBass = Enumerable.Range(1, 3)
            .Select(index => TimedSession(rhythmOnly, index, pitchCorrect: 10, timingMistakes: 0, promptCount: 10, tempo: 60) with { Staff = Staff.Bass })
            .ToArray();

        LevelProgress progress = LevelProgression.Evaluate(History(onBass)).Levels.Single(level => level.Level == rhythmOnly);

        Assert.Equal(LevelStatus.Passed, progress.Status);
        Assert.Equal(3, progress.WindowSessionCount);
    }

    [Fact]
    public void Evaluate_PitchAndRhythmSessionsOnTheBassStaff_DoNotCountTowardTheTrebleLevel()
    {
        NoteReadingLevel pitchAndRhythm = ExerciseLevelCatalog.NoteReadingLevels.First(level => level.Mode == NoteReadingMode.PitchAndRhythm);
        SightReadingSessionSummary[] onBass = Enumerable.Range(1, 3)
            .Select(index => TimedSession(pitchAndRhythm, index, pitchCorrect: 10, timingMistakes: 0, promptCount: 10, tempo: 60) with { Staff = Staff.Bass })
            .ToArray();

        LevelProgress progress = LevelProgression.Evaluate(History(onBass)).Levels.Single(level => level.Level == pitchAndRhythm);

        Assert.Equal(0, progress.WindowSessionCount);
        Assert.NotEqual(LevelStatus.Passed, progress.Status);
    }

    [Fact]
    public void Evaluate_AllLevelsPassed_KeepsRecommendingTheLastLevel()
    {
        var sessions = new List<SightReadingSessionSummary>();
        int index = 0;
        foreach (NoteReadingLevel level in ExerciseLevelCatalog.NoteReadingLevels)
        {
            for (int repeat = 0; repeat < 3; repeat++)
            {
                sessions.Add(TimedSession(level, index++, pitchCorrect: 10, timingMistakes: 0, promptCount: 10, tempo: level.StartTempoPulsesPerMinute));
            }
        }

        LevelProgressionReport report = LevelProgression.Evaluate(History([.. sessions]));

        Assert.True(report.AllLevelsPassed);
        Assert.Equal(ExerciseLevelCatalog.NoteReadingLevels[^1], report.Recommended.Level);
        Assert.All(report.Levels, level => Assert.Equal(LevelStatus.Passed, level.Status));
    }

    [Fact]
    public void Tempo_UntimedLevel_HasNoRecommendedTempo()
    {
        Assert.Null(LevelProgression.Evaluate(SightReadingHistory.Empty).Recommended.TempoPulsesPerMinute);
    }

    [Fact]
    public void Tempo_TimedLevelWithoutSessions_StartsAtTheLevelsStartTempo()
    {
        NoteReadingLevel timed = ExerciseLevelCatalog.NoteReadingLevels.First(level => level.StartTempoPulsesPerMinute is not null);

        LevelProgress progress = LevelProgression.Evaluate(SightReadingHistory.Empty).Levels.Single(level => level.Level == timed);

        Assert.Equal(timed.StartTempoPulsesPerMinute, progress.RecommendedTempoPulsesPerMinute);
    }

    [Fact]
    public void Tempo_AfterAPassingSession_StepsUpByFive()
    {
        NoteReadingLevel timed = ExerciseLevelCatalog.NoteReadingLevels.First(level => level.Mode == NoteReadingMode.PitchAndRhythm);

        LevelProgress progress = LevelProgression.Evaluate(History(
            TimedSession(timed, 1, pitchCorrect: 10, timingMistakes: 0, promptCount: 10, tempo: 60))).Levels.Single(level => level.Level == timed);

        Assert.Equal(65, progress.RecommendedTempoPulsesPerMinute);
    }

    [Fact]
    public void Tempo_CleanRetryOfTheMissedNotes_DoesNotStepUp()
    {
        NoteReadingLevel timed = ExerciseLevelCatalog.NoteReadingLevels.First(level => level.Mode == NoteReadingMode.PitchAndRhythm);

        LevelProgress progress = LevelProgression.Evaluate(History(
            TimedSession(timed, 1, pitchCorrect: 7, timingMistakes: 3, promptCount: 10, tempo: 60),
            TimedSession(timed, 2, pitchCorrect: 3, timingMistakes: 0, promptCount: 3, tempo: 60) with { IsMissedNotesRetry = true }))
            .Levels.Single(level => level.Level == timed);

        Assert.Equal(60, progress.RecommendedTempoPulsesPerMinute);
    }

    [Fact]
    public void Tempo_CleanWeakNoteDrill_DoesNotStepUp()
    {
        NoteReadingLevel timed = ExerciseLevelCatalog.NoteReadingLevels.First(level => level.Mode == NoteReadingMode.PitchAndRhythm);

        LevelProgress progress = LevelProgression.Evaluate(History(
            TimedSession(timed, 1, pitchCorrect: 7, timingMistakes: 3, promptCount: 10, tempo: 60),
            TimedSession(timed, 2, pitchCorrect: 10, timingMistakes: 0, promptCount: 10, tempo: 60) with { IsWeakNoteDrill = true }))
            .Levels.Single(level => level.Level == timed);

        Assert.Equal(60, progress.RecommendedTempoPulsesPerMinute);
    }

    [Fact]
    public void Tempo_StepUp_IsCappedAtTheLevelsMaximum()
    {
        NoteReadingLevel timed = ExerciseLevelCatalog.NoteReadingLevels.First(level => level.Mode == NoteReadingMode.PitchAndRhythm);
        int maximum = timed.MaximumTempoPulsesPerMinute!.Value;

        LevelProgress progress = LevelProgression.Evaluate(History(
            TimedSession(timed, 1, pitchCorrect: 10, timingMistakes: 0, promptCount: 10, tempo: maximum - 2))).Levels.Single(level => level.Level == timed);

        Assert.Equal(maximum, progress.RecommendedTempoPulsesPerMinute);
    }

    [Fact]
    public void Tempo_TwoSessionsBelowSixtyPercent_StepsDownByFiveFromTheLatest()
    {
        NoteReadingLevel timed = ExerciseLevelCatalog.NoteReadingLevels.First(level => level.Mode == NoteReadingMode.PitchAndRhythm);

        LevelProgress progress = LevelProgression.Evaluate(History(
            TimedSession(timed, 1, pitchCorrect: 10, timingMistakes: 0, promptCount: 10, tempo: 60),
            TimedSession(timed, 2, pitchCorrect: 5, timingMistakes: 4, promptCount: 10, tempo: 70, firstTryCorrect: 4),
            TimedSession(timed, 3, pitchCorrect: 5, timingMistakes: 4, promptCount: 10, tempo: 70, firstTryCorrect: 5))).Levels.Single(level => level.Level == timed);

        Assert.Equal(65, progress.RecommendedTempoPulsesPerMinute);
    }

    [Fact]
    public void Tempo_OnlyOneSessionBelowSixtyPercent_DoesNotStepDown()
    {
        NoteReadingLevel timed = ExerciseLevelCatalog.NoteReadingLevels.First(level => level.Mode == NoteReadingMode.PitchAndRhythm);

        LevelProgress progress = LevelProgression.Evaluate(History(
            TimedSession(timed, 1, pitchCorrect: 10, timingMistakes: 0, promptCount: 10, tempo: 60),
            TimedSession(timed, 2, pitchCorrect: 5, timingMistakes: 4, promptCount: 10, tempo: 70, firstTryCorrect: 4))).Levels.Single(level => level.Level == timed);

        Assert.Equal(65, progress.RecommendedTempoPulsesPerMinute);
    }

    [Fact]
    public void Tempo_StepDown_NeverGoesBelowTheMinimumTempo()
    {
        NoteReadingLevel timed = ExerciseLevelCatalog.NoteReadingLevels.First(level => level.Mode == NoteReadingMode.PitchAndRhythm);

        LevelProgress progress = LevelProgression.Evaluate(History(
            TimedSession(timed, 1, pitchCorrect: 3, timingMistakes: 6, promptCount: 10, tempo: 32, firstTryCorrect: 2),
            TimedSession(timed, 2, pitchCorrect: 3, timingMistakes: 6, promptCount: 10, tempo: 32, firstTryCorrect: 2))).Levels.Single(level => level.Level == timed);

        Assert.Equal(SightReadingExerciseOptions.MinimumTempoPulsesPerMinute, progress.RecommendedTempoPulsesPerMinute);
    }

    [Fact]
    public void Tempo_StrugglingWithoutAnyPassOnRecord_StaysNearTheLatestTempoInsteadOfJumpingUp()
    {
        NoteReadingLevel timed = ExerciseLevelCatalog.NoteReadingLevels.First(level => level.Mode == NoteReadingMode.PitchAndRhythm);

        LevelProgress progress = LevelProgression.Evaluate(History(
            TimedSession(timed, 1, pitchCorrect: 7, timingMistakes: 2, promptCount: 10, tempo: 80, firstTryCorrect: 7))).Levels.Single(level => level.Level == timed);

        Assert.Equal(80, progress.RecommendedTempoPulsesPerMinute);
    }

    [Fact]
    public void Catalog_LevelsAreNumberedFromOneInOrderWithDistinctNamesAndOptions()
    {
        IReadOnlyList<NoteReadingLevel> levels = ExerciseLevelCatalog.NoteReadingLevels;

        Assert.Equal(Enumerable.Range(1, levels.Count), levels.Select(level => level.Number));
        Assert.Equal(levels.Count, levels.Select(level => level.Name).Distinct().Count());
        Assert.Equal(levels.Count, levels.Select(level => level.CreateOptions()).Distinct().Count());
        Assert.Equal(NoteReadingMode.PitchAndOrder, levels[0].Mode);
        Assert.Equal(SightReadingPresetId.FiveNote, levels[0].PresetId);
        Assert.Equal(Staff.Treble, levels[0].Staff);
    }

    [Fact]
    public void Catalog_EveryLevelComposesThroughTheComposerAtItsStartAndMaximumTempo()
    {
        foreach (NoteReadingLevel level in ExerciseLevelCatalog.NoteReadingLevels)
        {
            foreach (int? tempo in new[] { level.StartTempoPulsesPerMinute, level.MaximumTempoPulsesPerMinute })
            {
                Score score = SightReadingExerciseComposer.Compose(level.CreateOptions(tempo), new Random(level.Number));

                Assert.NotEmpty(score.Measures.SelectMany(measure => measure.Notes));
            }
        }
    }

    /// <summary>
    /// The three runs that pass a level have shown what it is about: every sharp or flat of its key in each of them.
    /// </summary>
    [Fact]
    public void Catalog_LevelsInAKey_HoldItsSharpsOrFlatsInEveryRun()
    {
        SightReadingPresetId[] keys =
        [
            SightReadingPresetId.GMajor, SightReadingPresetId.FMajor, SightReadingPresetId.DMajor, SightReadingPresetId.BFlatMajor,
        ];
        NoteReadingLevel[] levels = [.. ExerciseLevelCatalog.NoteReadingLevels.Where(level => keys.Contains(level.PresetId))];
        Assert.Equal(8, levels.Length);
        Assert.All(levels, level =>
        {
            NoteLetter[] signature = [.. SightReadingExerciseComposer.GetRangePitches(level.Staff, level.PresetId)
                .Where(pitch => pitch.Alter != 0).Select(pitch => pitch.Letter).Distinct()];
            foreach (int seed in Enumerable.Range(0, 200))
            {
                foreach (SightReadingMotion motion in new[] { SightReadingMotion.Melodic, SightReadingMotion.Random })
                {
                    Score score = SightReadingExerciseComposer.Compose(level.CreateOptions() with { Motion = motion }, new Random(seed));
                    Assert.Equal(16, ScoreDerivation.Flatten(score).Count);
                    Assert.Subset(ScoreDerivation.Flatten(score).Select(note => note.Pitch.Letter).ToHashSet(), signature.ToHashSet());
                }
            }
        });
    }

    [Fact]
    public void Catalog_TimedLevelsHaveAStartTempoWithinRangeAndNotAboveTheirMaximum()
    {
        foreach (ExerciseLevel level in Enum.GetValues<PracticeExerciseKind>().SelectMany(ExerciseLevelCatalog.GetLevels))
        {
            bool graded = level.Mode.GetGradedAxes() != GradedAxes.Pitch && level.Mode != NoteReadingMode.Off;
            Assert.Equal(graded, level.StartTempoPulsesPerMinute is not null);
            Assert.Equal(graded, level.MaximumTempoPulsesPerMinute is not null);
            if (level.StartTempoPulsesPerMinute is { } start && level.MaximumTempoPulsesPerMinute is { } maximum)
            {
                Assert.InRange(start, SightReadingExerciseOptions.MinimumTempoPulsesPerMinute, maximum);
                Assert.True(maximum <= SightReadingExerciseOptions.MaximumTempoPulsesPerMinute);
            }
        }
    }

    [Fact]
    public void Catalog_FollowsTheBeginnerLadder()
    {
        Assert.Equal(
            """
            1 Five notes · Treble · Pitch only
            2 Five notes · Bass · Pitch only
            3 Five notes · Grand staff · Pitch only
            4 One octave · Treble · Pitch only
            5 One octave · Bass · Pitch only
            6 One octave · Grand staff · Pitch only
            7 Rhythm only · Quarter notes
            8 Rhythm only · Basic 4/4
            9 Rhythm only · 2/4 time
            10 Five notes · Treble · Pitch + rhythm · Basic 4/4
            11 Five notes · Bass · Pitch + rhythm · Basic 4/4
            12 Rhythm only · 3/4 time
            13 G major · Treble · Pitch only
            14 G major · Bass · Pitch only
            15 F major · Treble · Pitch only
            16 F major · Bass · Pitch only
            17 A minor · Treble · Pitch only
            18 A minor · Bass · Pitch only
            19 Five notes · Treble · Pitch + hold + rhythm · Basic 4/4
            20 Five notes · Bass · Pitch + hold + rhythm · Basic 4/4
            21 Rhythm only · Extended 4/4
            22 D major · Treble · Pitch only
            23 D major · Bass · Pitch only
            24 Five notes · Grand staff · Hands together · Pitch only
            25 B♭ major · Treble · Pitch only
            26 B♭ major · Bass · Pitch only
            27 Ledger lines · Treble · Pitch only
            28 Ledger lines · Bass · Pitch only
            29 Rhythm only · 6/8
            30 Five notes · Treble · Pitch + rhythm · 6/8
            31 Five notes · Bass · Pitch + rhythm · 6/8
            32 Accidentals · Treble · Pitch only
            33 Accidentals · Bass · Pitch only
            34 Chords · Treble · Pitch only
            35 Chords · Bass · Pitch only
            36 Rhythm only · Syncopated 4/4
            """.ReplaceLineEndings("\n"),
            string.Join('\n', ExerciseLevelCatalog.NoteReadingLevels.Select(level => $"{level.Number} {level.Name}")));
    }

    /// <summary>A name is all the learner sees of the settings, so it has to agree with them.</summary>
    [Fact]
    public void Catalog_EveryName_SaysWhatTheLevelAsksFor()
    {
        Assert.All(ExerciseLevelCatalog.NoteReadingLevels, level =>
        {
            string staff = level.IsGrandStaff ? "Grand staff" : SightReadingLabels.StaffName(level.Staff);
            string notes = $"{SightReadingLabels.Preset(level.PresetId)} · {staff}{(level.IsHandsTogether ? " · Hands together" : string.Empty)}";
            string rhythm = level.RhythmPreset switch
            {
                SightReadingRhythmPreset.Fixed => "Quarter notes",
                SightReadingRhythmPreset.Compound => "6/8",
                _ => SightReadingLabels.RhythmPreset(level.RhythmPreset),
            };
            string mode = SightReadingLabels.Mode(level.Mode);
            Assert.Equal(
                level.Mode switch
                {
                    NoteReadingMode.PitchAndOrder => $"{notes} · {mode}",
                    NoteReadingMode.RhythmOnly => $"{mode} · {rhythm}",
                    _ => $"{notes} · {mode} · {rhythm}",
                },
                level.Name);
        });
    }

    /// <summary>
    /// The 23 levels as they were until 2026-12-25, each with the run it stored. Levels were added between them and some
    /// moved, but three passing runs from before still pass the same exercise, and no other.
    /// </summary>
    [Theory]
    [InlineData("Five notes · Treble · Pitch only", "FiveNote", Staff.Treble, false, NoteReadingMode.PitchAndOrder, "Fixed")]
    [InlineData("Five notes · Bass · Pitch only", "FiveNote", Staff.Bass, false, NoteReadingMode.PitchAndOrder, "Fixed")]
    [InlineData("Five notes · Grand staff · Pitch only", "FiveNote", Staff.Treble, true, NoteReadingMode.PitchAndOrder, "Fixed")]
    [InlineData("One octave · Treble · Pitch only", "OneOctave", Staff.Treble, false, NoteReadingMode.PitchAndOrder, "Fixed")]
    [InlineData("One octave · Bass · Pitch only", "OneOctave", Staff.Bass, false, NoteReadingMode.PitchAndOrder, "Fixed")]
    [InlineData("Rhythm only · Quarter notes", "FiveNote", Staff.Treble, false, NoteReadingMode.RhythmOnly, "Fixed")]
    [InlineData("Rhythm only · Basic 4/4", "FiveNote", Staff.Treble, false, NoteReadingMode.RhythmOnly, "Basic")]
    [InlineData("Five notes · Treble · Pitch + rhythm · Basic 4/4", "FiveNote", Staff.Treble, false, NoteReadingMode.PitchAndRhythm, "Basic")]
    [InlineData("G major · Treble · Pitch only", "GMajor", Staff.Treble, false, NoteReadingMode.PitchAndOrder, "Fixed")]
    [InlineData("F major · Treble · Pitch only", "FMajor", Staff.Treble, false, NoteReadingMode.PitchAndOrder, "Fixed")]
    [InlineData("Ledger lines · Treble · Pitch only", "LedgerLines", Staff.Treble, false, NoteReadingMode.PitchAndOrder, "Fixed")]
    [InlineData("Chords · Treble · Pitch only", "Chords", Staff.Treble, false, NoteReadingMode.PitchAndOrder, "Fixed")]
    [InlineData("Rhythm only · 6/8", "FiveNote", Staff.Treble, false, NoteReadingMode.RhythmOnly, "Compound")]
    [InlineData("Five notes · Treble · Pitch + rhythm · 6/8", "FiveNote", Staff.Treble, false, NoteReadingMode.PitchAndRhythm, "Compound")]
    [InlineData("Five notes · Treble · Pitch + hold + rhythm · Basic 4/4", "FiveNote", Staff.Treble, false, NoteReadingMode.PitchHoldAndRhythm, "Basic")]
    [InlineData("D major · Treble · Pitch only", "DMajor", Staff.Treble, false, NoteReadingMode.PitchAndOrder, "Fixed")]
    [InlineData("B♭ major · Treble · Pitch only", "BFlatMajor", Staff.Treble, false, NoteReadingMode.PitchAndOrder, "Fixed")]
    [InlineData("A minor · Treble · Pitch only", "AMinor", Staff.Treble, false, NoteReadingMode.PitchAndOrder, "Fixed")]
    [InlineData("Accidentals · Treble · Pitch only", "Accidentals", Staff.Treble, false, NoteReadingMode.PitchAndOrder, "Fixed")]
    [InlineData("Rhythm only · Extended 4/4", "FiveNote", Staff.Treble, false, NoteReadingMode.RhythmOnly, "Extended")]
    [InlineData("Rhythm only · 3/4 time", "FiveNote", Staff.Treble, false, NoteReadingMode.RhythmOnly, "ThreeFour")]
    [InlineData("Rhythm only · 2/4 time", "FiveNote", Staff.Treble, false, NoteReadingMode.RhythmOnly, "TwoFour")]
    [InlineData("Rhythm only · Syncopated 4/4", "FiveNote", Staff.Treble, false, NoteReadingMode.RhythmOnly, "Syncopated")]
    public void Evaluate_RunsStoredByAnEarlierLadder_StillPassTheirLevel(
        string name, string presetId, Staff staff, bool isGrandStaff, NoteReadingMode mode, string rhythmPreset)
    {
        SightReadingSessionSummary[] runs = Enumerable.Range(1, 3)
            .Select(index => Session(index, staff: staff, isGrandStaff: isGrandStaff, mode: mode, rhythmPreset: rhythmPreset) with
            {
                PresetId = presetId,
            })
            .ToArray();
        Assert.All(runs, run => Assert.Null(run.IsHandsTogether));

        LevelProgressionReport report = LevelProgression.Evaluate(SightReadingHistory.FromJson(History(runs).ToJson()));

        Assert.Equal(name, Assert.Single(report.Levels, level => level.Status == LevelStatus.Passed).Level.Name);
    }

    /// <summary>The same notes, but both staves at once is another exercise than one after the other.</summary>
    [Theory]
    [InlineData(null, "Five notes · Grand staff · Pitch only")]
    [InlineData(false, "Five notes · Grand staff · Pitch only")]
    [InlineData(true, "Five notes · Grand staff · Hands together · Pitch only")]
    public void Evaluate_GrandStaffRun_CountsWhereItsHandsBelong(bool? isHandsTogether, string expected)
    {
        LevelProgressionReport report = LevelProgression.Evaluate(History(
            Session(1, isGrandStaff: true) with { IsHandsTogether = isHandsTogether }));

        Assert.Equal(expected, Assert.Single(report.Levels, level => level.WindowSessionCount == 1).Level.Name);
    }

    [Fact]
    public void PassRule_ConstantsLiveInOneRecordWithTheDocumentedDefaults()
    {
        LevelProgressionRules rules = LevelProgressionRules.Default;

        Assert.Equal(3, rules.RequiredSessions);
        Assert.Equal(90, rules.MinimumPitchFirstTryPercent);
        Assert.Equal(80, rules.MinimumTimingCleanPercent);
        Assert.Equal(5, rules.TempoStepPulses);
        Assert.Equal(60, rules.StruggleBelowPercent);
        Assert.Equal(2, rules.StruggleSessionCount);
    }

    private static SightReadingHistory History(params SightReadingSessionSummary[] sessions)
    {
        SightReadingHistory history = SightReadingHistory.Empty;
        foreach (SightReadingSessionSummary session in sessions)
        {
            history = history.WithCompletedSession(session);
        }

        return history;
    }

    private static SightReadingSessionSummary Session(
        int index,
        int promptCount = 8,
        int pitchCorrect = 8,
        SightReadingPresetId preset = SightReadingPresetId.FiveNote,
        Staff staff = Staff.Treble,
        bool isGrandStaff = false,
        NoteReadingMode mode = NoteReadingMode.PitchAndOrder,
        string rhythmPreset = "Fixed") =>
        new(
            SightReadingSessionSummary.CurrentSchemaVersion,
            Guid.NewGuid(),
            Start.AddHours(index),
            preset.ToString(),
            staff,
            mode,
            promptCount,
            TimeSpan.FromSeconds(30),
            pitchCorrect,
            promptCount - pitchCorrect,
            [])
        {
            RhythmPreset = rhythmPreset,
            IsGrandStaff = isGrandStaff,
            PitchFirstTryCorrectCount = pitchCorrect,
            TimingMistakeCount = 0,
        };

    private static SightReadingSessionSummary[] ScaleRuns(int firstIndex, int count) =>
        Enumerable.Range(firstIndex, count)
            .Select(index => Session(index, promptCount: 15, pitchCorrect: 15) with { PresetId = "CMajorScale" })
            .ToArray();

    private static SightReadingSessionSummary TimedSession(
        NoteReadingLevel level,
        int index,
        int pitchCorrect,
        int timingMistakes,
        int promptCount,
        int? tempo,
        int? firstTryCorrect = null) =>
        Session(
            index,
            promptCount,
            pitchCorrect,
            level.PresetId,
            level.Staff,
            level.IsGrandStaff,
            level.Mode,
            level.RhythmPreset.ToString()) with
        {
            IsHandsTogether = level.IsHandsTogether,
            TempoBeatsPerMinute = tempo,
            TimingMistakeCount = timingMistakes,
            FirstTryCorrectCount = firstTryCorrect ?? (promptCount - timingMistakes),
        };
}
