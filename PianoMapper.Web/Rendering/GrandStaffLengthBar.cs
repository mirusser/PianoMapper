using PianoMapper.Music;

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
    double ScoreEndBeats)
{
    /// <summary>
    /// The first written note that this part draws. With the next two it says when a learner's key fills the part
    /// (<see cref="GrandStaffLengthBarFills"/>). Internal, so none of the three is sent to the browser.
    /// </summary>
    internal ScoreNote? FirstNote { get; init; }

    /// <summary>How far into <see cref="FirstNote"/> the part starts: zero, unless the note began in an earlier measure.</summary>
    internal double FirstNoteOffsetBeats { get; init; }

    internal double LengthInBeats { get; init; }
}
