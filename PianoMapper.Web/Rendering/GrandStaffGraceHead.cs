namespace PianoMapper.Web.Rendering;

/// <param name="IsDisplaced">Whether it stands on the other side of its stem, beside the head a 2nd from it.</param>
/// <param name="Accidental">The sign it is printed with, or null.</param>
public sealed record GrandStaffGraceHead(double Y, bool IsDisplaced, string? Accidental);
