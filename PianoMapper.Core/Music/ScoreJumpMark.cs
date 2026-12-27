namespace PianoMapper.Music;

/// <summary>One mark of a score's jumps, and the barline it acts on.</summary>
/// <param name="Directions">The directions it was read from; none for a sign that is printed on a barline.</param>
/// <param name="Boundary">The index of the measure that starts at that barline; the measure count at the score's end.</param>
/// <param name="EndsMeasure">Whether it belongs to the measure before that barline ("Fine"), not to the one after it.</param>
internal sealed record ScoreJumpMark(IReadOnlyList<ScoreDirection> Directions, int Boundary, bool EndsMeasure);
