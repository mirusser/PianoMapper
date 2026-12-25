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
    public void Create_ExerciseRunning_ShowsHowFarItGotTheLastGradeAndEnd()
    {
        GrandStaffRunBarState state = GrandStaffRunBarState.Create(Idle() with
        {
            ExercisePhase = SightReadingExercisePhase.Active,
            ExerciseCompletedPromptCount = 3,
            ExercisePromptCount = 8,
            LastGrade = Verdict.Late,
        });

        Assert.Equal("3 of 8", state.Progress);
        Assert.Equal(Verdict.Late, state.LastGrade);
        Assert.Equal(GrandStaffRunBarCommand.EndExercise, state.Command);
        Assert.Equal("End exercise", state.CommandLabel);
        Assert.Null(state.ShortCommandLabel);
    }

    [Fact]
    public void Create_ExerciseFinished_KeepsItsCountAndEnd()
    {
        GrandStaffRunBarState state = GrandStaffRunBarState.Create(Idle() with
        {
            ExercisePhase = SightReadingExercisePhase.Review,
            ExerciseCompletedPromptCount = 8,
            ExercisePromptCount = 8,
            LastGrade = Verdict.Correct,
        });

        Assert.Equal("8 of 8", state.Progress);
        Assert.Equal(GrandStaffRunBarCommand.EndExercise, state.Command);
    }

    [Fact]
    public void Create_ExerciseOverALoadedScore_TalksAboutTheExercise()
    {
        GrandStaffRunBarState state = GrandStaffRunBarState.Create(Idle() with
        {
            HasScore = true,
            ExercisePhase = SightReadingExercisePhase.Active,
            ExerciseCompletedPromptCount = 0,
            ExercisePromptCount = 8,
        });

        Assert.Equal("0 of 8", state.Progress);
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
    public void Create_ScorePracticeRunning_CountsTheNotesDue()
    {
        GrandStaffRunBarState state = GrandStaffRunBarState.Create(Idle() with
        {
            HasScore = true,
            PracticeState = PracticeSessionState.Running,
            PracticeDuePromptCount = 5,
            PracticePromptCount = 24,
            LastGrade = Verdict.Missed,
        });

        Assert.Equal("5 of 24", state.Progress);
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
    public void Create_ScoreNoteChecking_CountsTheNotesPlayed()
    {
        GrandStaffRunBarState state = GrandStaffRunBarState.Create(Idle() with
        {
            HasScore = true,
            IsNoteCheckingActive = true,
            NoteCheckingCompletedPromptCount = 4,
            NoteCheckingPromptCount = 30,
            LastGrade = Verdict.WrongPitch,
        });

        Assert.Equal("4 of 30", state.Progress);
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
        ExerciseCompletedPromptCount = 0,
        ExercisePromptCount = 0,
        PracticeState = PracticeSessionState.Idle,
        CountInTicksDue = 0,
        CountInTickCount = 0,
        PracticeDuePromptCount = 0,
        PracticePromptCount = 0,
        PracticeAccuracyPercent = null,
        IsNoteCheckingActive = false,
        NoteCheckingCompletedPromptCount = 0,
        NoteCheckingPromptCount = 0,
        HasScore = false,
        IsAudioReady = true,
        RecommendedLevelName = Level,
        LastGrade = null,
    };
}
