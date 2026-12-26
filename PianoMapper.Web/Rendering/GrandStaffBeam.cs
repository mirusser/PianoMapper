using PianoMapper.Rendering;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// One beam, from stem to stem. A hook (the partial beam of one note, see <see cref="IsHook"/>) starts at its note's stem
/// and ends where its room does: canvas.js draws it a fixed length in staff spaces, but never beyond (X1, Y1). The strokes
/// of a tremolo between two notes are beams that stop short of both (see <see cref="TremoloSpan"/>).
/// </summary>
public sealed record GrandStaffBeam(
    double X0,
    double Y0,
    double X1,
    double Y1,
    int Count,
    StemDirection StemDirection,
    int Level = 0,
    bool IsHook = false,
    GrandStaffTremoloSpan TremoloSpan = GrandStaffTremoloSpan.None);
