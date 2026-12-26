namespace PianoMapper.Web.Rendering;

/// <summary>
/// The strokes across a note's stem, or over or under a whole note, that tell to repeat it. canvas.js draws them in staff
/// spaces around <paramref name="Y"/>.
/// </summary>
/// <param name="Marks">How many strokes.</param>
/// <param name="Y">The middle of all of them.</param>
public sealed record GrandStaffTremolo(int Marks, double Y);
