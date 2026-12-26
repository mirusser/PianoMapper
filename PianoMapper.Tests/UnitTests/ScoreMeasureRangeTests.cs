using PianoMapper.Music;
using PianoMapper.Web.Playback;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScoreMeasureRangeTests
{
    [Fact]
    public void Create_MultipleMeasures_ReturnsInclusiveRangeWithRebasedMeasureIndexes()
    {
        var score = CreateScore(measureCount: 4);

        var selected = ScoreMeasureRange.Create(score, firstMeasureIndex: 1, lastMeasureIndex: 2);

        Assert.Equal(2, selected.Measures.Count);
        Assert.Equal([0, 1], selected.Measures.SelectMany(measure => measure.Notes).Select(note => note.MeasureIndex));
        Assert.Equal([0, 1], selected.Measures.SelectMany(measure => measure.Rests).Select(rest => rest.MeasureIndex));
        Assert.Equal([NoteLetter.D, NoteLetter.E], selected.Measures.SelectMany(measure => measure.Notes).Select(note => note.Pitch.Letter));
        Assert.Equal(score.Title, selected.Title);
        Assert.Equal(score.TimeSignature, selected.TimeSignature);
        Assert.Equal(score.Tempo, selected.Tempo);
        Assert.Equal(score.KeyFifths, selected.KeyFifths);
    }

    [Fact]
    public void Create_SingleMeasure_ReturnsOneMeasureStartingAtZero()
    {
        var score = CreateScore(measureCount: 3);

        var selected = ScoreMeasureRange.Create(score, firstMeasureIndex: 2, lastMeasureIndex: 2);

        var measure = Assert.Single(selected.Measures);
        Assert.Equal(0, Assert.Single(measure.Notes).MeasureIndex);
        Assert.Equal(NoteLetter.E, Assert.Single(measure.Notes).Pitch.Letter);
    }

    [Theory]
    [InlineData(0, ScoreTimeSymbol.Common, null)] // opens with the score's own C
    [InlineData(1, ScoreTimeSymbol.Common, ScoreTimeSymbol.Cut)] // opens with a meter of its own, stated on its first measure
    [InlineData(2, null, null)] // the score's meter again, now as digits
    public void Create_RangeAfterMeterChanges_OpensWithTheSignInEffect(
        int firstMeasureIndex, ScoreTimeSymbol? expectedOfScore, ScoreTimeSymbol? expectedOfFirstMeasure)
    {
        var fourFour = new TimeSignature(4, new NoteValue(4));
        var score = new Score(
            "Signs",
            fourFour,
            new Tempo(100),
            0,
            [
                new ScoreMeasure([], []),
                new ScoreMeasure([], [], TimeSignature: new TimeSignature(2, new NoteValue(2))) { TimeSymbol = ScoreTimeSymbol.Cut },
                new ScoreMeasure([], [], TimeSignature: fourFour),
                new ScoreMeasure([], []),
            ])
        {
            TimeSymbol = ScoreTimeSymbol.Common,
        };

        Score selected = ScoreMeasureRange.Create(score, firstMeasureIndex, lastMeasureIndex: 3);

        Assert.Equal(expectedOfScore, selected.TimeSymbol);
        Assert.Equal(expectedOfFirstMeasure, selected.Measures[0].TimeSymbol);
        Assert.Equal(
            ScoreMeters.GetSymbolsByMeasure(score)[firstMeasureIndex..],
            ScoreMeters.GetSymbolsByMeasure(selected));
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(2, 1)]
    [InlineData(0, 3)]
    public void Create_InvalidRange_Throws(int firstMeasureIndex, int lastMeasureIndex)
    {
        var score = CreateScore(measureCount: 3);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ScoreMeasureRange.Create(score, firstMeasureIndex, lastMeasureIndex));
    }

    // Another meter gives the piece another number of measures, and the selection has to be one of them.
    [Theory]
    [InlineData(0, 67, 68, 46, 0, 45)] // the whole piece stays the whole piece: fewer measures
    [InlineData(0, 67, 68, 136, 0, 135)] // and more
    [InlineData(0, 45, 46, 68, 0, 67)] // and back
    [InlineData(0, 0, 1, 2, 0, 1)]
    [InlineData(10, 13, 68, 46, 10, 13)] // a range that still exists is kept
    [InlineData(10, 13, 68, 136, 10, 13)]
    [InlineData(0, 66, 68, 136, 0, 66)] // nearly the whole piece is not the whole piece
    [InlineData(1, 67, 68, 136, 1, 67)]
    [InlineData(40, 67, 68, 46, 40, 45)] // one that runs past the end is cut there
    [InlineData(0, 60, 68, 46, 0, 45)]
    [InlineData(60, 67, 68, 46, 45, 45)] // one that lies past the end becomes the last measure
    [InlineData(10, 13, 68, 68, 10, 13)] // a tempo change keeps everything
    [InlineData(0, 67, 68, 68, 0, 67)]
    [InlineData(0, 67, 68, 0, 0, 0)]
    public void Fit_ChangedMeasureCount_KeepsAValidSelection(
        int first, int last, int previousCount, int count, int expectedFirst, int expectedLast) =>
        Assert.Equal((expectedFirst, expectedLast), ScoreMeasureRange.Fit(first, last, previousCount, count));

    [Theory]
    [InlineData(1, 2, 2)]
    [InlineData(2, 2, 2)]
    [InlineData(3, 4, 4)]
    public void Create_RangeStartingAfterAMeterChange_OpensInTheMeterThatWasInEffect(
        int firstMeasureIndex, int expectedNumerator, int expectedDenominator)
    {
        Score source = CreateScore(measureCount: 5);
        var score = source with
        {
            Measures = source.Measures
                .Select((measure, index) => index switch
                {
                    1 => measure with { TimeSignature = new TimeSignature(2, new NoteValue(2)), LengthInBeats = 4 },
                    3 => measure with { TimeSignature = new TimeSignature(4, new NoteValue(4)), LengthInBeats = 4 },
                    _ => measure,
                })
                .ToArray(),
        };

        var selected = ScoreMeasureRange.Create(score, firstMeasureIndex, lastMeasureIndex: 4);

        Assert.Equal(
            new TimeSignature(expectedNumerator, new NoteValue(expectedDenominator)),
            ScoreMeters.GetMetersByMeasure(selected)[0]);
        // The range's beats are still the opening meter's: its lengths, onsets and tempo are counted in them.
        Assert.Equal(score.TimeSignature, selected.TimeSignature);
        Assert.Equal(score.Tempo, selected.Tempo);
    }

    [Fact]
    public void Create_RangeStartingAfterAKeyChange_OpensInTheKeyThatWasInEffect()
    {
        var score = CreateScore(measureCount: 5) with
        {
            Measures = CreateScore(measureCount: 5).Measures
                .Select((measure, index) => index switch
                {
                    1 => measure with { KeyFifths = -1 },
                    3 => measure with { KeyFifths = 4 },
                    _ => measure,
                })
                .ToArray(),
        };

        var selected = ScoreMeasureRange.Create(score, firstMeasureIndex: 2, lastMeasureIndex: 4);

        Assert.Equal(-1, selected.KeyFifths);
        Assert.Equal([null, 4, null], selected.Measures.Select(measure => measure.KeyFifths));
    }

    [Fact]
    public void Create_RangeStartingOnAKeyChange_OpensInThatKeyWithoutRepeatingTheChange()
    {
        var score = CreateScore(measureCount: 3);
        score = score with
        {
            Measures = [score.Measures[0], score.Measures[1] with { KeyFifths = -4 }, score.Measures[2]],
        };

        var selected = ScoreMeasureRange.Create(score, firstMeasureIndex: 1, lastMeasureIndex: 2);

        Assert.Equal(-4, selected.KeyFifths);
        Assert.All(selected.Measures, measure => Assert.Null(measure.KeyFifths));
    }

    private static Score CreateScore(int measureCount) =>
        new(
            "range",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            2,
            Enumerable.Range(0, measureCount)
                .Select(index => new ScoreMeasure(
                    [new ScoreNote(new Pitch((NoteLetter)index, 0, 4), new NoteValue(4), index, 0, Staff.Treble)],
                    [new ScoreRest(new NoteValue(4), index, 1, Staff.Bass)]))
                .ToArray());
}
