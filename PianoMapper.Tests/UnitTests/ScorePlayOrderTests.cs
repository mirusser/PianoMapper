using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScorePlayOrderTests
{
    private const string ReferenceOrder = "1-14 11-13 15-21 18-40 37-39 41-45 42-57 54-56 58-62 59-68";

    [Theory]
    [InlineData("m m m", "1-3")]
    [InlineData("m", "1")]
    // A section without endings.
    [InlineData("m m:|", "1-2 1-2")]
    [InlineData("|:m m:|x3 m", "1-2 1-2 1-3")]
    [InlineData("|:m m:|x1 m", "1-3")]
    [InlineData("|:m m:|x0 m", "1-3")]
    [InlineData("m m:| m m:| m", "1-2 1-2 3-4 3-5")]
    [InlineData("m:| |:m:|", "1 1 2 2")]
    [InlineData("m |:m:| m", "1-2 2-3")]
    [InlineData("|:m |:m m:| m", "1-3 2-4")] // the latest forward repeat starts the section
    // Endings.
    [InlineData("|:m m [1 m:|] [2 m] m", "1-3 1-2 4-5")]
    [InlineData("m m [1 m:|] [2 m] m", "1-3 1-2 4-5")]
    [InlineData("|:m [1,2 m:|] [3 m] m", "1-2 1-2 1 3-4")]
    [InlineData("|:m [1, 2 m:|] [3 m] m", "1-2 1-2 1 3-4")]
    [InlineData("|:m [1 m:|] [2 m:|] [3 m] m", "1-2 1 3 1 4-5")]
    [InlineData("|:m [1 m m:|] [2 m m:|] [3 m] m", "1-3 1 4-5 1 6-7")]
    [InlineData("|:m [1 m:|] m m", "1-2 1 3-4")] // no second bracket
    [InlineData("|:m [1,2 m:|] m m", "1-2 1-2 1 3-4")]
    [InlineData("|:m [1 m:|x3] m m", "1-2 1-2 1 3-4")] // RepeatTimes asks for more passes than the numbers
    [InlineData("|:m [1 m:|x1] m m", "1-2 1 3-4")]
    [InlineData("|:m [1 m:|] [2 m:|] m", "1-2 1 3-4")] // the last of several endings is played on the last pass
    [InlineData("|:m [1 m:|] [2,3 m] m", "1-2 1 3-4")] // an ending without a repeat sign cannot be left backwards
    [InlineData("|:m [1 m:|] |:[2 m:|] m", "1-2 1 3-4")] // a forward repeat starts a section of its own
    [InlineData("|:[1 m:|] [2 m] m", "1-3")] // nothing before the first ending to come back to
    [InlineData("|:m [1 m:|] [2 m] m:| m", "1-2 1 3-4 3-5")] // an ending belongs to one group only
    [InlineData("|:m [1 m:|] [2 m] |:m m [1 m:|] [2 m] m", "1-2 1 3-6 4-5 7-8")]
    // Numbers that contradict the signs: the position counts.
    [InlineData("|:m [1 m:|] [1 m] m", "1-2 1 3-4")] // the older saved score
    [InlineData("|:m [2 m:|] [1 m] m", "1-2 1 3-4")]
    [InlineData("|:m [ m:|] [ m] m", "1-2 1 3-4")]
    [InlineData("|:m [1 m:|] [3 m] m", "1-2 1 3-4")]
    [InlineData("|:m [x m:|] [2 m] m", "1-2 1 3-4")]
    [InlineData("|:m [2 m:|] m m", "1-2 1 3-4")]
    [InlineData("|:m [1 m:|] [1 m:|] [2 m] m", "1-2 1 3 1 4-5")]
    [InlineData("|:m [2 m:|] [1 m:|] [3 m] m", "1-2 1 3 1 4-5")]
    // Lost marks.
    [InlineData("|:m m:| [2 m] m", "1-2 1-4")] // the first bracket
    [InlineData("|:m [1 m] m:| [2 m] m", "1-3 1 4-5")] // a short printed bracket
    [InlineData("|:m [1 m:| [2 m m m", "1-2 1 3-5")] // the bracket ends
    [InlineData("|:m [1 m] [2 m:|] m", "1-3 1-2 4")] // the last bracket before the repeat is the first ending
    // Signs that say nothing.
    [InlineData("m |:m m m", "1-4")]
    [InlineData("m [1 m] m", "1-3")]
    [InlineData("m m] m", "1-3")]
    public void Create_SignsAndEndings_PlaysTheWrittenOrder(string notation, string expected) =>
        Assert.Equal(Expand(expected), PlayWhole(RepeatTestScores.Parse(notation)));

    [Theory]
    [InlineData("2")]
    [InlineData("1")] // the older saved score numbers both endings "1"
    public void Create_ReferenceStructure_PlaysEightyNineMeasures(string secondEndingNumbers)
    {
        IReadOnlyList<int> order = PlayWhole(RepeatTestScores.CreateReference(secondEndingNumbers));

        Assert.Equal(Expand(ReferenceOrder), order);
        Assert.Equal(89, order.Count);
    }

    // A section repeats only when all of it, up to its last backward repeat, is selected.
    [Theory]
    [InlineData(1, 68, ReferenceOrder)]
    [InlineData(11, 14, "11-14 11-13")]
    [InlineData(11, 15, "11-14 11-13 15")]
    [InlineData(10, 15, "10-14 11-13 15")]
    [InlineData(12, 13, "12-13")]
    [InlineData(13, 15, "13-15")]
    [InlineData(14, 16, "14-16")]
    [InlineData(15, 15, "15")]
    [InlineData(11, 13, "11-13")]
    [InlineData(18, 20, "18-20")]
    [InlineData(18, 21, "18-21 18-21")]
    [InlineData(1, 11, "1-11")]
    [InlineData(11, 21, "11-14 11-13 15-21 18-21")]
    [InlineData(19, 45, "19-40 37-39 41-45 42-45")]
    [InlineData(68, 68, "68")]
    public void Create_SelectedMeasures_RepeatsOnlyWholeSections(int first, int last, string expected) =>
        Assert.Equal(Expand(expected), Play(RepeatTestScores.CreateReference(), first, last));

    [Fact]
    public void Create_SelectionCutsAnImpliedSectionStart_PlaysItOnce() =>
        Assert.Equal([2, 3, 4], Play(RepeatTestScores.Parse("m m m:| m"), 2, 4));

    [Fact]
    public void Create_SelectionEndsBeforeTheGroupsLastRepeat_PlaysItOnce() =>
        Assert.Equal([1, 2], Play(RepeatTestScores.Parse("|:m [1 m:|] [2 m:|] [3 m] m"), 1, 2));

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(2, 1)]
    [InlineData(0, 3)]
    [InlineData(3, 3)]
    public void Create_InvalidRange_Throws(int first, int last) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ScorePlayOrder.Create(RepeatTestScores.Parse("m m m"), first, last));

    [Fact]
    public void Create_MisplacedSigns_PlaysStraightThrough()
    {
        ScoreMeasure[] measures = [.. RepeatTestScores.Parse("m m m m").Measures];
        measures[1] = measures[1] with
        {
            LeftBarline = new ScoreBarline(Repeat: ScoreRepeatDirection.Backward, Ending: new ScoreEnding("1", ScoreEndingType.Stop)),
        };
        measures[2] = measures[2] with
        {
            RightBarline = new ScoreBarline(Repeat: ScoreRepeatDirection.Forward, Ending: new ScoreEnding("1", ScoreEndingType.Start)),
        };

        Assert.Equal([1, 2, 3, 4], PlayWhole(RepeatTestScores.CreateScore(measures)));
    }

    [Theory]
    [InlineData("m:|x1000000", 16)]
    [InlineData("m [1 m:|x1000000] m", 32)]
    [InlineData("m:|x16", 16)]
    [InlineData("m:|x15", 15)]
    public void Create_ManyPasses_AreCapped(string notation, int expectedCount) =>
        Assert.Equal(expectedCount, PlayWhole(RepeatTestScores.Parse(notation)).Count);

    [Fact]
    public void Create_MorePassesThanTheCapInTheNumbers_StillLeavesThroughTheLastEnding()
    {
        string numbers = string.Join(",", Enumerable.Range(1, 19));

        IReadOnlyList<int> order = PlayWhole(RepeatTestScores.Parse($"|:m [{numbers} m:|] [20 m] m"));

        Assert.Equal(Expand(string.Join(' ', Enumerable.Repeat("1-2", 15)) + " 1 3-4"), order);
    }

    // "$" is a segno and "@" a coda sign over the next measure, "{...}" are words at the end of the last one.
    [Theory]
    [InlineData("m m{Fine} m m{D.C. al Fine}", "1-4 1-2")]
    [InlineData("m $m m{Fine} m{D.S. al Fine}", "1-4 2-3")]
    [InlineData("m m{To Coda} m m{D.C. al Coda} @m m", "1-4 1-2 5-6")]
    [InlineData("m $m m{To Coda} m{D.S. al Coda} @m m", "1-4 2-3 5-6")]
    [InlineData("m m m{D.C.}", "1-3 1-3")] // nothing to stop at: to the end once more
    [InlineData("m $m m{D.S.}", "1-3 2-3")]
    [InlineData("m m{D.C.} m", "1-2 1-3")] // taken the first time only
    [InlineData("$m m $m m{D.S.} m", "1-4 3-5")] // back to the nearest segno
    [InlineData("m m{Fine} m m{D.C. al Fine} m m", "1-4 1-2")] // what follows the jump is not reached
    // A jump that names no end stops at whichever it meets first.
    [InlineData("m m{Fine} m{D.C.}", "1-3 1-2")]
    [InlineData("m{To Coda} m{Fine} m{D.C.} @m", "1-3 1 4")]
    // One that names its end passes the other.
    [InlineData("m{Fine} m{To Coda} m{D.C. al Coda} @m", "1-3 1-2 4")]
    [InlineData("m{To Coda} m{Fine} m{D.C. al Fine} @m", "1-3 1-2")]
    [InlineData("m{To Coda} m m{D.C.} m m{D.C. al Coda} @m", "1-3 1-5 1 6")] // the To Coda belongs to the second D.C.
    // Several jumps and codas.
    [InlineData("m $m{To Coda} m{D.C. al Coda} @m m{D.S. al Fine}", "1-3 1-2 4-5 2-5")]
    [InlineData("m m{To Coda} m{D.C. al Coda} @m{Fine} m", "1-3 1-2 4")]
    [InlineData("m{To Coda} m{To Coda} m{D.C. al Coda} @m m{D.C. al Coda} @m", "1-3 1 4-5 1-2 6")]
    // Two coda signs without "To Coda": the first is where to leave, wherever at its barline it stands.
    [InlineData("m m{𝄌} m m{D.C. al Coda} @m m", "1-4 1-2 5-6")]
    [InlineData("m m @m m{D.C. al Coda} @m m", "1-4 1-2 5-6")]
    // Marks that lead nowhere.
    [InlineData("m{Fine}", "1")]
    [InlineData("$m m{To Coda} m @m m", "1-5")]
    [InlineData("m m{D.S. al Fine} m", "1-3")]
    [InlineData("m{D.S.} $m", "1-2")]
    [InlineData("m m m{D.C. al Fine}", "1-3 1-3")]
    [InlineData("m m{To Coda} m{D.C. al Coda} m", "1-3 1-4")]
    [InlineData("m m m{D.C. al Coda} @m", "1-3 1-4")]
    public void Create_Jumps_GoesBackAndStopsWhereTheySay(string notation, string expected) =>
        Assert.Equal(Expand(expected), PlayWhole(RepeatTestScores.Parse(notation)));

    // After a D.C. or D.S. repeats are not taken again and the last ending is played.
    [Theory]
    [InlineData("|:m m:| m{D.C.}", "1-2 1-3 1-3")]
    [InlineData("|:m m:|{Fine} |:m m:|{D.C. al Fine}", "1-2 1-2 3-4 3-4 1-2")] // minuet and trio
    [InlineData("|:m m:|{Fine} |:m m:|{D.C. al Fine con repetizione}", "1-2 1-2 3-4 3-4 1-2 1-2")]
    [InlineData("|:m m:| m{D.C. con rep.}", "1-2 1-3 1-2 1-3")]
    [InlineData("|:m m [1 m:|] [2 m{Fine}] m m{D.C. al Fine}", "1-3 1-2 4-6 1-2 4")]
    [InlineData("|:m [1 m:|] [2 m:|] m{D.C.}", "1-2 1 3-4 1 3-4")]
    [InlineData("|:m [1 m:|] m{D.C.}", "1-2 1 3 1 3")]
    [InlineData("|:m $m [1 m:|] [2 m] m{D.S.}", "1-3 1-2 4-5 2 4-5")] // the segno is inside the repeated section
    [InlineData("|:m $[1 m m:|] [2 m] m{D.S.}", "1-3 1 4-5 2-5")] // or inside an ending
    [InlineData("m m{To Coda} m{D.C. al Coda} @|:m m:| m", "1-3 1-2 4-5 4-6")] // the coda's own repeats are new
    // An ending that holds the mark the jump leads to is the one it takes.
    [InlineData("|:m [1 m{To Coda}:|] [2 m] m{D.C. al Coda} @m", "1-2 1 3-4 1-2 5")]
    // A D.C. can close a first ending, with the repeat sign or in its place.
    [InlineData("|:m [1 m{D.C.}:|] [2 m] m", "1-2 1 3-4")]
    [InlineData("m m [1 m{D.C. al Fine}] [2 m{Fine}] m", "1-3 1-2 4")]
    public void Create_JumpsWithRepeats_TakesTheRepeatsOnce(string notation, string expected) =>
        Assert.Equal(Expand(expected), PlayWhole(RepeatTestScores.Parse(notation)));

    // As for a repeated section, everything a jump needs has to be selected.
    [Theory]
    [InlineData("m m{Fine} m m{D.C. al Fine} m", 1, 4, "1-4 1-2")]
    [InlineData("m m{Fine} m m{D.C. al Fine} m", 2, 5, "2-5")]
    [InlineData("m m{Fine} m m{D.C. al Fine} m", 1, 3, "1-3")]
    [InlineData("m $m m{To Coda} m{D.S. al Coda} @m m", 2, 5, "2-4 2-3 5")]
    [InlineData("m $m m{To Coda} m{D.S. al Coda} @m m", 2, 4, "2-4")]
    [InlineData("m $m m{To Coda} m{D.S. al Coda} @m m", 3, 6, "3-6")]
    public void Create_SelectedMeasures_FollowsOnlyWholeJumps(string notation, int first, int last, string expected) =>
        Assert.Equal(Expand(expected), Play(RepeatTestScores.Parse(notation), first, last));

    [Fact]
    public void Create_ManyJumps_AreCapped()
    {
        string notation = string.Concat(Enumerable.Repeat("m{D.C.} ", 20));

        // Every followed jump plays one measure more than the one before it; the last leg goes on to the end.
        Assert.Equal(Enumerable.Range(1, 16).Sum() + 20, PlayWhole(RepeatTestScores.Parse(notation)).Count);
    }

    private static IReadOnlyList<int> PlayWhole(Score score) => Play(score, 1, score.Measures.Count);

    // Measure numbers count from 1, as printed.
    private static IReadOnlyList<int> Play(Score score, int first, int last) =>
        [.. ScorePlayOrder.Create(score, first - 1, last - 1).Select(index => index + 1)];

    private static IReadOnlyList<int> Expand(string runs) =>
        [.. runs.Split(' ').SelectMany(run =>
        {
            int[] ends = [.. run.Split('-').Select(int.Parse)];
            return Enumerable.Range(ends[0], ends[^1] - ends[0] + 1);
        })];
}
