namespace PianoMapper.Web.Rendering;

/// <summary>
/// The columns of the accidentals that sound together on a staff, left of the leftmost of its heads. Music Theory for the
/// 21st-Century Classroom prints the highest note's sign next to the heads, then the lowest one's, then the ones between them
/// (p. 31); a chord with more signs goes on like that from the outside in, as engravers do. Each stands in the first column
/// where it is clear of the others. canvas.js draws them from these positions and moves them together where a canvas is too
/// narrow (getAccidentalPlaces).
/// </summary>
internal static class GrandStaffAccidentalPlacement
{
    /// <summary>
    /// How far left of the leftmost head's centre a sharp's centre sits in the first column, in scene-X units, and where it ends
    /// every other sign of the column ends too. On a real 916 x 240 canvas (440 px per scene-X unit, 7.53 px per staff space)
    /// that leaves a third of a staff space before the head, as in the book, and at least 1 px before a down stem, which stands
    /// on the head's left.
    /// </summary>
    private const double FirstColumnOffset = 0.024;
    private const double StaffSpacesPerSceneX = 440 / 7.5276;
    private const double HeadHalfWidthInStaffSpaces = 0.6;
    /// <summary>
    /// Two signs a seventh apart share a column, as in the book, and two a sixth apart do not. canvas.js has the same number, in
    /// staff spaces.
    /// </summary>
    private const int StepsApartInOneColumn = 6;

    private static readonly double sharpWidth = GrandStaffSceneBuilder.GetAccidentalInk("♯").Width;
    private static readonly double firstColumnRight = (FirstColumnOffset * StaffSpacesPerSceneX) - (sharpWidth / 2);
    /// <summary>What the first column keeps from the head, and every other one from the column before it.</summary>
    private static readonly double gap = firstColumnRight - HeadHalfWidthInStaffSpaces;

    /// <summary>An accidental by its note's diatonic step. Two voices on one note have one sign between them.</summary>
    internal readonly record struct Sign(int Step, string Text);

    /// <summary>
    /// How far left of the leftmost head's centre each sign belongs, in scene-X units: where a sharp's centre would be that ends
    /// where the sign does.
    /// </summary>
    internal static IReadOnlyDictionary<Sign, double> GetOffsets(IEnumerable<Sign> signs) =>
        Place(signs).ToDictionary(item => item.Key, item => (item.Value + (sharpWidth / 2)) / StaffSpacesPerSceneX);

    /// <summary>How much more room than one sharp the signs take, in scene-X units; none without a sign.</summary>
    internal static double GetRoomPastOneSharp(IEnumerable<Sign> signs) =>
        Place(signs)
            .Select(item => (item.Value + GetWidth(item.Key) - firstColumnRight - sharpWidth) / StaffSpacesPerSceneX)
            .Append(0)
            .Max();

    /// <summary>The right edge of every sign, in staff spaces left of the leftmost head's centre.</summary>
    private static Dictionary<Sign, double> Place(IEnumerable<Sign> signs)
    {
        var rights = new Dictionary<Sign, double>();
        foreach (Sign sign in FromTheOutsideIn([.. signs.Distinct().OrderByDescending(sign => sign.Step)]))
        {
            KeyValuePair<Sign, double>[] near = [.. rights.Where(other => Math.Abs(other.Key.Step - sign.Step) < StepsApartInOneColumn)];
            rights[sign] = near
                .Select(other => other.Value + GetWidth(other.Key) + gap)
                .Append(firstColumnRight)
                .Order()
                .First(right => near.All(other =>
                    right >= other.Value + GetWidth(other.Key) + gap - 1e-9 ||
                    right + GetWidth(sign) + gap <= other.Value + 1e-9));
        }

        return rights;
    }

    /// <summary>The first, the last, the second, the last but one, and so on.</summary>
    private static IEnumerable<Sign> FromTheOutsideIn(Sign[] fromTheTop) =>
        fromTheTop.Select((_, index) => fromTheTop[index % 2 == 0 ? index / 2 : ^((index + 1) / 2)]);

    private static double GetWidth(Sign sign) => GrandStaffSceneBuilder.GetAccidentalInk(sign.Text).Width;
}
