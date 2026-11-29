namespace PianoMapper.Music;

/// <summary>
/// Where a run (measures played one after the other as written) starts, in played and in written beats. Inside the run the
/// two differ by a constant.
/// </summary>
public sealed record ScorePerformanceSegment(double PlayedStartBeat, double WrittenStartBeat);
