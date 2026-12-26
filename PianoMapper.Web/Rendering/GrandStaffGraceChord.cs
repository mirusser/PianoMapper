using PianoMapper.Rendering;

namespace PianoMapper.Web.Rendering;

/// <summary>One stem of a <see cref="GrandStaffGraceGroup"/> with the grace notes on it.</summary>
/// <param name="Heads">From the one at the stem's start to the one nearest its end.</param>
/// <param name="StrokeCount">How many flags it has, or beams when it is beamed to a neighbour.</param>
/// <param name="HasSlash">Whether a stroke runs through its stem, which the first stem of a beam has for all of them.</param>
public sealed record GrandStaffGraceChord(
    IReadOnlyList<GrandStaffGraceHead> Heads,
    IReadOnlyList<double> LedgerLineYs,
    StemDirection StemDirection,
    double StemEndY,
    int StrokeCount,
    bool IsBeamedToNext,
    bool HasSlash);
