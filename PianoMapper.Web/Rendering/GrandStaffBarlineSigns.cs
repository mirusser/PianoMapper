using PianoMapper.Music;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// Which repeat sign a boundary between two measures of a score window is drawn with. Only repeats are read, and only where
/// they mean something: a forward one on a measure's left barline and a backward one on its right. Whatever else a stored
/// barline carries (its style, a fermata) draws nothing; a segno or coda sign is a <see cref="ScoreDirectionMark"/>.
/// </summary>
internal static class GrandStaffBarlineSigns
{
    // How wide canvas.js draws a sign that repeats on one side and one that does on both, in scene-X units. They are sized
    // in staff spaces there, which scene X does not scale with, so this is measured on a real 928 x 240 canvas (446 px per
    // unit), the one where a staff space takes the most scene X: 15.7 px and 26.9 px.
    private const double OneSidedWidth = 0.0352;
    private const double TwoSidedWidth = 0.0603;

    /// <summary>
    /// The sign at the left barline of measure <paramref name="boundary"/>, which is also the right barline of the measure
    /// before it, or null for none. Each side counts only if its measure is in the window, so a section that ends where the
    /// next begins closes one row and opens the next.
    /// </summary>
    internal static GrandStaffLineKind? GetRepeatSign(
        Score score,
        int boundary,
        int firstMeasureIndex,
        int lastMeasureIndexExclusive)
    {
        bool endsSection = boundary > firstMeasureIndex &&
            score.Measures[boundary - 1].RightBarline?.Repeat == ScoreRepeatDirection.Backward;
        bool startsSection = boundary < lastMeasureIndexExclusive &&
            score.Measures[boundary].LeftBarline?.Repeat == ScoreRepeatDirection.Forward;
        return (endsSection, startsSection) switch
        {
            (true, true) => GrandStaffLineKind.RepeatBoth,
            (true, false) => GrandStaffLineKind.RepeatBackward,
            (false, true) => GrandStaffLineKind.RepeatForward,
            _ => null,
        };
    }

    /// <summary>
    /// How far a sign reaches into the measure after it. canvas.js centres a sign on its boundary, except that one that
    /// opens the window starts at the opening barline.
    /// </summary>
    internal static double GetReachAfter(GrandStaffLineKind sign, bool opensWindow) =>
        opensWindow ? GetWidth(sign) : GetWidth(sign) / 2;

    /// <summary>
    /// How far a sign at <paramref name="boundaryX"/> reaches into the measure before it: half of it, and what it has to
    /// move back to stay inside the staff's end.
    /// </summary>
    internal static double GetReachBefore(GrandStaffLineKind sign, double boundaryX, double staffEndX) =>
        Math.Max(GetWidth(sign) / 2, GetWidth(sign) - (staffEndX - boundaryX));

    private static double GetWidth(GrandStaffLineKind sign) =>
        sign == GrandStaffLineKind.RepeatBoth ? TwoSidedWidth : OneSidedWidth;
}
