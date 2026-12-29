using Pianoer.Music;

namespace Pianoer.Rendering;

public readonly record struct StaffPosition(
    Staff Staff,
    int DiatonicOffset,
    IReadOnlyList<int> LedgerLineOffsets);
