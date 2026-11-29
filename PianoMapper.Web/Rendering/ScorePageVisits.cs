using PianoMapper.Music;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// The pages of a score in the order a performance plays them, neighbours on one page joined into one visit. Visit k is on the
/// upper row when k is even; the other row shows the page played next, so a jump back is on screen before it happens, and
/// after the last visit the page played before it. Without repeats visit k is page k.
/// </summary>
internal sealed class ScorePageVisits
{
    private readonly List<(int PageIndex, double StartBeat)> visits = [];

    internal ScorePageVisits(ScorePerformance performance, int visibleMeasureCount)
    {
        ArgumentNullException.ThrowIfNull(performance);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(visibleMeasureCount);

        VisibleMeasureCount = visibleMeasureCount;
        for (int playedMeasure = 0; playedMeasure < performance.WrittenMeasures.Count; playedMeasure++)
        {
            int pageIndex = performance.WrittenMeasures[playedMeasure] / visibleMeasureCount;
            if (visits.Count == 0 || visits[^1].PageIndex != pageIndex)
            {
                visits.Add((pageIndex, performance.PlayedMeasureStartBeats[playedMeasure]));
            }
        }
    }

    internal int VisibleMeasureCount { get; }

    /// <summary>The pages to show at a played beat.</summary>
    internal ScoreGrandStaffWindowPair.State GetState(double playedBeats)
    {
        if (visits.Count == 1)
        {
            return ScoreGrandStaffWindowPair.FromPageIndex(measureCount: 1, activePageIndex: 0, VisibleMeasureCount);
        }

        int visit = 0;
        while (visit + 1 < visits.Count && playedBeats >= visits[visit + 1].StartBeat)
        {
            visit++;
        }

        bool isOtherRowNext = visit + 1 < visits.Count;
        return ScoreGrandStaffWindowPair.CreatePair(
            isUpperActive: visit % 2 == 0,
            visits[visit].PageIndex,
            visits[isOtherRowNext ? visit + 1 : visit - 1].PageIndex,
            isOtherRowNext,
            VisibleMeasureCount);
    }
}
