namespace PianoMapper.Web.Components;

/// <summary>How far the recent runs are unfolded: the latest few, and ten more with every Show more.</summary>
internal readonly record struct RecentRunsWindow
{
    private const int FewestCount = 5;
    private const int StepCount = 10;

    private readonly int extraCount;

    private RecentRunsWindow(int extraCount) => this.extraCount = extraCount;

    /// <summary>The latest few runs, as the card starts and as Show less leaves it.</summary>
    internal static RecentRunsWindow Fewest { get; }

    internal RecentRunsWindow ShowMore() => new(extraCount + StepCount);

    internal int CountShown(int runCount) => Math.Min(runCount, FewestCount + extraCount);

    internal bool CanShowMore(int runCount) => CountShown(runCount) < runCount;

    internal bool CanShowLess(int runCount) => CountShown(runCount) > FewestCount;
}
