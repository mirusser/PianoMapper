namespace PianoMapper.Web.Rendering;

/// <summary>
/// The grace notes before one main note, from left to right. A small head's width and scene X do not scale alike, so
/// canvas.js puts them side by side in staff spaces, up against what they stand before.
/// </summary>
/// <param name="AnchorX">The X of the leftmost head they stand before.</param>
/// <param name="IsBeforeBarline">Whether <paramref name="AnchorX"/> is the barline that ends their measure, not a head.</param>
public sealed record GrandStaffGraceGroup(double AnchorX, bool IsBeforeBarline, IReadOnlyList<GrandStaffGraceChord> Chords);
