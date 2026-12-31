using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Practice;

namespace Pianoer.Tests.UnitTests;

public sealed class SightReadingLabelsTests
{
    [Fact]
    public void Preset_EveryMember_HasDistinctNonBlankLabelAndNoBlankHint()
    {
        SightReadingPresetId[] members = Enum.GetValues<SightReadingPresetId>();

        string[] labels = members.Select(SightReadingLabels.Preset).ToArray();

        Assert.All(labels, label => Assert.False(string.IsNullOrWhiteSpace(label)));
        Assert.Equal(labels.Length, labels.Distinct().Count());
        Assert.All(members, member => Assert.True(SightReadingLabels.PresetHint(member) is null or { Length: > 0 }));
    }

    [Fact]
    public void Mode_EveryMember_HasDistinctNonBlankLabelAndNoBlankHint()
    {
        NoteReadingMode[] members = Enum.GetValues<NoteReadingMode>();

        string[] labels = members.Select(SightReadingLabels.Mode).ToArray();

        Assert.All(labels, label => Assert.False(string.IsNullOrWhiteSpace(label)));
        Assert.Equal(labels.Length, labels.Distinct().Count());
        Assert.All(members, member => Assert.True(SightReadingLabels.ModeHint(member) is null or { Length: > 0 }));
    }

    [Fact]
    public void RhythmPreset_EveryMember_HasDistinctNonBlankLabelAndNoBlankHint()
    {
        SightReadingRhythmPreset[] members = Enum.GetValues<SightReadingRhythmPreset>();

        string[] labels = members.Select(SightReadingLabels.RhythmPreset).ToArray();

        Assert.All(labels, label => Assert.False(string.IsNullOrWhiteSpace(label)));
        Assert.Equal(labels.Length, labels.Distinct().Count());
        Assert.All(members, member => Assert.True(SightReadingLabels.RhythmPresetHint(member) is null or { Length: > 0 }));
    }

    [Fact]
    public void Motion_EveryMember_HasDistinctNonBlankLabelAndNoBlankHint()
    {
        SightReadingMotion[] members = Enum.GetValues<SightReadingMotion>();

        string[] labels = members.Select(SightReadingLabels.Motion).ToArray();

        Assert.All(labels, label => Assert.False(string.IsNullOrWhiteSpace(label)));
        Assert.Equal(labels.Length, labels.Distinct().Count());
        Assert.All(members, member => Assert.True(SightReadingLabels.MotionHint(member) is null or { Length: > 0 }));
    }

    /// <summary>The hints the select lists show on a second line, which used to follow the label in brackets.</summary>
    [Fact]
    public void Hints_ForTheListsSecondLine_KeepTheirWording()
    {
        Assert.Equal("any timing", SightReadingLabels.ModeHint(NoteReadingMode.PitchAndOrder));
        Assert.Equal("waits for you to play", SightReadingLabels.PacingHint(ExercisePacing.WaitForMe));
        Assert.Equal("keeps going, grades missed and extra notes", SightReadingLabels.PacingHint(ExercisePacing.PlayAlong));
        Assert.Equal("dotted half, quarter rest", SightReadingLabels.RhythmPresetHint(SightReadingRhythmPreset.ThreeFour));
        Assert.Equal("starter", SightReadingLabels.PresetHint(SightReadingPresetId.FiveNote));
        Assert.Equal("jumps of one size", SightReadingLabels.MotionHint(SightReadingMotion.Intervallic));
        Assert.Null(SightReadingLabels.RhythmPresetHint(SightReadingRhythmPreset.Fixed));
    }

    [Fact]
    public void Hands_EveryMember_HasDistinctNonBlankLabel()
    {
        string[] scaleLabels = Enum.GetValues<ScaleHands>().Select(SightReadingLabels.ScaleHands).ToArray();
        string[] chordLabels = Enum.GetValues<ChordExerciseHands>().Select(SightReadingLabels.ChordHands).ToArray();

        Assert.All([.. scaleLabels, .. chordLabels], label => Assert.False(string.IsNullOrWhiteSpace(label)));
        Assert.Equal(scaleLabels.Length, scaleLabels.Distinct().Count());
        Assert.Equal(chordLabels.Length, chordLabels.Distinct().Count());
    }

