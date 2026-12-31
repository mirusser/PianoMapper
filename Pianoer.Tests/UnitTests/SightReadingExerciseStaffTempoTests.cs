using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Practice;

namespace Pianoer.Tests.UnitTests;

/// <summary>The tempo the learner sets at the grand staff while an exercise is on it.</summary>
public sealed class SightReadingExerciseStaffTempoTests
{
    private static readonly TimeSpan Tolerance = TimeSpan.FromMilliseconds(60);

    [Fact]
    public void SetStaffTempo_BeforeTheFirstKeyOfAWaitForMeRun_IsTheTempoOfTheRunOnTheStaff()
    {
        SightReadingExerciseCoordinator coordinator = Generate(NoteReadingMode.PitchAndRhythm);
        IReadOnlyList<ScoreMeasure> notes = coordinator.Score!.Measures;

        coordinator.SetStaffTempo(90, Tolerance);

        Assert.Same(notes, coordinator.Score!.Measures);
        Assert.Equal((90, 90, 90), (coordinator.Score.Tempo.BeatsPerMinute, coordinator.StaffTempo, coordinator.TempoPulsesPerMinute));
        Assert.False(coordinator.NeedsRestartForTempo);
        Finish(coordinator);
        SightReadingSessionSummary run = coordinator.ConsumeCompletionSummary()!;
        Assert.Equal((90, false), (run.TempoBeatsPerMinute, run.IsSameNotesRetry));
        Assert.Equal(0, run.TimingMistakeCount);
    }

    [Theory]
    [InlineData(ExercisePacing.WaitForMe)]
    [InlineData(ExercisePacing.PlayAlong)]
    public void SetStaffTempo_WhileTheRunIsPlayed_ChangesItWhenTheSameNotesStartAgain(ExercisePacing pacing)
    {
        SightReadingExerciseCoordinator coordinator = Generate(NoteReadingMode.PitchAndRhythm, pacing);
        IReadOnlyList<ScoreMeasure> notes = coordinator.Score!.Measures;
        if (pacing == ExercisePacing.WaitForMe)
        {
            PlayFirstNote(coordinator);
        }

        coordinator.SetStaffTempo(90, Tolerance);

        // The grades so far belong to the old beat.
        Assert.Equal((60, 90), (coordinator.Score.Tempo.BeatsPerMinute, coordinator.StaffTempo));
        Assert.True(coordinator.NeedsRestartForTempo);
        coordinator.Retry(Tolerance);
        Assert.Same(notes, coordinator.Score.Measures);
        Assert.Equal((90, 90), (coordinator.Score.Tempo.BeatsPerMinute, coordinator.StaffTempo));
        Assert.False(coordinator.NeedsRestartForTempo);
    }

    [Fact]
    public void SetStaffTempo_BackToTheTempoBeingPlayed_NeedsNoRestart()
    {
        SightReadingExerciseCoordinator coordinator = Generate(NoteReadingMode.PitchAndRhythm, ExercisePacing.PlayAlong);

        coordinator.SetStaffTempo(61, Tolerance);
        coordinator.SetStaffTempo(60, Tolerance);

        Assert.False(coordinator.NeedsRestartForTempo);
    }

    [Fact]
    public void SetStaffTempo_PitchOnlyInTheMiddleOfARun_LeavesTheRunAlone()
    {
        SightReadingExerciseCoordinator coordinator = Generate(NoteReadingMode.PitchAndOrder);
        PlayFirstNote(coordinator);

        coordinator.SetStaffTempo(90, Tolerance);

        Assert.Equal((90, 1), (coordinator.StaffTempo, coordinator.CompletedPromptCount));
        Assert.False(coordinator.NeedsRestartForTempo);
    }

    [Theory]
    [InlineData("next")]
    [InlineData("same notes")]
    [InlineData("missed notes")]
    public void SetStaffTempo_InReview_IsTheTempoOfTheRunThatFollows(string following)
    {
        SightReadingExerciseCoordinator coordinator = Generate(NoteReadingMode.PitchAndRhythm);
        coordinator.Session.Check(new Pitch(NoteLetter.B, 0, 6), TimeSpan.FromSeconds(9));
        Finish(coordinator);

        coordinator.SetStaffTempo(90, Tolerance);

        Assert.Equal((SightReadingExercisePhase.Review, 60), (coordinator.Phase, coordinator.Score!.Tempo.BeatsPerMinute));
        Assert.Equal((90, 60), (coordinator.StaffTempo, coordinator.ConsumeCompletionSummary()!.TempoBeatsPerMinute));
        switch (following)
        {
            case "next":
                coordinator.Generate(new Random(4), Tolerance);
                break;
            case "same notes":
                coordinator.Retry(Tolerance);
                break;
            default:
                Assert.True(coordinator.RetryMissed(Tolerance));
                break;
        }

        Assert.Equal((90, 90), (coordinator.Score!.Tempo.BeatsPerMinute, coordinator.StaffTempo));
    }

