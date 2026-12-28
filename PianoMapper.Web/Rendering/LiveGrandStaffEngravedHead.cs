namespace PianoMapper.Web.Rendering;

/// <summary>Width-independent ink for an already placed live notehead.</summary>
internal sealed record LiveGrandStaffEngravedHead(
    GrandStaffNote Note,
    IReadOnlyList<GrandStaffLine> LedgerLines,
    GrandStaffTieNotehead TieHead,
    GrandStaffGlyph? Accidental,
    GrandStaffAccidentalPlacement.Sign? Sign);
