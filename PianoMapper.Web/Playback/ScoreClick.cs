using PianoMapper.Web.Audio;

namespace PianoMapper.Web.Playback;

/// <summary>
/// The click that plays along with a score. The audio engine starts it together with the score's first notes: started after
/// them, its first beat is over before it sounds.
/// </summary>
internal sealed record ScoreClick(
    TimeSpan BeatDuration,
    int BeatsPerMeasure,
    IReadOnlyList<int> GroupStartBeatIndices,
    double Volume,
    MetronomeTimbre Timbre)
{
    /// <summary>Where in the score it starts to play; the beats are counted from the score's beginning.</summary>
    internal TimeSpan ScorePosition { get; init; }
}