    [Fact]
    public void SetTempoPulsesPerMinute_InPracticeWhileARunIsPlayed_WaitsForTheNextRun()
    {
        SightReadingExerciseCoordinator coordinator = Generate(NoteReadingMode.PitchAndRhythm);
        PlayFirstNote(coordinator);

        coordinator.SetTempoPulsesPerMinute(90);

        Assert.Equal(60, coordinator.StaffTempo);
        Assert.False(coordinator.NeedsRestartForTempo);
        Finish(coordinator, skip: 1);
        Assert.Equal(90, coordinator.StaffTempo);
        coordinator.Retry(Tolerance);
        Assert.Equal(90, coordinator.Score!.Tempo.BeatsPerMinute);
    }

    [Fact]
    public void SetStaffTempo_CompoundMeter_CountsDottedQuarters()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator(NoteReadingMode.PitchAndRhythm);
        coordinator.SetRhythmPreset(SightReadingRhythmPreset.Compound);
        coordinator.Generate(new Random(3), Tolerance);
        Assert.Equal(40, coordinator.StaffTempo);

        coordinator.SetStaffTempo(50, Tolerance);

        Assert.Equal((50, 50, 150), (coordinator.StaffTempo, coordinator.TempoPulsesPerMinute, coordinator.Score!.Tempo.BeatsPerMinute));
    }

    /// <summary>50 dotted quarters are not 50 quarters, so the tempo stays with the exercise it was set for.</summary>
    [Fact]
    public void SetStaffTempo_NextExerciseCountsAnotherNote_LeavesItsTempoAlone()
    {
        SightReadingExerciseCoordinator coordinator = Generate(NoteReadingMode.PitchAndRhythm);
        coordinator.SetRhythmPreset(SightReadingRhythmPreset.Compound);

        coordinator.SetStaffTempo(90, Tolerance);

        Assert.Equal((90, 40), (coordinator.StaffTempo, coordinator.TempoPulsesPerMinute));
        coordinator.Generate(new Random(4), Tolerance);
        Assert.Equal((40, 120), (coordinator.StaffTempo, coordinator.Score!.Tempo.BeatsPerMinute));
    }

    [Theory]
    [InlineData(PracticeExerciseKind.Scales)]
    [InlineData(PracticeExerciseKind.Chords)]
    public void SetStaffTempo_ScaleOrChords_IsTheTempoOfThatKindOnly(PracticeExerciseKind kind)
    {
        var coordinator = new SightReadingExerciseCoordinator(new NoteReadingSession());
        coordinator.SetMode(NoteReadingMode.PitchAndRhythm, kind);
        if (kind == PracticeExerciseKind.Scales)
        {
            coordinator.StartScale(Tolerance);
        }
        else
        {
            coordinator.StartChords(Tolerance);
        }

        coordinator.SetStaffTempo(84, Tolerance);

        Assert.Equal((84, 84, 60), (coordinator.Score!.Tempo.BeatsPerMinute, coordinator.GetTempo(kind), coordinator.TempoPulsesPerMinute));
        Finish(coordinator);
        Assert.Equal(84, coordinator.ConsumeCompletionSummary()!.TempoBeatsPerMinute);
    }

    [Theory]
    [InlineData(PracticeExerciseKind.NoteReading)]
    [InlineData(PracticeExerciseKind.Scales)]
    [InlineData(PracticeExerciseKind.Chords)]
    public void SetStaffTempo_RunOfAGuidedPath_WinsOverThePathForThisRunAndTheNextAndLeavesTheSettings(PracticeExerciseKind path)
    {
        ExerciseLevel level = ExerciseLevelCatalog.GetLevels(path)
            .First(level => level.IsTimed && level is not NoteReadingLevel { RhythmPreset: SightReadingRhythmPreset.Compound });
        var suggestion = new LevelRecommendation(level, 65);
        var coordinator = new SightReadingExerciseCoordinator(new NoteReadingSession());
        ExerciseSettings settings = coordinator.Settings;
        coordinator.GenerateRecommended(new Random(3), Tolerance, suggestion);
        Assert.Equal(65, coordinator.StaffTempo);

        coordinator.SetStaffTempo(50, Tolerance);

        Assert.Equal((50, 50), (coordinator.StaffTempo, coordinator.Score!.Tempo.BeatsPerMinute));
        coordinator.GenerateRecommended(new Random(4), Tolerance, suggestion);
        Assert.Equal((50, 50), (coordinator.StaffTempo, coordinator.Score!.Tempo.BeatsPerMinute));
        coordinator.GenerateRecommended(new Random(5), Tolerance, suggestion);
        Assert.Equal(65, coordinator.StaffTempo);
        Assert.Equal(settings, coordinator.Settings);
    }

    [Theory]
    [InlineData(PracticeExerciseKind.NoteReading, true)]
    [InlineData(PracticeExerciseKind.NoteReading, false)]
    [InlineData(PracticeExerciseKind.Scales, true)]
    [InlineData(PracticeExerciseKind.Scales, false)]
    [InlineData(PracticeExerciseKind.Chords, true)]
    [InlineData(PracticeExerciseKind.Chords, false)]
    public void SetStaffTempo_ExerciseEnded_IsForgottenAndTheTempoInPracticeCanStillChange(PracticeExerciseKind path, bool isTimed)
    {
        ExerciseLevel level = ExerciseLevelCatalog.GetLevels(path).First(level => level.IsTimed == isTimed);
        var suggestion = new LevelRecommendation(level, 65);
        var coordinator = new SightReadingExerciseCoordinator(new NoteReadingSession());
        coordinator.GenerateRecommended(new Random(3), Tolerance, suggestion);
        coordinator.SetStaffTempo(50, Tolerance);
        coordinator.End();

        coordinator.SetTempoPulsesPerMinute(70, path);

        Assert.False(coordinator.IsStaffTempo(path));
        Assert.Equal(70, coordinator.GetTempo(path));
        coordinator.GenerateRecommended(new Random(4), Tolerance, suggestion);
        Assert.Equal(65, coordinator.StaffTempo);
        coordinator.End();
        coordinator.Generate(new Random(5), Tolerance);
        coordinator.End();
        coordinator.SetTempoPulsesPerMinute(72);
        Assert.Equal(72, coordinator.TempoPulsesPerMinute);
    }

    /// <summary>There the tempo is only the metronome's, and the path has none to suggest.</summary>
    [Fact]
    public void SetStaffTempo_PitchOnlyOnAGuidedPath_StaysUntilALevelHasATempo()
    {
        IReadOnlyList<ExerciseLevel> levels = ExerciseLevelCatalog.GetLevels(PracticeExerciseKind.NoteReading);
        var untimed = new LevelRecommendation(levels.First(level => !level.IsTimed), null);
        var timed = new LevelRecommendation(levels.First(level => level.IsTimed), null);
        var coordinator = new SightReadingExerciseCoordinator(new NoteReadingSession());
        coordinator.GenerateRecommended(new Random(3), Tolerance, untimed);

        coordinator.SetStaffTempo(100, Tolerance);
        coordinator.GenerateRecommended(new Random(4), Tolerance, untimed);
        coordinator.GenerateRecommended(new Random(5), Tolerance, untimed);

        Assert.Equal((100, 60), (coordinator.StaffTempo, coordinator.TempoPulsesPerMinute));
        coordinator.GenerateRecommended(new Random(6), Tolerance, timed);
        Assert.Equal(timed.Level.StartTempoPulsesPerMinute, coordinator.StaffTempo);
    }

    private static SightReadingExerciseCoordinator CreateCoordinator(NoteReadingMode mode)
    {
        var coordinator = new SightReadingExerciseCoordinator(new NoteReadingSession());
        coordinator.SetMode(mode);
        coordinator.SetPromptCountOption(8);
        return coordinator;
    }

    private static SightReadingExerciseCoordinator Generate(NoteReadingMode mode, ExercisePacing pacing = ExercisePacing.WaitForMe)
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator(mode);
        coordinator.SetPacing(pacing);
        coordinator.Generate(new Random(3), Tolerance);
        return coordinator;
    }

    private static void PlayFirstNote(SightReadingExerciseCoordinator coordinator) =>
        coordinator.Session.Check(ScoreDerivation.Flatten(coordinator.Score!)[0].Pitch, TimeSpan.FromSeconds(10));

    /// <summary>Plays the notes from <paramref name="skip"/> on, each on its beat.</summary>
    private static void Finish(SightReadingExerciseCoordinator coordinator, int skip = 0)
    {
        foreach (ScoreEvent scoreEvent in ScoreDerivation.Flatten(coordinator.Score!).Skip(skip))
        {
            coordinator.Session.Check(
                scoreEvent.Pitch,
                TimeSpan.FromSeconds(10) + MusicalTime.BeatsToDuration(scoreEvent.OnsetBeats, coordinator.Score!.Tempo));
        }

        Assert.Equal(SightReadingExercisePhase.Review, coordinator.Phase);
    }
}
