namespace PianoMapper.Web.Rendering;

/// <summary>
/// Where the heads of a measure stand beside its even time axis: each just right of its own moment, unless the notation
/// beside it needs more room than that leaves. A tight spot spreads to both sides and leaves the rest of the measure alone.
/// </summary>
internal static class ScoreHeadPlacement
{
    /// <summary>
    /// How far right of its moment a head wants to stand, and the least it keeps from both ends of the axis: half a head
    /// (4.5 px) and 2 px of air, measured on a real 928 x 240 canvas (446 px per scene-X unit).
    /// </summary>
    internal const double Inset = 0.0146;

    // The most of the axis that the inset, and everything that the first and the last head keep from its ends, may take. A
    // measure of a row of twelve between two repeat signs is not much longer than what they would take in a wider one.
    private const double InsetMaximumFraction = 1.0 / 5;
    private const double StartMaximumFraction = 1.0 / 2;
    private const double EndMaximumFraction = 1.0 / 3;

    // How much of its even gap a head keeps from the one before it, and what it keeps at least of it while there is a room
    // to be kept that the measure cannot hold otherwise.
    private const double MinimumShare = 0.75;
    private const double CrowdedShare = 0.5;

    // The most even gaps that a room may take: in a row of twelve a fixed room is many times a short note's own share of the
    // measure and would crush every other note.
    private const double MaximumRoomShare = 2.5;

    /// <summary>
    /// Between which two X a measure's heads stand: the inset from both ends of the axis, and the rooms that what the first
    /// head draws on its left and the last one on its right need on top of that.
    /// </summary>
    internal static (double LowX, double HighX) GetLimits(double startX, double endX, double startRoom, double endRoom)
    {
        double width = endX - startX;
        double inset = Math.Min(Inset, width * InsetMaximumFraction);
        return (
            startX + Math.Min(inset + startRoom, width * StartMaximumFraction),
            endX - Math.Min(inset + endRoom, width * EndMaximumFraction));
    }

    /// <summary>
    /// The X of the heads of every onset of a measure, in order: the positions nearest to where they want to be (least
    /// squares) that stay between the two limits and keep the gaps that their staves' rooms ask for.
    /// </summary>
    internal static IReadOnlyList<(double Beat, double X)> Place(
        double startX,
        double endX,
        double lengthInBeats,
        double lowX,
        double highX,
        IReadOnlyList<IReadOnlyList<ScoreHeadOnset>> staves)
    {
        double[] beats = [.. staves.SelectMany(staff => staff).Select(onset => onset.Beat).Distinct().Order()];
        double widthPerBeat = (endX - startX) / lengthInBeats;
        double[] gaps = GetMinimumGaps(beats, widthPerBeat, highX - lowX, staves);
        double[] xs = PlaceNearest([.. beats.Select(beat => startX + (beat * widthPerBeat) + Inset)], gaps, lowX, highX);
        return [.. beats.Zip(xs)];
    }

    /// <summary>The least distance of each onset from the one before it (0 for the first one).</summary>
    private static double[] GetMinimumGaps(
        double[] beats,
        double widthPerBeat,
        double availableWidth,
        IReadOnlyList<IReadOnlyList<ScoreHeadOnset>> staves)
    {
        double[] evenGaps = [.. beats.Select((beat, index) => index == 0 ? 0 : (beat - beats[index - 1]) * widthPerBeat)];
        double[] shares = [.. beats.Select(_ => MinimumShare)];
        foreach (IReadOnlyList<ScoreHeadOnset> staff in staves)
        {
            ScoreHeadOnset[] onsets = [.. staff.OrderBy(onset => onset.Beat)];
            foreach (var (before, after) in onsets.Zip(onsets.Skip(1)))
            {
                double room = Math.Max(before.RoomAfter, after.RoomBefore);
                double share = Math.Min(room / ((after.Beat - before.Beat) * widthPerBeat), MaximumRoomShare);
                int lastIndex = Array.IndexOf(beats, after.Beat);
                for (int index = Array.IndexOf(beats, before.Beat) + 1; index <= lastIndex; index++)
                {
                    shares[index] = Math.Max(shares[index], share);
                }
            }
        }

        // What a measure that cannot hold its gaps gives up, in this order: those without a room up to half of their even
        // gap, then the rooms as much, then all of them alike.
        double[][] stages =
        [
            shares,
            [.. shares.Select(share => share > MinimumShare ? share : CrowdedShare)],
            [.. shares.Select(_ => CrowdedShare)],
            [.. shares.Select(_ => 0.0)],
        ];
        double GetWidth(double[] stage) => stage.Zip(evenGaps, (share, gap) => share * gap).Sum();
        int stageIndex = 0;
        while (stageIndex < stages.Length - 2 && GetWidth(stages[stageIndex + 1]) > availableWidth)
        {
            stageIndex++;
        }

        double width = GetWidth(stages[stageIndex]);
        double nextWidth = GetWidth(stages[stageIndex + 1]);
        double progress = width <= availableWidth || width <= nextWidth
            ? 0
            : (width - availableWidth) / (width - nextWidth);
        return
        [
            .. evenGaps.Select((gap, index) =>
                gap * double.Lerp(stages[stageIndex][index], stages[stageIndex + 1][index], progress)),
        ];
    }

    // Isotonic regression: blocks of heads that stand at their least distance from each other, each where that moves its
    // heads the least.
    private static double[] PlaceNearest(double[] wantedXs, double[] gaps, double lowX, double highX)
    {
        var offsets = new double[wantedXs.Length];
        var blocks = new List<(double Sum, int Count)>();
        for (int index = 0; index < wantedXs.Length; index++)
        {
            offsets[index] = index == 0 ? 0 : offsets[index - 1] + gaps[index];
            blocks.Add((wantedXs[index] - offsets[index], 1));
            while (blocks.Count > 1 && blocks[^2].Sum / blocks[^2].Count > blocks[^1].Sum / blocks[^1].Count)
            {
                blocks[^2] = (blocks[^2].Sum + blocks[^1].Sum, blocks[^2].Count + blocks[^1].Count);
                blocks.RemoveAt(blocks.Count - 1);
            }
        }

        double highestX = Math.Max(lowX, highX - offsets.LastOrDefault());
        return
        [
            .. blocks
                .SelectMany(block => Enumerable.Repeat(Math.Clamp(block.Sum / block.Count, lowX, highestX), block.Count))
                .Zip(offsets, (x, offset) => x + offset),
        ];
    }
}
