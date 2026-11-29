namespace PianoMapper.Web.Rendering;

/// <summary>
/// One row's part of a first or second ending's bracket: a line over the treble staff at <see cref="Y"/>, from the boundary
/// at <see cref="X0"/> to the one at <see cref="X1"/>, with the hooks and the label ("1.") that this part has. The canvas
/// sets its ends in where a repeat sign stands at that boundary.
/// </summary>
public sealed record GrandStaffEndingBracket(
    double X0,
    double X1,
    double Y,
    string Label,
    bool HasLeftHook,
    bool HasRightHook);
