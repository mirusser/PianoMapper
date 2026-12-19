namespace PianoMapper.Web.Rendering;

/// <summary>
/// The bracket over a tuplet that no beam of its own holds together: a line at <see cref="Y"/> over its notes and rests, the
/// first at <see cref="X0"/> and the last at <see cref="X1"/>, hooked down at both ends, with the numeral
/// (<see cref="Text"/>) in a gap in its middle. The canvas carries it past the outer heads.
/// </summary>
public sealed record GrandStaffTupletBracket(double X0, double X1, double Y, string Text);
