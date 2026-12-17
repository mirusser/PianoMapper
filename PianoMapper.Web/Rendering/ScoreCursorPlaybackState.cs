using PianoMapper.Music;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// The audio-clock parameters a <c>PianoCanvas</c> hands off to the JS rendering module so it
/// can animate the score-playback cursor line itself, once per animation frame, without a
/// per-tick C# scene rebuild and JS-interop round trip.
/// </summary>
public sealed record ScoreCursorPlaybackState(
    double AnchorSeconds,
    double BeatsPerMinute,
    int BeatsPerMeasure,
    IReadOnlyList<double> MeasureStartBeats,
    int FirstVisibleMeasure,
    double CompletionSeconds,
    double CursorY0,
    double CursorY1,
    int VisibleMeasureCount,
    IReadOnlyList<ScoreCursorMeasureLayout> MeasureLayouts,
    double? PausedBeats = null)
{
    /// <summary>
    /// The runs of a performance with repeats (<see cref="ScorePerformance.Segments"/>): the beats the clock gives are played
    /// beats, and everything else here is in written ones. Empty when both are the same.
    /// </summary>
    public IReadOnlyList<ScorePerformanceSegment> Segments { get; init; } = [];

    /// <summary>The bounds of the current span in wait-for-me score practice, in played beats.</summary>
    public double? PracticeStartBeats { get; init; }

    public double? PracticeEndBeats { get; init; }

    /// <summary>
    /// Whether the length bars of the notes playing fill up behind the cursor: the learner's choice of note lengths, which
    /// timed practice shows without it.
    /// </summary>
    public bool FillsLengthBars { get; init; }
}
