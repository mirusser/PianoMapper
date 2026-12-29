namespace PianoMapper.Music;

/// <summary>A stretch of a score that the sustain pedal is down for, in beats from the score's start.</summary>
internal readonly record struct ScorePedalSpan(double StartBeat, double EndBeat);
