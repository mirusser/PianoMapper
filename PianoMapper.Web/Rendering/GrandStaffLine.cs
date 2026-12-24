namespace PianoMapper.Web.Rendering;

/// <param name="IsWholeNoteLedger">Whether this is the ledger line of a whole note, whose head is wider than the others.</param>
public sealed record GrandStaffLine(
    double X0,
    double Y0,
    double X1,
    double Y1,
    GrandStaffLineKind Kind,
    bool IsWholeNoteLedger = false);
