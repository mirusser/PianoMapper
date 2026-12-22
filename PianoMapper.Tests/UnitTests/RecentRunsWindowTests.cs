using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class RecentRunsWindowTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void FewRuns_AreAllShownWithNothingToExpand(int runCount)
    {
        RecentRunsWindow window = RecentRunsWindow.Fewest;

        Assert.Equal(runCount, window.CountShown(runCount));
        Assert.False(window.CanShowMore(runCount));
        Assert.False(window.CanShowLess(runCount));
    }

    [Fact]
    public void ShowMore_AddsTenAtATimeUntilEveryRunIsListed()
    {
        const int RunCount = 23;
        RecentRunsWindow window = RecentRunsWindow.Fewest;

        Assert.Equal((5, true, false), Describe(window));
        window = window.ShowMore();
        Assert.Equal((15, true, true), Describe(window));
        window = window.ShowMore();
        Assert.Equal((23, false, true), Describe(window));

        (int, bool, bool) Describe(RecentRunsWindow shown) =>
            (shown.CountShown(RunCount), shown.CanShowMore(RunCount), shown.CanShowLess(RunCount));
    }

    [Fact]
    public void ExpandedList_WhoseHistoryShrinksToAFewRuns_HasNothingLeftToFold()
    {
        RecentRunsWindow window = RecentRunsWindow.Fewest.ShowMore();

        Assert.False(window.CanShowLess(runCount: 4));
    }
}
