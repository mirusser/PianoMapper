using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class RunLossQuestionsTests
{
    [Fact]
    public void Restart_RunWithNotesPlayed_SaysHowFarItGotAndKeepsPlayingAsTheOtherAnswer()
    {
        ConfirmQuestion question = RunLossQuestions.Restart(3, 8, isChords: false);

        Assert.Equal(
            new ConfirmQuestion(
                "Restart practice?",
                "You have played 3 of 8 notes, and an unfinished exercise isn't saved.",
                "Restart",
                "Keep playing"),
            question);
    }

    [Fact]
    public void LoadScore_ChordsRun_CountsChordsAndSaysTheExerciseEnds()
    {
        ConfirmQuestion question = RunLossQuestions.LoadScore(1, 4, isChords: true);

        Assert.Equal("Load a score?", question.Title);
        Assert.Equal(
            "It ends the exercise. You have played 1 of 4 chords, and an unfinished exercise isn't saved.",
            question.Detail);
        Assert.Equal("Load score", question.ConfirmLabel);
    }
}
