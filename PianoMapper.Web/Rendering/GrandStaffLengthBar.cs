namespace PianoMapper.Web.Rendering;

/// <summary>
/// One measure's part of a written key press, its tied notes together, with edges at the press endpoints and a pitch
/// class from C (0) through B (11). <see cref="ScoreOnsetBeats"/> and <see cref="ScoreEndBeats"/> are the written beats
/// of the whole press, from its attack to its release, so every part of a held key lights up while it is playing.
/// </summary>
public sealed record GrandStaffLengthBar(
    double X0,
    double X1,
    double Y,
    bool HasStart,
    bool HasEnd,
    int PitchClass,
    bool UsesAlternateFill,
    double ScoreOnsetBeats,
    double ScoreEndBeats);
