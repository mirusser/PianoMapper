namespace PianoMapper.Music;

public sealed record Score(
    string Title,
    TimeSignature TimeSignature,
    Tempo Tempo,
    int KeyFifths,
    IReadOnlyList<ScoreMeasure> Measures)
{
    /// <summary>
    /// Whether every note is drawn on its own <see cref="ScoreNote.Staff"/>. Otherwise a score for both hands is drawn by
    /// pitch, because an imported score's staff says which hand plays a note, not always where it reads best.
    /// </summary>
    public bool KeepsWrittenStaves { get; init; }

    /// <summary>The sign the score's opening meter is printed as, or null for numbers.</summary>
    public ScoreTimeSymbol? TimeSymbol { get; init; }

    /// <summary>The number of the work as its file gives it, e.g. "Op. 100 No. 2", or null when the file has none.</summary>
    public string? WorkNumber { get; init; }
}
