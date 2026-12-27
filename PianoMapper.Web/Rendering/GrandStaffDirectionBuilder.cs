namespace PianoMapper.Web.Rendering;

/// <summary>Places a window's direction marks: which of them it shows, and where they start and end across it.</summary>
internal static class GrandStaffDirectionBuilder
{
    // The room one lane of marks takes, its air included. The engraved letters of a dynamic need more than words do.
    private const double LaneHeightInStaffSpaces = 2.2;
    private const double DynamicLaneHeightInStaffSpaces = 2.8;

    // How far a mark's ink may reach from the middle of its lane. The tail of an f reaches the furthest.
    private const double MarkReachInStaffSpaces = 1;
    private const double DynamicReachInStaffSpaces = 1.35;

    // A hairpin that runs on over a page break is neither closed nor fully open there, on either page.
    private const double NarrowBreakOpening = 0.4;
    private const double WideBreakOpening = 0.6;

    private const double BeatComparisonTolerance = 1e-9;

    internal static bool IsVisible(ScoreDirectionMark mark, int firstMeasureIndex, int lastMeasureIndexExclusive) =>
        mark.Start.MeasureIndex < lastMeasureIndexExclusive &&
        (mark.Start.MeasureIndex >= firstMeasureIndex || mark.End?.CompareTo((firstMeasureIndex, 0)) > 0);

    internal static double GetLaneHeightInStaffSpaces(IEnumerable<ScoreDirectionMark> visibleMarks, ScoreDirectionLane lane) =>
        visibleMarks.Any(mark => mark.Lane == lane && mark.Kind == GrandStaffDirectionKind.Dynamics)
            ? DynamicLaneHeightInStaffSpaces
            : LaneHeightInStaffSpaces;

    internal static double GetReachInStaffSpaces(GrandStaffDirectionKind kind) =>
        kind == GrandStaffDirectionKind.Dynamics ? DynamicReachInStaffSpaces : MarkReachInStaffSpaces;

    internal static IReadOnlyList<GrandStaffDirection> Build(
        IReadOnlyList<ScoreDirectionMark> visibleMarks,
        Func<ScoreDirectionLane, double> getLaneY,
        IReadOnlyDictionary<int, ScoreNotationMeasureLayout> measureLayouts,
        int firstMeasureIndex,
        int lastMeasureIndexExclusive,
        double rowEndX)
    {
        var directions = new List<GrandStaffDirection>(visibleMarks.Count);
        foreach (ScoreDirectionMark mark in visibleMarks)
        {
            bool startsHere = mark.Start.MeasureIndex >= firstMeasureIndex;
            ScoreNotationMeasureLayout layout = measureLayouts[startsHere ? mark.Start.MeasureIndex : firstMeasureIndex];
            bool isOnBarline = mark.EndsMeasure ||
                (mark.IsJumpTarget && mark.Start.Beat >= layout.LengthInBeats - BeatComparisonTolerance);
            double x = !startsHere ? layout.StartX : isOnBarline ? layout.EndX : layout.GetHeadX(mark.Start.Beat);
            double y = getLaneY(mark.Lane);
            if (mark.Kind != GrandStaffDirectionKind.Hairpin)
            {
                directions.Add(new GrandStaffDirection(
                    mark.Kind, startsHere ? mark.Text : ScoreDirectionMark.HeldPedal, x, y, mark.EndsMeasure));
                continue;
            }

            (int endMeasure, double endBeat) = mark.End!.Value;
            // One that closes at the next page's first moment closes at this page's end.
            bool endsHere = mark.End.Value.CompareTo((lastMeasureIndexExclusive, 0)) <= 0;
            double endX = endMeasure < lastMeasureIndexExclusive ? measureLayouts[endMeasure].GetHeadX(endBeat) : rowEndX;
            if (endX <= x)
            {
                continue;
            }

            double startOpening = startsHere ? 0 : NarrowBreakOpening;
            double endOpening = endsHere ? 1 : WideBreakOpening;
            directions.Add(new GrandStaffDirection(
                mark.Kind,
                mark.Text,
                x,
                y,
                EndX: endX,
                StartOpening: mark.IsDiminuendo ? 1 - startOpening : startOpening,
                EndOpening: mark.IsDiminuendo ? 1 - endOpening : endOpening));
        }

        return directions;
    }
}
