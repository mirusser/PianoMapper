namespace PianoMapper.Web.Rendering;

/// <summary>
/// Heads that stand beside their stem's column, for a 2nd or another voice's note. A 2nd is a head wide, and scene X and staff
/// spaces do not scale alike, so canvas.js moves everything at <paramref name="X"/> to
/// <paramref name="DistanceInStaffSpaces"/> from <paramref name="ColumnX"/> on the canvas it draws on.
/// </summary>
/// <param name="X">Where the scene has the heads, and what belongs to them.</param>
/// <param name="ColumnX">The X of the heads that stay in the column.</param>
/// <param name="DistanceInStaffSpaces">How far beside the column they stand, negative for the left side.</param>
/// <param name="LimitX">The next head on their staff, or the barline, on that side. They do not run into it.</param>
public sealed record GrandStaffHeadShift(double X, double ColumnX, double DistanceInStaffSpaces, double LimitX)
{
    /// <summary>
    /// The next head or barline on the column's other side, when the whole chord may move that way to make room: one played
    /// live stands where it was pressed, which can be right behind a barline. A score has kept the room free.
    /// </summary>
    public double? ColumnLimitX { get; init; }
}
