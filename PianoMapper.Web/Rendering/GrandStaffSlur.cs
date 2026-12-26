using PianoMapper.Rendering;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// A printed-score slur: a tapered arc from a slur-start note to its matching slur-stop note, resolved by
/// <see cref="GrandStaffSceneBuilder"/> from <see cref="PianoMapper.Music.ScoreSlur"/> pairing data. It looks like a
/// <see cref="GrandStaffTie"/>, but a slur typically spans many notes, so <c>drawSlur</c> in canvas.js gives it an arc and
/// tips of its own.
/// </summary>
public sealed record GrandStaffSlur(
    double X0,
    double Y0,
    double X1,
    double Y1,
    StemDirection CurveDirection,
    GrandStaffGraceSlurEnd? StartGrace = null,
    GrandStaffGraceSlurEnd? StopGrace = null);
