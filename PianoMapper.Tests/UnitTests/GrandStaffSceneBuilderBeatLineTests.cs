using PianoMapper.Music;
using PianoMapper.Rendering;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

public sealed partial class GrandStaffSceneBuilderTests
{
    [Theory]
    [InlineData(4, 4, null, 3)]
    [InlineData(3, 4, null, 2)]
    [InlineData(6, 8, null, 5)]
    [InlineData(1, 4, null, 0)]
    [InlineData(4, 4, 1, 0)]
    [InlineData(4, 4, 2, 1)]
    [InlineData(4, 4, 5, 4)]
    [InlineData(4, 4, 16, 15)]
    public void BuildScore_ShortLastRow_DrawsBeatLinesOnlyWithinItsMeasure(
        int numerator, int denominator, int? length, int expectedCount)
    {
        ScoreMeasure measure = new([TimedNote(0.25), TimedNote(0.75)], [], LengthInBeats: length);
        Score score = TimedScore(measure) with { TimeSignature = new TimeSignature(numerator, new NoteValue(denominator)) };
        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 5);

        var left = Assert.Single(scene.Lines, line =>
            line.Kind == GrandStaffLineKind.Barline && line.X0 == GrandStaffLayout.ScoreX0);
        var right = Assert.Single(scene.Lines, line => line.Kind == GrandStaffLineKind.FinalBarline);
        GrandStaffLine[] beats = [.. scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Beat)];
        Assert.Equal(expectedCount, beats.Length);
        for (int index = 0; index < beats.Length; index++)
        {
            double fraction = (index + 1.0) / (length ?? numerator);
            Assert.Equal(new GrandStaffLine(
                double.Lerp(left.X0, right.X0, fraction), left.Y0,
                double.Lerp(left.X0, right.X0, fraction), left.Y1, GrandStaffLineKind.Beat), beats[index]);
        }
    }

    [Fact]
    public void BuildScore_RebarredAndFittedScore_BeatLinesUseTheFitAndCursorAxis()
    {
        Score score = TimedScore(new ScoreMeasure(
            [TimedNote(0, octave: 8), TimedNote(1, Staff.Bass, octave: 1), TimedNote(3)], []));
        Score rebarred = ScoreTiming.Apply(score, new TimeSignature(3, new NoteValue(4)), score.Tempo);
        var scene = GrandStaffSceneBuilder.BuildScore(rebarred, firstVisibleMeasure: 0, cursorBeats: 1);

        var barline = scene.Lines.First(line => line.Kind == GrandStaffLineKind.Barline);
        var beat = scene.Lines.First(line => line.Kind == GrandStaffLineKind.Beat);
        var cursor = Assert.Single(scene.Lines, line => line.Kind == GrandStaffLineKind.Cursor);
        Assert.True(scene.VerticalFitScale < 1);
        Assert.Equal(barline.Y0, beat.Y0);
        Assert.Equal(barline.Y1, beat.Y1);
        Assert.Equal(cursor with { Kind = GrandStaffLineKind.Beat }, beat);
    }
}
