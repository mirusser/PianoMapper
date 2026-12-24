using PianoMapper.Music;
using PianoMapper.Rendering;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// What a tie's placement needs to know of a notehead. <see cref="OnsetX"/> is where its onset is, which is not where a
/// chord's displaced second is drawn (<see cref="X"/>), and <see cref="StemEndY"/> is null when no stem is drawn from this
/// head (only one head of a chord owns its stem).
/// </summary>
internal readonly record struct GrandStaffTieNotehead(
    double X,
    double Y,
    double OnsetX,
    Staff Staff,
    StemDirection StemDirection,
    double? StemEndY,
    bool IsWhole = false);
