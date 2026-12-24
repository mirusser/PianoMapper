using PianoMapper.Practice;

namespace PianoMapper.Web.Rendering;

/// <param name="NoteX">
/// For a note's accidental, the X of the head it belongs to.
/// </param>
/// <param name="AnchorX">
/// For a note's accidental, the X of the leftmost head that sounds with its note on the staff: canvas.js keeps the sign as many
/// staff spaces left of it on any canvas that has the room, since scene X and staff spaces do not scale alike.
/// </param>
/// <param name="SignatureX">
/// For a sign of a key signature, the X of that signature's first one: canvas.js spaces the signs that share it in staff spaces.
/// </param>
/// <param name="RoomEndX">
/// For a meter change inside a row, where its measure's time axis starts: canvas.js centres the meter between that and the
/// barline or the new key before it.
/// </param>
public sealed record GrandStaffGlyph(
    string Text,
    double X,
    double Y,
    GrandStaffGlyphKind Kind,
    double? Height = null,
    bool IsActive = false,
    Verdict? Verdict = null,
    int Dots = 0,
    double? NoteX = null,
    double? AnchorX = null,
    double? SignatureX = null,
    double? RoomEndX = null);
