namespace PianoMapper.Scores;

/// <summary>An import's place in the line for the recognizers.</summary>
/// <param name="Ahead">How many have their turn first. Null when the import isn't waiting: it runs, or it is over.</param>
public sealed record ImportLinePosition(int? Ahead);
