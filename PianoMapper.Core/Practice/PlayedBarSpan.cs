using PianoMapper.Music;

namespace PianoMapper.Practice;

/// <summary>
/// The part of one played bar inside one written measure: a key the learner pressed in timed practice, on that measure's own
/// beats (0 is its first beat).
/// </summary>
/// <param name="HasStart">The key was pressed here; false when the bar comes from an earlier measure or the count-in.</param>
/// <param name="HasEnd">The key was released here.</param>
/// <param name="IsHeld">The key is still down: the bar grows with the clock and <paramref name="EndBeat"/> is the end of the
/// measure, the furthest it can grow before the next part starts.</param>
/// <param name="WrittenNote">The written note the key was graded against (a wrong key's too), for the place of its head on
/// the staff; null for a grace note's key and an extra one.</param>
public sealed record PlayedBarSpan(
    Pitch Pitch,
    int WrittenMeasureIndex,
    double StartBeat,
    double EndBeat,
    bool HasStart,
    bool HasEnd,
    bool IsHeld,
    ScoreNote? WrittenNote)
{
    /// <summary>The grace note the key was played for, or null for any other key.</summary>
    public ScoreGraceNote? GraceNote { get; init; }
}
