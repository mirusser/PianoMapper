namespace PianoMapper.Web.Rendering;

/// <summary>The end of a slur that is on a grace note, whose X only canvas.js knows.</summary>
/// <param name="Group">Its index in <see cref="GrandStaffScene.GraceGroups"/>.</param>
/// <param name="Chord">Its index in that group.</param>
/// <param name="IsAtItsMainNote">Whether the slur's other end is the note that the group stands before or after.</param>
public sealed record GrandStaffGraceSlurEnd(int Group, int Chord, bool IsAtItsMainNote);
