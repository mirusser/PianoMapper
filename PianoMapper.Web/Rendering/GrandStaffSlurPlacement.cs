using PianoMapper.Rendering;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// How a slur keeps clear of the notes it covers, as engraving programs do it: it arches higher, and where that would take
/// too steep an arch (a tall stem right beside its end) its nearest end leaves its note instead. canvas.js draws the arc, a
/// cubic Bezier whose control points stand a third of the way in, so its height at a share s of its length is
/// 3 * s * (1 - s) of its control points', on a canvas of any size.
/// </summary>
internal static class GrandStaffSlurPlacement
{
    // canvas.js starts a slur this far off the place it is given, and draws it this thick in its middle.
    internal const double TipOffsetInStaffSpaces = 1;
    private const double CenterThicknessInStaffSpaces = 0.19;
    // canvas.js gives a slur a height between these for its length, when the notes under it need no more.
    private const double MinimumHeightInStaffSpaces = 0.6;
    private const double MaximumUsualHeightInStaffSpaces = 1.6;
    // MuseScore keeps 0.4 staff space of air between a slur and the notes under it; the rest is half of the arc's thickness.
    private const double ClearanceInStaffSpaces = 0.5;
    // As high as an arch gets before its ends give way. It is never higher than long either, as in MuseScore, on the smallest
    // score canvas, where a scene X unit is about 45 staff spaces.
    private const double MaximumHeightInStaffSpaces = 5;
    private const double SmallestCanvasStaffSpacesPerSceneX = 45;
    private const double HeightStepInStaffSpaces = 0.2;
    // An end belongs at its note, so leaving it costs far more than a higher arch does, and a slur past a stem right before its
    // end looks as it does in the engraved Beyer Op. 101 No. 38. One at the edge of the row has no note.
    private const double EndLiftCost = 5;
    private const double OpenEndLiftCost = 0.5;

    /// <summary>
    /// The slur raised off the ink it covers: <paramref name="inkEdges"/> are the outermost points, on the side it bends to,
    /// of what stands between its ends. An open end is one at the edge of the row, where the slur goes on in another one.
    /// </summary>
    internal static GrandStaffSlur Clear(
        GrandStaffSlur slur,
        IEnumerable<(double X, double Y)> inkEdges,
        double staffSpace,
        bool startIsOpen,
        bool endIsOpen)
    {
        int sign = slur.CurveDirection == StemDirection.Up ? 1 : -1;
        (double Share, double Height)[] needed =
        [
            .. inkEdges
                .Select(edge => (Share: (edge.X - slur.X0) / (slur.X1 - slur.X0), edge.Y))
                .Select(edge => (
                    edge.Share,
                    Height: (sign * (edge.Y - double.Lerp(slur.Y0, slur.Y1, edge.Share)) / staffSpace) +
                        ClearanceInStaffSpaces - TipOffsetInStaffSpaces))
                .Where(edge => edge.Height > 0),
        ];
        if (needed.Length == 0)
        {
            return slur;
        }

        // Of all the heights that could clear it, the one that costs least together with the lifts its ends then need.
        double maximumHeight = Math.Clamp(
            (slur.X1 - slur.X0) * SmallestCanvasStaffSpacesPerSceneX, MinimumHeightInStaffSpaces, MaximumHeightInStaffSpaces);
        var best = (Cost: double.PositiveInfinity, Height: 0d, StartLift: 0d, EndLift: 0d);
        for (double height = MinimumHeightInStaffSpaces; height <= maximumHeight; height += HeightStepInStaffSpaces)
        {
            double startLift = 0;
            double endLift = 0;
            foreach (var (share, neededHeight) in needed)
            {
                double missing = neededHeight - (3 * share * (1 - share) * height);
                if (missing <= 0)
                {
                    continue;
                }

                // What the arch cannot clear, the nearest end does alone, and both ends together do near the middle.
                if (share < 2 / 3d)
                {
                    startLift = Math.Max(startLift, share < 1 / 3d ? missing / (1 - share) : missing);
                }

                if (share > 1 / 3d)
                {
                    endLift = Math.Max(endLift, share > 2 / 3d ? missing / share : missing);
                }
            }

            double cost = height + (startLift * (startIsOpen ? OpenEndLiftCost : EndLiftCost)) +
                (endLift * (endIsOpen ? OpenEndLiftCost : EndLiftCost));
            if (cost < best.Cost)
            {
                best = (cost, height, startLift, endLift);
            }
        }

        return slur with
        {
            Y0 = slur.Y0 + (sign * best.StartLift * staffSpace),
            Y1 = slur.Y1 + (sign * best.EndLift * staffSpace),
            HeightInStaffSpaces = best.Height,
        };
    }

    /// <summary>The outermost Y of the slur's ink on the side it bends to.</summary>
    internal static double GetOuterY(GrandStaffSlur slur, double staffSpace) =>
        GetOuterEdge(slur, staffSpace).Select(edge => edge.Y)
            .Aggregate(slur.CurveDirection == StemDirection.Up ? Math.Max : Math.Min);

    /// <summary>Points on the outer edge of the slur's ink, as high as canvas.js can draw it, spread evenly over its length.</summary>
    internal static IEnumerable<(double X, double Y)> GetOuterEdge(GrandStaffSlur slur, double staffSpace)
    {
        const int parts = 12;
        int sign = slur.CurveDirection == StemDirection.Up ? 1 : -1;
        double height = Math.Max(MaximumUsualHeightInStaffSpaces, slur.HeightInStaffSpaces);
        return Enumerable.Range(0, parts + 1).Select(part =>
        {
            double share = part / (double)parts;
            double arch = 3 * share * (1 - share);
            double y = double.Lerp(slur.Y0, slur.Y1, share) + (sign * staffSpace *
                (TipOffsetInStaffSpaces + (arch * (height + (2 * CenterThicknessInStaffSpaces / 3)))));
            return (double.Lerp(slur.X0, slur.X1, share), y);
        });
    }
}
