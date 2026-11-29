using PianoMapper.Rendering;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// A tie between two noteheads' centres, or between one and the edge of its row. Its tips stand
/// <paramref name="TipOffsetInStaffSpaces"/> off the centres' line, towards <paramref name="CurveDirection"/>, and the insets
/// are how far along the staff they stand in from the two X (see <see cref="GrandStaffTiePlacement"/>).
/// </summary>
public sealed record GrandStaffTie(
    double X0,
    double Y0,
    double X1,
    double Y1,
    StemDirection CurveDirection,
    bool IsActive,
    double TipOffsetInStaffSpaces,
    double StartInsetInStaffSpaces,
    double EndInsetInStaffSpaces);
