using PianoMapper.Music;

namespace PianoMapper.Web.Practice;

/// <summary>A note that needs work, with the figure that says why.</summary>
/// <param name="Staff">The staff to draw it on.</param>
/// <param name="IsStaffRecorded">False for older runs that never stored a staff: then it is a guess from the pitch.</param>
/// <param name="Comparison">What the figure is measured against; null when that would be the same runs again.</param>
public sealed record WeakNoteView(Pitch Pitch, Staff Staff, bool IsStaffRecorded, string Name, string Figure, string? Comparison);
