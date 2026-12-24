using PianoMapper.Music;
using PianoMapper.Web.Importing;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScoreImportStatusTests
{
    [Theory]
    [InlineData("lesson", 2, "Imported lesson · 2\u00A0measures")]
    [InlineData("lesson", 1, "Imported lesson · 1\u00A0measure")]
    [InlineData("", 2, "Imported score · 2\u00A0measures")]
    public void Describe_Score_NamesItAndCountsItsMeasures(string title, int measureCount, string expected)
    {
        var score = new Score(
            title,
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [.. Enumerable.Range(0, measureCount).Select(_ => new ScoreMeasure([], []))]);

        Assert.Equal(expected, ScoreImportStatus.Describe(score));
    }

    [Fact]
    public void DescribeSimplifications_NoWarnings_SaysNothing()
    {
        Assert.Null(ScoreImportStatus.DescribeSimplifications([]));
    }

    [Fact]
    public void DescribeSimplifications_Warnings_ListsEachConstructWithItsCountInOrder()
    {
        string? simplifications = ScoreImportStatus.DescribeSimplifications(
        [
            new MusicXmlImportWarning("lyric", 49),
            new MusicXmlImportWarning("hidden rest", 1),
            new MusicXmlImportWarning("jump instruction", 4),
        ]);

        Assert.Equal("Simplified on import: lyric ×49, hidden rest, jump instruction ×4.", simplifications);
    }
}
