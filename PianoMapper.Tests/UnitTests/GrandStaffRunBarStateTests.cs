using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Components;
using PianoMapper.Web.Practice;

namespace PianoMapper.Tests.UnitTests;

public sealed class GrandStaffRunBarStateTests
{
    private const string Level = "Five notes · Bass · Pitch only";

    [Fact]
    public void Create_NothingRunning_OffersTheRecommendedExercise()
    {
        GrandStaffRunBarState state = GrandStaffRunBarState.Create(Idle());

        Assert.Null(state.Progress);
        Assert.Null(state.LastGrade);
        Assert.Equal(GrandStaffRunBarCommand.StartExercise, state.Command);
        Assert.Equal($"Start: {Level}", state.CommandLabel);
        Assert.Equal("Start exercise", state.ShortCommandLabel);
        Assert.True(state.CanRunCommand);
    }

    [Fact]
    public void Create_ExerciseRunning_ShowsTheLastGradeAndEndWithoutACount()
    {
        GrandStaffRunBarState state = GrandStaffRunBarState.Create(Idle() with
        {
            ExercisePhase = SightReadingExercisePhase.Active,
            LastGrade = Verdict.Late,
        });

        Assert.Null(state.Progress);
        Assert.Equal(Verdict.Late, state.LastGrade);
        Assert.Equal(GrandStaffRunBarCommand.EndExercise, state.Command);
        Assert.Equal("End exercise", state.CommandLabel);
        Assert.Null(state.ShortCommandLabel);
    }

    [Fact]
    public void Create_ExerciseFinished_KeepsItsLastGradeAndEnd()
    {
        GrandStaffRunBarState state = GrandStaffRunBarState.Create(Idle() with
        {
            ExercisePhase = SightReadingExercisePhase.Review,
            LastGrade = Verdict.Correct,
        });

        Assert.Null(state.Progress);
        Assert.Equal(Verdict.Correct, state.LastGrade);
        Assert.Equal(GrandStaffRunBarCommand.EndExercise, state.Command);
    }

    [Fact]
    public void Create_ExerciseOverALoadedScore_TalksAboutTheExercise()
    {
        GrandStaffRunBarState state = GrandStaffRunBarState.Create(Idle() with
        {
            HasScore = true,
            ExercisePhase = SightReadingExercisePhase.Active,
        });

        Assert.Null(state.Progress);
        Assert.Equal(GrandStaffRunBarCommand.EndExercise, state.Command);
    }

    [Fact]
    public void Create_ScoreLoaded_OffersTimedPracticeOnceAudioIsOn()
    {
        GrandStaffRunBarState withoutAudio = GrandStaffRunBarState.Create(Idle() with { HasScore = true, IsAudioReady = false });
        GrandStaffRunBarState withAudio = GrandStaffRunBarState.Create(Idle() with { HasScore = true });

        Assert.Equal(GrandStaffRunBarCommand.StartPractice, withAudio.Command);
        Assert.Equal("Start practice", withAudio.CommandLabel);
        Assert.True(withAudio.CanRunCommand);
        Assert.False(withoutAudio.CanRunCommand);
    }

    [Fact]
    public void Create_ScoreCountingIn_CountsTheBeatsAndOffersEnd()
    {
        GrandStaffRunBarState state = GrandStaffRunBarState.Create(Idle() with
        {
            HasScore = true,
            PracticeState = PracticeSessionState.CountingIn,
            CountInTicksDue = 2,
            CountInTickCount = 4,
        });

        Assert.Equal("Count-in 2 of 4", state.Progress);
        Assert.Equal(GrandStaffRunBarCommand.EndPractice, state.Command);
        Assert.Equal("End practice", state.CommandLabel);
    }

    [Fact]
    public void Create_ScorePracticeRunning_ShowsTheLastGradeWithoutACount()
    {
        GrandStaffRunBarState state = GrandStaffRunBarState.Create(Idle() with
        {
            HasScore = true,
            PracticeState = PracticeSessionState.Running,
            LastGrade = Verdict.Missed,
        });

        Assert.Null(state.Progress);
        Assert.Equal(Verdict.Missed, state.LastGrade);
        Assert.Equal(GrandStaffRunBarCommand.EndPractice, state.Command);
    }

    [Fact]
    public void Create_ScorePracticeFinished_ShowsItsAccuracyAndOffersAnotherGo()
    {
        GrandStaffRunBarState state = GrandStaffRunBarState.Create(Idle() with
        {
            HasScore = true,
            PracticeState = PracticeSessionState.Finished,
            PracticeAccuracyPercent = 87.5,
            LastGrade = Verdict.Correct,
        });

        Assert.Equal("Accuracy 87.5%", state.Progress);
        Assert.Equal(GrandStaffRunBarCommand.StartPractice, state.Command);
        Assert.Equal("Practice again", state.CommandLabel);
    }

    [Fact]
    public void Create_ScoreNoteChecking_ShowsTheLastGradeWithoutACount()
    {
        GrandStaffRunBarState state = GrandStaffRunBarState.Create(Idle() with
        {
            HasScore = true,
            IsNoteCheckingActive = true,
            LastGrade = Verdict.WrongPitch,
        });

        Assert.Null(state.Progress);
        Assert.Equal(Verdict.WrongPitch, state.LastGrade);
        Assert.Equal(GrandStaffRunBarCommand.StartPractice, state.Command);
    }

    [Fact]
    public void GetLatestGrade_TimedRun_IsTheLatestNotesGradeAndAWrongNoteOutranksACorrectOneInAChord()
    {
        ScoreNote first = Note(NoteLetter.C, measure: 0, beat: 0);
        ScoreNote chordLow = Note(NoteLetter.E, measure: 0, beat: 2);
        ScoreNote chordHigh = Note(NoteLetter.G, measure: 0, beat: 2);
        var verdicts = new Dictionary<ScoreNote, Verdict>
        {
            [first] = Verdict.Missed,
            [chordLow] = Verdict.Correct,
            [chordHigh] = Verdict.Late,
        };

        Assert.Equal(Verdict.Late, GrandStaffRunBarState.GetLatestGrade(verdicts));
        Assert.Null(GrandStaffRunBarState.GetLatestGrade(new Dictionary<ScoreNote, Verdict>()));
    }

    private static ScoreNote Note(NoteLetter letter, int measure, double beat) =>
        new(new Pitch(letter, 0, 4), new NoteValue(4), measure, beat, Staff.Treble);

    private static GrandStaffRunBarInput Idle() => new()
    {
        ExercisePhase = SightReadingExercisePhase.Inactive,
        PracticeState = PracticeSessionState.Idle,
        CountInTicksDue = 0,
        CountInTickCount = 0,
        PracticeAccuracyPercent = null,
        IsNoteCheckingActive = false,
        HasScore = false,
        IsAudioReady = true,
        RecommendedLevelName = Level,
        LastGrade = null,
    };
}
