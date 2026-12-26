namespace PianoMapper.Music;

/// <summary>The strokes of a tremolo on a note's stem, or between it and the other note of its pair.</summary>
/// <param name="Marks">How many strokes, 1 to 8.</param>
public sealed record ScoreTremolo(int Marks, ScoreTremoloKind Kind);