    [Fact]
    public void Motion_UndefinedValue_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SightReadingLabels.Motion((SightReadingMotion)99));
    }

    [Fact]
    public void IntervalSize_EverySupportedSize_HasADistinctNonBlankLabel()
    {
        string[] labels = Enumerable
            .Range(SightReadingExerciseOptions.MinimumIntervalSteps, SightReadingExerciseOptions.MaximumIntervalSteps)
            .Select(SightReadingLabels.IntervalSize)
            .ToArray();

        Assert.All(labels, label => Assert.False(string.IsNullOrWhiteSpace(label)));
        Assert.Equal(labels.Length, labels.Distinct().Count());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void IntervalSize_UnsupportedSize_Throws(int steps)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SightReadingLabels.IntervalSize(steps));
    }

    [Fact]
    public void DescribeSession_NonRandomMotion_NamesTheMotion()
    {
        SightReadingSessionSummary melodic = CreateSummary() with { Motion = "Melodic" };
        SightReadingSessionSummary random = CreateSummary() with { Motion = "Random" };
        SightReadingSessionSummary untracked = CreateSummary();

        Assert.Contains(SightReadingLabels.Motion(SightReadingMotion.Melodic), SightReadingLabels.DescribeSession(melodic).Details);
        Assert.DoesNotContain(SightReadingLabels.Motion(SightReadingMotion.Random), SightReadingLabels.DescribeSession(random).Details);
        Assert.Equal(SightReadingLabels.DescribeSession(untracked), SightReadingLabels.DescribeSession(random));
    }

    [Fact]
    public void DescribeSession_UnrecognizedMotion_FallsBackToTheStoredName()
    {
        SightReadingSessionSummary entry = CreateSummary() with { Motion = "FutureMotion" };

        Assert.Contains("FutureMotion", SightReadingLabels.DescribeSession(entry).Details);
    }

    [Fact]
    public void DescribeSession_Scale_NamesTheScaleAndItsHand()
    {
        SightReadingSessionSummary entry = CreateSummary() with
        {
            PresetId = "FSharpHarmonicMinorScale",
            Staff = Staff.Bass,
        };

        Assert.Equal("F♯ harmonic minor scale · Bass", SightReadingLabels.DescribeSession(entry).Name);
    }

    [Theory]
    [InlineData("CMajorScale", "C major")]
    [InlineData("GMajorScale", "G major (1 sharp)")]
    [InlineData("CSharpNaturalMinorScale", "C♯ natural minor (4 sharps)")]
    [InlineData("FMajorScale", "F major (1 flat)")]
    [InlineData("EFlatHarmonicMinorScale", "E♭ harmonic minor (6 flats)")]
    public void ScaleOption_EachKey_SaysItsKeySignature(string scaleId, string expected)
    {
        Assert.Equal(expected, SightReadingLabels.ScaleOption(ScaleCatalog.Find(scaleId)!));
    }

    [Fact]
    public void ScaleType_EveryMember_HasADistinctLabel()
    {
        string[] labels = Enum.GetValues<ScaleType>().Select(SightReadingLabels.ScaleType).ToArray();

        Assert.Equal(labels.Length, labels.Distinct().Count());
        Assert.Throws<ArgumentOutOfRangeException>(() => SightReadingLabels.ScaleType((ScaleType)999));
    }

    /// <summary>The Range and Rhythm lists. Their members are enumerated so that a new one cannot be left out of its list.</summary>
    [Fact]
    public void LadderPresetsAndRhythms_ListEveryMemberInTheOrderOfTheGuidedPath()
    {
        Assert.Equal(Enum.GetValues<SightReadingPresetId>().Order(), SightReadingLabels.LadderPresets.Order());
        Assert.Equal(Enum.GetValues<SightReadingRhythmPreset>().Order(), SightReadingLabels.LadderRhythms.Order());
        Assert.Equal(
            ExerciseLevelCatalog.NoteReadingLevels.Select(level => level.PresetId).Distinct(),
            SightReadingLabels.LadderPresets);
        Assert.Equal(
            ExerciseLevelCatalog.NoteReadingLevels.Where(level => level.IsTimed).Select(level => level.RhythmPreset).Distinct(),
            SightReadingLabels.LadderRhythms);
    }

    [Fact]
    public void LadderModes_ListTheFiveSelectableModesInLearningOrder()
    {
        Assert.Equal(
            [
                NoteReadingMode.PitchAndOrder,
                NoteReadingMode.RhythmOnly,
                NoteReadingMode.PitchAndRhythm,
                NoteReadingMode.PitchAndHold,
                NoteReadingMode.PitchHoldAndRhythm,
            ],
            SightReadingLabels.LadderModes);
    }

    [Fact]
    public void ModeHint_RhythmOnly_TellsTheLearnerToTapOnAnyKey()
    {
        Assert.Contains("any key", SightReadingLabels.ModeHint(NoteReadingMode.RhythmOnly));
    }

    [Fact]
    public void Mode_FullGradingMode_IsNamedForAllThreeSkills()
    {
        Assert.Equal("Pitch + hold + rhythm", SightReadingLabels.Mode(NoteReadingMode.PitchHoldAndRhythm));
    }

    [Fact]
    public void Verdict_EveryMember_HasADistinctNonBlankLabel()
    {
        string[] labels = Enum.GetValues<Verdict>().Select(SightReadingLabels.Verdict).ToArray();

        Assert.All(labels, label => Assert.False(string.IsNullOrWhiteSpace(label)));
        Assert.Equal(labels.Length, labels.Distinct().Count());
    }

    [Theory]
    [InlineData(Verdict.Correct, "Correct")]
    [InlineData(Verdict.WrongPitch, "Wrong pitch")]
    [InlineData(Verdict.Early, "Early")]
    [InlineData(Verdict.Late, "Late")]
    [InlineData(Verdict.TooShort, "Too short")]
    [InlineData(Verdict.TooLong, "Too long")]
    [InlineData(Verdict.Missed, "Missed")]
    [InlineData(Verdict.Extra, "Extra")]
    public void Verdict_PracticePanelWording_IsKeptExactly(Verdict verdict, string expected)
    {
        Assert.Equal(expected, SightReadingLabels.Verdict(verdict));
    }

    [Fact]
    public void Verdict_UndefinedValue_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SightReadingLabels.Verdict((Verdict)99));
    }

    [Fact]
    public void DescribeVerdictCounts_ListsOnlyNonZeroCountsInVerdictOrder()
    {
        var counts = new Dictionary<Verdict, int>
        {
            [Verdict.Missed] = 1,
            [Verdict.Correct] = 6,
            [Verdict.Late] = 1,
            [Verdict.Extra] = 0,
            [Verdict.TooLong] = 2,
        };

        Assert.Equal(
            "Correct 6 · Late 1 · Too long 2 · Missed 1",
            SightReadingLabels.DescribeVerdictCounts(counts));
    }

    [Fact]
    public void DescribeVerdictCounts_AllZero_IsEmpty()
    {
        Assert.Equal(
            string.Empty,
            SightReadingLabels.DescribeVerdictCounts(new Dictionary<Verdict, int> { [Verdict.Correct] = 0 }));
    }

    [Theory]
    [InlineData(LevelStatus.NotTried)]
    [InlineData(LevelStatus.InProgress)]
    [InlineData(LevelStatus.Recommended)]
    [InlineData(LevelStatus.Passed)]
    public void LevelStatus_EveryMember_HasALabelThatNeverSaysLocked(LevelStatus status)
    {
        string label = SightReadingLabels.LevelStatus(status);

        Assert.False(string.IsNullOrWhiteSpace(label));
        Assert.DoesNotContain("lock", label, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LevelStatus_EveryDefinedMember_IsCovered()
    {
        foreach (LevelStatus status in Enum.GetValues<LevelStatus>())
        {
            _ = SightReadingLabels.LevelStatus(status);
        }
    }

    [Fact]
    public void DescribeLevelProgress_PassedLevel_NamesTheLevelThePercentAndTheSessions()
    {
        NoteReadingLevel level = ExerciseLevelCatalog.NoteReadingLevels[0];
        var progress = new LevelProgress(level, LevelStatus.Passed, Runs(3), 94.4, null, null);

        string text = SightReadingLabels.DescribeLevelProgress(progress);

        // The last sessions of a level passed long ago need not be the ones that passed it.
        Assert.Equal("Passed: Five notes · Treble · Pitch only · 94% over your last 3 sessions", text);
    }

    [Fact]
    public void DescribeLevelProgress_OneSession_IsNotCounted()
    {
        var progress = new LevelProgress(ExerciseLevelCatalog.NoteReadingLevels[0], LevelStatus.Recommended, Runs(1), 88, null, null);

        Assert.EndsWith("88% over your last session", SightReadingLabels.DescribeLevelProgress(progress), StringComparison.Ordinal);
    }

    [Fact]
    public void DescribeLevelProgress_RecommendedTimedLevel_MentionsTheRecommendedTempoInItsUnit()
    {
        NoteReadingLevel simple = ExerciseLevelCatalog.NoteReadingLevels.First(level => level.RhythmPreset == SightReadingRhythmPreset.Basic);
        NoteReadingLevel compound = ExerciseLevelCatalog.NoteReadingLevels.First(level => level.RhythmPreset == SightReadingRhythmPreset.Compound);

        string simpleText = SightReadingLabels.DescribeLevelProgress(
            new LevelProgress(simple, LevelStatus.Recommended, [], null, null, 65));
        string compoundText = SightReadingLabels.DescribeLevelProgress(
            new LevelProgress(compound, LevelStatus.Recommended, [], null, null, 45));

        Assert.Contains("♩ = 65", simpleText);
        Assert.Contains("♩. = 45", compoundText);
    }

    [Fact]
    public void DescribeLevelProgress_NeverTriedAndInProgress_AreReadableWithoutNumbers()
    {
        NoteReadingLevel level = ExerciseLevelCatalog.NoteReadingLevels[0];

        string notTried = SightReadingLabels.DescribeLevelProgress(new LevelProgress(level, LevelStatus.NotTried, [], null, null, null));
        string inProgress = SightReadingLabels.DescribeLevelProgress(new LevelProgress(level, LevelStatus.InProgress, Runs(2), 72, null, null));

        Assert.False(string.IsNullOrWhiteSpace(notTried));
        Assert.Contains("72%", inProgress);
    }

    [Theory]
    [InlineData(LevelStatus.Passed, 3, 3, "Passed")]
    [InlineData(LevelStatus.Recommended, 0, 0, "Next step")]
    [InlineData(LevelStatus.Recommended, 2, 3, "Next step · 2 of 3 runs passed")]
    [InlineData(LevelStatus.InProgress, 0, 2, "In progress · 0 of 2 runs passed")]
    [InlineData(LevelStatus.InProgress, 1, 1, "In progress · 1 of 1 run passed")]
    [InlineData(LevelStatus.NotTried, 0, 0, "Not tried yet")]
    public void DescribeLevelStatus_NamesTheStatusAndHowManyOfTheLastRunsPassed(
        LevelStatus status,
        int passedCount,
        int runCount,
        string expected)
    {
        LevelRun[] lastRuns = [.. Runs(passedCount), .. Runs(runCount - passedCount).Select(run => run with { IsPassed = false })];

        Assert.Equal(
            expected,
            SightReadingLabels.DescribeLevelStatus(new LevelProgress(ExerciseLevelCatalog.NoteReadingLevels[0], status, lastRuns, null, null, null)));
    }

    [Theory]
    [InlineData(1, "Five notes", "Treble")]
    [InlineData(3, "Five notes", "Grand staff")]
    [InlineData(7, "Rhythm only", "Quarter notes")]
    [InlineData(19, "Five notes", "Treble · Pitch + hold + rhythm · Basic 4/4")]
    [InlineData(24, "Five notes", "Grand staff · Hands together")]
    public void DescribeLevel_SplitsTheNameAndLeavesOutPitchOnly(int number, string expectedName, string expectedDetails)
    {
        NoteReadingLevel level = ExerciseLevelCatalog.NoteReadingLevels.Single(level => level.Number == number);

        Assert.Equal(new SessionDescription(expectedName, expectedDetails), SightReadingLabels.DescribeLevel(level));
    }

    [Fact]
    public void DescribeLevel_ScalesAndChords_AreNamedByTheirKeyFirst()
    {
        Assert.Equal(
            new SessionDescription("C major", "Both\u00a0hands, divergent"),
            SightReadingLabels.DescribeLevel(ExerciseLevelCatalog.ScaleLevels[2]));
        Assert.Equal(
            new SessionDescription("A minor", "i–iv–V–i · Both\u00a0hands"),
            SightReadingLabels.DescribeLevel(ExerciseLevelCatalog.ChordLevels[9]));
        Assert.Equal(
            new SessionDescription("C major", "Inversions · Right\u00a0hand"),
            SightReadingLabels.DescribeLevel(ExerciseLevelCatalog.ChordLevels[3]));
        Assert.Equal(
            new SessionDescription("C major", "I–IV–V–I · Arpeggios · Both\u00a0hands"),
            SightReadingLabels.DescribeLevel(ExerciseLevelCatalog.ChordLevels[18]));
    }

    [Fact]
    public void LevelExercise_AwayFromItsPath_SaysWhichLevelsAreScales()
    {
        Assert.Equal("C major scale · Both hands, divergent", SightReadingLabels.LevelExercise(ExerciseLevelCatalog.ScaleLevels[2]));
        Assert.Equal("G major · I–V–vi–IV · Both hands", SightReadingLabels.LevelExercise(ExerciseLevelCatalog.ChordLevels[15]));
        Assert.Equal("G major · Treble · Pitch only", SightReadingLabels.LevelExercise(ExerciseLevelCatalog.NoteReadingLevels[12]));
    }

    [Fact]
    public void Metronome_EveryMember_HasDistinctNonBlankLabelAndHint()
    {
        ExerciseMetronome[] members = Enum.GetValues<ExerciseMetronome>();

        foreach (string[] texts in new[]
        {
            members.Select(SightReadingLabels.Metronome).ToArray(),
            members.Select(SightReadingLabels.MetronomeHint).ToArray(),
        })
        {
            Assert.All(texts, text => Assert.False(string.IsNullOrWhiteSpace(text)));
            Assert.Equal(texts.Length, texts.Distinct().Count());
        }
    }

    [Fact]
    public void Pacing_EveryMember_HasDistinctNonBlankLabelAndNoBlankHint()
    {
        ExercisePacing[] members = Enum.GetValues<ExercisePacing>();

        string[] labels = members.Select(SightReadingLabels.Pacing).ToArray();

        Assert.All(labels, label => Assert.False(string.IsNullOrWhiteSpace(label)));
        Assert.Equal(labels.Length, labels.Distinct().Count());
        Assert.All(members, member => Assert.True(SightReadingLabels.PacingHint(member) is null or { Length: > 0 }));
    }

    [Fact]
    public void DescribeSession_PlayAlongEntry_NamesThePacing()
    {
        SightReadingSessionSummary summary = CreateSummary() with
        {
            Mode = NoteReadingMode.PitchAndRhythm,
            Pacing = SightReadingExerciseCoordinator.PlayAlongPacingName,
        };

        Assert.Contains("Play along", SightReadingLabels.DescribeSession(summary).Details);
    }

    [Fact]
    public void DescribeSession_WaitForMeEntry_DoesNotMentionPacing()
    {
        SightReadingSessionSummary summary = CreateSummary() with { Mode = NoteReadingMode.PitchAndRhythm };

        Assert.DoesNotContain("Play along", SightReadingLabels.DescribeSession(summary).Details);
        Assert.DoesNotContain("Wait for me", SightReadingLabels.DescribeSession(summary).Details);
    }

    [Theory]
    [InlineData(Staff.Treble, "Treble")]
    [InlineData(Staff.Bass, "Bass")]
    public void StaffName_EachStaff_IsReadable(Staff staff, string expected)
    {
        Assert.Equal(expected, SightReadingLabels.StaffName(staff));
    }

    [Fact]
    public void IsTimingGraded_UndefinedMode_IsFalseInsteadOfThrowing()
    {
        Assert.False(SightReadingLabels.IsTimingGraded((NoteReadingMode)999));
    }

    [Fact]
    public void Preset_UndefinedValue_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SightReadingLabels.Preset((SightReadingPresetId)999));
    }

    [Theory]
    [InlineData(NoteReadingMode.Off, false)]
    [InlineData(NoteReadingMode.PitchAndOrder, false)]
    [InlineData(NoteReadingMode.PitchAndHold, true)]
    [InlineData(NoteReadingMode.PitchHoldAndRhythm, true)]
    [InlineData(NoteReadingMode.PitchAndRhythm, true)]
    [InlineData(NoteReadingMode.RhythmOnly, true)]
    public void IsTimingGraded_EachMode_MatchesWhetherTimingIsJudged(NoteReadingMode mode, bool expected)
    {
        Assert.Equal(expected, SightReadingLabels.IsTimingGraded(mode));
    }

    [Theory]
    [InlineData(SightReadingRhythmPreset.Fixed, 60, "♩ = 60")]
    [InlineData(SightReadingRhythmPreset.Basic, 90, "♩ = 90")]
    [InlineData(SightReadingRhythmPreset.Compound, 40, "♩. = 40")]
    public void Tempo_UsesTheRhythmPresetsPulseUnit(SightReadingRhythmPreset rhythmPreset, int pulses, string expected)
    {
        Assert.Equal(expected, SightReadingLabels.Tempo(pulses, rhythmPreset));
    }

    [Fact]
    public void DescribeSession_CurrentPitchOnlyEntry_ListsPresetStaffAndMode()
    {
        SightReadingSessionSummary summary = CreateSummary() with { RhythmPreset = "Fixed", IsGrandStaff = false };

        Assert.Equal(new SessionDescription("Five notes · Treble", "Pitch only"), SightReadingLabels.DescribeSession(summary));
    }

    [Fact]
    public void DescribeSession_RhythmEntryWithTempo_ListsRhythmPresetAndTempo()
    {
        SightReadingSessionSummary summary = CreateSummary() with
        {
            Mode = NoteReadingMode.PitchHoldAndRhythm,
            RhythmPreset = "Basic",
            IsGrandStaff = false,
            TempoBeatsPerMinute = 60,
        };

        Assert.Equal("Pitch + hold + rhythm · Basic 4/4 · ♩ = 60", SightReadingLabels.DescribeSession(summary).Details);
    }

    [Fact]
    public void DescribeSession_RhythmOnlyEntry_OmitsThePitchRangeItNeverUsed()
    {
        SightReadingSessionSummary summary = CreateSummary() with
        {
            Mode = NoteReadingMode.RhythmOnly,
            TempoBeatsPerMinute = 80,
        };

        Assert.Equal(new SessionDescription("Rhythm only", "Treble · ♩ = 80"), SightReadingLabels.DescribeSession(summary));
    }

    [Fact]
    public void DescribeSession_GrandStaffEntry_NamesTheGrandStaffInsteadOfTheStoredStaff()
    {
        SightReadingSessionSummary summary = CreateSummary() with { IsGrandStaff = true };

        Assert.Equal("Five notes · Grand staff", SightReadingLabels.DescribeSession(summary).Name);
    }

    [Theory]
    [InlineData(true, "Hands together · Pitch only")]
    [InlineData(false, "Pitch only")]
    [InlineData(null, "Pitch only")]
    public void DescribeSession_GrandStaffEntry_SaysWhenTheHandsPlayedTogether(bool? isHandsTogether, string expected)
    {
        SightReadingSessionSummary summary = CreateSummary() with { IsGrandStaff = true, IsHandsTogether = isHandsTogether };

        Assert.Equal(expected, SightReadingLabels.DescribeSession(summary).Details);
    }

    [Fact]
    public void DescribeSession_LegacyEntry_MarksItAsOlderSessionWithoutFailing()
    {
        SightReadingSessionSummary summary = CreateSummary() with
        {
            SchemaVersion = SightReadingSessionSummary.LegacySchemaVersion,
        };

        Assert.Equal(
            new SessionDescription("Five notes · Treble", "Pitch only · older session"),
            SightReadingLabels.DescribeSession(summary));
    }

    [Fact]
    public void DescribeSession_UnrecognizedPresetOrRhythm_FallsBackToTheStoredNames()
    {
        SightReadingSessionSummary summary = CreateSummary() with
        {
            PresetId = "FutureRange",
            RhythmPreset = "FutureRhythm",
        };

        SessionDescription description = SightReadingLabels.DescribeSession(summary);

        Assert.Contains("FutureRange", description.Name);
        Assert.Contains("FutureRhythm", description.Details);
    }

    [Theory]
    [InlineData(NoteReadingMode.PitchHoldAndRhythm, 3, "pitch 7 of 8 first-try · 3 timing mistakes")]
    [InlineData(NoteReadingMode.RhythmOnly, 3, "3 timing mistakes")]
    [InlineData(NoteReadingMode.RhythmOnly, 1, "1 timing mistake")]
    public void DescribeTimingBreakdown_LeavesOutPitchThatWasNotGraded(NoteReadingMode mode, int timingMistakes, string expected)
    {
        Assert.Equal(expected, SightReadingLabels.DescribeTimingBreakdown(mode, 7, 8, timingMistakes));
    }

    [Theory]
    [InlineData(0, "0 mistakes")]
    [InlineData(1, "1 mistake")]
    [InlineData(2, "2 mistakes")]
    public void Count_OneOrMore_UsesTheSingularForOne(int count, string expected)
    {
        Assert.Equal(expected, SightReadingLabels.Count(count, "mistake"));
    }

    [Theory]
    [InlineData(0, "F4")]
    [InlineData(1, "F♯4")]
    [InlineData(2, "F𝄪4")]
    [InlineData(-1, "F♭4")]
    [InlineData(-2, "F♭♭4")]
    public void PitchName_EachAccidental_IsWrittenAsMusiciansDo(int alter, string expected)
    {
        Assert.Equal(expected, SightReadingLabels.PitchName(new Pitch(NoteLetter.F, alter, 4)));
    }

    private static LevelRun[] Runs(int count) =>
        Enumerable.Range(0, count).Select(_ => new LevelRun(CreateSummary(), IsPassed: true)).ToArray();

    private static SightReadingSessionSummary CreateSummary() =>
        new(
            SightReadingSessionSummary.CurrentSchemaVersion,
            Guid.NewGuid(),
            new DateTimeOffset(2026, 10, 2, 9, 0, 0, TimeSpan.Zero),
            "FiveNote",
            Staff.Treble,
            NoteReadingMode.PitchAndOrder,
            8,
            TimeSpan.FromSeconds(20),
            6,
            2,
            []);

    [Theory]
    [InlineData(1, "a beat late")]
    [InlineData(-1, "a beat early")]
    [InlineData(2, "2 beats late")]
    [InlineData(-4, "4 beats early")]
    public void DescribeBeatShift_NamesHowManyBeatsAndWhichWay(int beatShift, string expected) =>
        Assert.Equal(expected, SightReadingLabels.DescribeBeatShift(beatShift));

    [Theory]
    [InlineData(0, "0 ms")]
    [InlineData(120, "+120 ms")]
    [InlineData(-85, "−85 ms")]
    [InlineData(0.5, "+1 ms")]
    [InlineData(-0.5, "−1 ms")]
    public void SignedMilliseconds_RoundsAwayFromZeroAndKeepsTheSign(double milliseconds, string expected) =>
        Assert.Equal(expected, SightReadingLabels.SignedMilliseconds(TimeSpan.FromMilliseconds(milliseconds)));
}
