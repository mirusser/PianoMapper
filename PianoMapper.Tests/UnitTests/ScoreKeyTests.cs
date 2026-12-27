using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScoreKeyTests
{
    private static readonly ScoreBarline finalBarline = new(ScoreBarlineStyle.Final);

    [Theory]
    [InlineData(0, "C3", "C major")]
    [InlineData(0, "A2", "A minor")]
    [InlineData(6, "F#2", "F♯ major")]
    [InlineData(6, "D#3", "D♯ minor")]
    [InlineData(-3, "C2", "C minor")]
    [InlineData(-5, "Db3", "D♭ major")]
    [InlineData(7, "C#3", "C♯ major")]
    [InlineData(-7, "Cb3", "C♭ major")]
    [InlineData(-7, "Ab2", "A♭ minor")]
    public void FindName_EndsOnTheTonic_NamesTheKeyOfItsSignature(int keyFifths, string lastBass, string expected)
    {
        Score score = CreateScore(keyFifths, finalBarline, Note(lastBass, 0, 1), Note("E5", 0, 1));

        Assert.Equal(expected, ScoreKey.FindName(score));
    }

    [Theory]
    [InlineData("G2")]
    [InlineData("C#3")]
    public void FindName_EndsOnAnotherNote_HasNoName(string lastBass)
    {
        Assert.Null(ScoreKey.FindName(CreateScore(0, finalBarline, Note(lastBass, 0, 1), Note("C5", 0, 1))));
    }

    /// <summary>A page of a longer piece can stop on any chord.</summary>
    [Fact]
    public void FindName_NoFinalBarline_HasNoName()
    {
        Assert.Null(ScoreKey.FindName(CreateScore(0, null, Note("C3", 0, 1))));
    }

    [Fact]
    public void FindName_EndsWithARepeat_NamesTheKey()
    {
        var repeat = new ScoreBarline(Repeat: ScoreRepeatDirection.Backward);

        Assert.Equal("C major", ScoreKey.FindName(CreateScore(0, repeat, Note("C3", 0, 1))));
    }

    /// <summary>The tonic can sound on below the last notes, and a lower note before it is not the last one.</summary>
    [Fact]
    public void FindName_BassHeldBelowTheLastNotes_UsesTheHeldBass()
    {
        Score score = CreateScore(0, finalBarline, Note("G1", 0, 4), Note("A2", 1, 2), Note("E4", 2, 4), Note("C5", 2, 4));

        Assert.Equal("A minor", ScoreKey.FindName(score));
    }

    /// <summary>A minuet's trio is often in another key, and the piece ends where the minuet does.</summary>
    [Fact]
    public void FindName_EndsAtAFine_NamesTheKeyThere()
    {
        Score score = CreateScore(0, finalBarline, Note("A2", 0, 1));
        ScoreMeasure minuet = new([Note("C3", 0, 1)], [], Directions: [new(ScoreDirectionKind.Words, 4, Staff.Treble, "Fine")]);
        ScoreMeasure trio = score.Measures[1] with
        {
            Directions = [new ScoreDirection(ScoreDirectionKind.Words, 4, Staff.Treble, "D.C. al Fine")],
        };

        Assert.Equal("A minor", ScoreKey.FindName(score));
        Assert.Equal("C major", ScoreKey.FindName(score with { Measures = [minuet, trio] }));
    }

    [Fact]
    public void FindName_NoNotes_HasNoName()
    {
        Assert.Null(ScoreKey.FindName(CreateScore(0, finalBarline)));
    }

    private static Score CreateScore(int keyFifths, ScoreBarline? lastBarline, params ScoreNote[] lastNotes) => new(
        "Piece",
        new TimeSignature(4, new NoteValue(4)),
        new Tempo(100),
        keyFifths,
        [
            new ScoreMeasure([Note("G2", 0, 1)], []),
            new ScoreMeasure([.. lastNotes.Select(note => note with { MeasureIndex = 1 })], [], RightBarline: lastBarline),
        ]);

    private static ScoreNote Note(string pitch, double beat, int denominator) => new(
        Pitch.TryParse(pitch, out Pitch parsed) ? parsed : throw new ArgumentException($"'{pitch}' is not a pitch.", nameof(pitch)),
        new NoteValue(denominator),
        0,
        beat,
        Staff.Treble);
}
