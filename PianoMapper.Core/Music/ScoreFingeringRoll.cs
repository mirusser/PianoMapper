namespace PianoMapper.Music;

/// <summary>A chord whose fingering requires rolling from its lowest pitch to its highest under the sustain pedal.</summary>
public sealed record ScoreFingeringRoll(Staff Hand, ScoreFingeringNoteAddress Address);
