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
        // The measure ends on the thin line of the final barline; the thick one stands after it.
        var right = Assert.Single(scene.Lines, line => line.Kind == GrandStaffLineKind.Barline && line.X0 > left.X0);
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

    [Theory]
    [InlineData(GrandStaffLineKind.RepeatForward)]
    [InlineData(GrandStaffLineKind.RepeatBackward)]
    [InlineData(GrandStaffLineKind.RepeatBoth)]
    public void BuildScore_RepeatSignBetweenMeasures_DrawsBeatLinesWhereTheirTimeEndsAndStarts(GrandStaffLineKind kind)
    {
        var (scene, _, _, _) = SignedMeasure(RunNotes(4), before: null, after: kind);

        double signX = scene.Lines.Single(IsRepeatSign).X0;
        double[] beats = [.. scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Beat).Select(line => line.X0).Order()];
        // Three lines in each of the three measures, and one on each side of the sign where its measure's time stops.
        Assert.Equal(11, beats.Length);
        double[] before = [.. beats.Where(x => x < signX).TakeLast(4)];
        double[] after = [.. beats.Where(x => x > signX).Take(4)];
        Assert.Equal(before[1] - before[0], before[3] - before[2], precision: 6);
        Assert.Equal(after[2] - after[1], after[1] - after[0], precision: 6);
        double firstHeadAfterSign = scene.Notes.Where(note => note.Address!.Value.MeasureIndex == 2).Min(note => note.X);
        Assert.Equal(after[0] + 0.0146, firstHeadAfterSign, precision: 6);
    }

    [Fact]
    public void BuildScore_RepeatSignOpensTheRow_DrawsABeatLineWhereTheTimeStarts()
    {
        var (scene, _, notes, _) = SignedMeasure(
            RunNotes(4), before: GrandStaffLineKind.RepeatForward, after: null, firstVisibleMeasure: 1);

        double signX = scene.Lines.Single(IsRepeatSign).X0;
        double[] beats = [.. scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Beat).Select(line => line.X0).Order()];
        // The line where the first measure's time starts and its three, then the three of the last measure.
        Assert.Equal(7, beats.Length);
        Assert.True(beats[0] > signX);
        Assert.Equal(beats[2] - beats[1], beats[1] - beats[0], precision: 6);
        Assert.Equal(beats[0] + 0.0146, notes[0].X, precision: 6);
    }
}
