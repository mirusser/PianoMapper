namespace PianoMapper.Web.Rendering;

/// <summary>
/// A segment of a written key press with edges at the press endpoints and a pitch class from C (0) through B (11).
/// </summary>
public sealed record GrandStaffLengthBar(
    double X0,
    double X1,
    double Y,
    bool HasStart,
    bool HasEnd,
    int PitchClass,
    bool UsesAlternateFill);
