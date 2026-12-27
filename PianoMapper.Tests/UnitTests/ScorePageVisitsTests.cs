using PianoMapper.Music;
using PianoMapper.Web.Pages;
using PianoMapper.Web.Playback;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScorePageVisitsTests
{
    private const int BeatsPerMeasure = RepeatTestScores.BeatsPerMeasure;

    public static TheoryData<int> VisibleMeasureCounts => [.. Enumerable.Range(1, 12)];

    [Theory]
    [MemberData(nameof(VisibleMeasureCounts))]
    public void GetState_LinearPerformance_EqualsThePagesInOrder(int visibleMeasureCount)
    {
        Score score = RepeatTestScores.Parse(string.Concat(Enumerable.Repeat("m ", 13)));
        Score pickup = score with { Measures = [score.Measures[0] with { LengthInBeats = 1.5 }, .. score.Measures.Skip(1)] };
        foreach (Score linear in new[] { score, pickup, RepeatTestScores.Parse("m") })
        {
            var visits = new ScorePageVisits(ScorePerformance.CreateLinear(linear), visibleMeasureCount);

            for (double beats = -1; beats <= (14 * BeatsPerMeasure); beats += 0.25)
            {
                Assert.Equal(
                    ScoreGrandStaffWindowPair.FromCursorBeats(linear, beats, visibleMeasureCount),
                    visits.GetState(beats));
            }
        }
    }

    [Fact]
    public void GetState_JumpBackToTheOtherRow_KeepsBothRowsAndMovesTheActiveOne()
    {
        ScorePageVisits visits = CreateReference(visibleMeasureCount: 5);

        // Measure 21 is the 24th played measure, and 18-21 come again after it.
        ScoreGrandStaffWindowPair.State before = visits.GetState(24 * BeatsPerMeasure - 0.001);
        ScoreGrandStaffWindowPair.State after = visits.GetState(24 * BeatsPerMeasure);

        Assert.Equal(21, GetActiveFirstMeasure(before));
        Assert.Equal(16, GetOtherFirstMeasure(before));
        Assert.True(before.IsOtherRowNext);
        Assert.Equal(16, GetActiveFirstMeasure(after));
        Assert.Equal(21, GetOtherFirstMeasure(after));
        Assert.True(after.IsOtherRowNext);
        Assert.Equal((before.UpperFirstMeasure, before.LowerFirstMeasure), (after.UpperFirstMeasure, after.LowerFirstMeasure));
        Assert.NotEqual(before.ActiveRow, after.ActiveRow);
    }

    [Fact]
    public void GetState_JumpInsideOnePage_TurnsNothing()
    {
        ScorePageVisits visits = CreateReference(visibleMeasureCount: 5);

        // 11-14, 11-13 and 15 are all on the third page: played measures 11 to 18.
        ScoreGrandStaffWindowPair.State[] states =
            [.. Enumerable.Range(10, 8).Select(played => visits.GetState(played * BeatsPerMeasure)).Distinct()];

        Assert.Equal(11, GetActiveFirstMeasure(Assert.Single(states)));
    }

    // Forward over pages that are skipped, and back to a page long gone.
    [Fact]
    public void GetState_DalSegnoAlCoda_ShowsTheSegnosAndTheCodasPageBeforeTheirJump()
    {
        ScorePerformance performance = CreatePerformance(
            RepeatTestScores.Parse("m m $m m{To Coda} m m m m m m{D.S. al Coda} @m m"));
        var visits = new ScorePageVisits(performance, visibleMeasureCount: 2);

        (int? Active, int? Next)[] pages =
        [
            .. Enumerable.Range(0, performance.WrittenMeasures.Count)
                .Select(played => visits.GetState(played * BeatsPerMeasure))
                .Select(state => (GetActiveFirstMeasure(state), state.IsOtherRowNext ? GetOtherFirstMeasure(state) : null))
                .Distinct(),
        ];

        Assert.Equal([(1, 3), (3, 5), (5, 7), (7, 9), (9, 3), (3, 11), (11, null)], pages);
    }

    [Theory]
    [MemberData(nameof(VisibleMeasureCounts))]
    public void GetState_ReferenceStructure_ShowsThePlayedMeasureAndThePagePlayedNext(int visibleMeasureCount)
    {
        ScorePerformance performance = CreatePerformance(RepeatTestScores.CreateReference());
        var visits = new ScorePageVisits(performance, visibleMeasureCount);
        int[] pages = [.. performance.WrittenMeasures.Select(measure => measure / visibleMeasureCount)];

        for (int played = 0; played < pages.Length; played++)
        {
            ScoreGrandStaffWindowPair.State state = visits.GetState((played * BeatsPerMeasure) + 1);
            int? nextPage = pages.Skip(played).Where(page => page != pages[played]).Select(page => (int?)page).FirstOrDefault();

            Assert.Equal(pages[played], state.ActivePageIndex);
            Assert.Equal((pages[played] * visibleMeasureCount) + 1, GetActiveFirstMeasure(state));
            Assert.NotEqual(state.UpperFirstMeasure, state.LowerFirstMeasure);
            Assert.Equal(nextPage.HasValue, state.IsOtherRowNext);
            if (nextPage.HasValue)
            {
                Assert.Equal((nextPage.Value * visibleMeasureCount) + 1, GetOtherFirstMeasure(state));
            }
        }
    }

    [Theory]
    [MemberData(nameof(VisibleMeasureCounts))]
    public void GetState_NextVisitStarts_TheRowThatShowedItBecomesActiveWithoutChanging(int visibleMeasureCount)
    {
        ScorePageVisits visits = CreateReference(visibleMeasureCount);

        for (int played = 1; played < 89; played++)
        {
            ScoreGrandStaffWindowPair.State before = visits.GetState((played * BeatsPerMeasure) - 0.5);
            ScoreGrandStaffWindowPair.State after = visits.GetState(played * BeatsPerMeasure);
            if (before.ActivePageIndex == after.ActivePageIndex)
            {
                Assert.Equal(before, after);
            }
            else
            {
                Assert.NotEqual(before.ActiveRow, after.ActiveRow);
                Assert.Equal(GetOtherFirstMeasure(before), GetActiveFirstMeasure(after));
            }
        }
    }

    [Fact]
    public void GetState_AfterTheEnd_StaysOnTheLastPlayedPage()
    {
        // 11-14 play as 11-14, 11-13: at one measure per page the last played page is the third one.
        Score loaded = RepeatTestScores.CreateReference();
        var visits = new ScorePageVisits(
            ScorePerformance.Create(loaded, ScoreMeasureRange.Create(loaded, 10, 13), 10, 13),
            visibleMeasureCount: 1);

        ScoreGrandStaffWindowPair.State state = visits.GetState(100);

        Assert.Equal(2, state.ActivePageIndex);
        Assert.Equal(2, GetOtherFirstMeasure(state));
        Assert.False(state.IsOtherRowNext);
    }

    [Fact]
    public void GetState_BeforeTheFirstBeat_IsTheFirstPage() =>
        Assert.Equal(
            ScoreGrandStaffWindowPair.FromPageIndex(68, 0, 5),
            CreateReference(visibleMeasureCount: 5).GetState(-3));

    [Fact]
    public void GetState_OnePage_HasNoOtherRow()
    {
        ScorePerformance performance = CreatePerformance(RepeatTestScores.Parse("m m:| m"));

        ScoreGrandStaffWindowPair.State state = new ScorePageVisits(performance, 5).GetState(13);

        Assert.Equal(ScoreGrandStaffWindowPair.FromPageIndex(3, 0, 5), state);
        Assert.Null(state.LowerFirstMeasure);
    }

    [Theory]
    [InlineData(23.9, 21, "Current")]
    [InlineData(23.9, 16, "Look ahead")] // played next although its measures come earlier
    [InlineData(24, 16, "Current")]
    [InlineData(24, 21, "Look ahead")]
    [InlineData(88, 66, "Current")]
    [InlineData(88, 61, "Previous")]
    public void GetScoreRowStatus_PagesInPlayOrder_SaysWhatIsPlayedNext(double playedMeasures, int firstMeasure, string expected) =>
        Assert.Equal(
            expected,
            Piano.GetScoreRowStatus(
                CreateReference(visibleMeasureCount: 5).GetState(playedMeasures * BeatsPerMeasure),
                firstMeasure - 1,
                visibleMeasureCount: 5));

    private static ScorePerformance CreatePerformance(Score score) =>
        ScorePerformance.Create(score, score, 0, score.Measures.Count - 1);

    private static ScorePageVisits CreateReference(int visibleMeasureCount) =>
        new(CreatePerformance(RepeatTestScores.CreateReference()), visibleMeasureCount);

    // Measure numbers count from 1, as printed.
    private static int? GetActiveFirstMeasure(ScoreGrandStaffWindowPair.State state) =>
        (state.ActiveRow == ScoreGrandStaffWindowPair.PhysicalRow.Upper ? state.UpperFirstMeasure : state.LowerFirstMeasure) + 1;

    private static int? GetOtherFirstMeasure(ScoreGrandStaffWindowPair.State state) =>
        (state.ActiveRow == ScoreGrandStaffWindowPair.PhysicalRow.Upper ? state.LowerFirstMeasure : state.UpperFirstMeasure) + 1;
}
