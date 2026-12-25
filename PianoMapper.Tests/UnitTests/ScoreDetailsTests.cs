using PianoMapper.Music;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScoreDetailsTests
{
    [Fact]
    public void Describe_EveryFactKnown_NamesWorkLengthAndKey()
    {
        Assert.Equal(
            "Op. 100 No. 2 · 33 measures · A minor",
            ScoreDetails.Describe(CreateScore("Burgmüller Arabesque", 33, "Op. 100 No. 2", endsOnTonic: true)));
    }

    [Fact]
    public void Describe_NoWorkNumberOrKey_NamesTheLengthAlone()
    {
        Assert.Equal("1 measure", ScoreDetails.Describe(CreateScore("Page", 1, null, endsOnTonic: false)));
    }

    /// <summary>A bare number says nothing without the word before it, and a number in the title needs no repeating.</summary>
    [Theory]
    [InlineData("Study", "2")]
    [InlineData("Chopin Étude, op. 10 no. 12", "Op. 10 No. 12")]
    public void Describe_WorkNumberThatTellsNothingNew_LeavesItOut(string title, string workNumber)
    {
        Assert.Equal("2 measures", ScoreDetails.Describe(CreateScore(title, 2, workNumber, endsOnTonic: false)));
    }

    private static Score CreateScore(string title, int measureCount, string? workNumber, bool endsOnTonic)
    {
        var last = new ScoreNote(new Pitch(NoteLetter.A, 0, 2), new NoteValue(1), measureCount - 1, 0, Staff.Bass);
        return new Score(
            title,
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(100),
            0,
            [
                .. Enumerable.Repeat(new ScoreMeasure([], []), measureCount - 1),
                new ScoreMeasure([last], [], RightBarline: endsOnTonic ? new ScoreBarline(ScoreBarlineStyle.Final) : null),
            ])
        {
            WorkNumber = workNumber,
        };
    }
}
