using PianoMapper.Practice;

namespace PianoMapper.Web.Rendering;

/// <param name="NoteX">
/// For a note's accidental, the X of the head it belongs to: canvas.js keeps the sign as many staff spaces left of it on
/// any canvas, since scene X and staff spaces do not scale alike.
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
    double? NoteX = null);
