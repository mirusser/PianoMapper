using PianoMapper.Music;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// An octave-shift line drawn over a staff of a row: its notes sound <paramref name="SoundingOctavesAboveNotated"/> octaves
/// from where they are written, from the first one's onset to the end of the last, in written beats of the score.
/// </summary>
internal sealed record GrandStaffOctaveShift(Staff Staff, int SoundingOctavesAboveNotated, double StartBeat, double EndBeat);
