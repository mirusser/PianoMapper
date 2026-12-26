namespace PianoMapper.Music;

/// <param name="KeyFifths">
/// The key signature (sharps positive, flats negative) that takes effect at this measure, or null while the key stays
/// what the measure before had. <see cref="Score.KeyFifths"/> is the key the score opens with.
/// </param>
/// <param name="LengthInBeats">
/// The actual measure length in the opening time-signature's beats, or null when it equals the opening meter.
/// This includes pickups and measures in different written meters.
/// </param>
/// <param name="LeftBarline">What the barline that opens this measure carries, or null for a plain one.</param>
/// <param name="RightBarline">What the barline that closes this measure carries, or null for a plain one.</param>
/// <param name="Directions">The measure's dynamics, words, pedal and tempo marks and chord symbols, or null for none.</param>
/// <param name="TimeSignature">The written meter change at this measure's start, or null to keep the preceding meter.</param>
public sealed record ScoreMeasure(
    IReadOnlyList<ScoreNote> Notes,
    IReadOnlyList<ScoreRest> Rests,
    int? KeyFifths = null,
    ScoreBarline? LeftBarline = null,
    ScoreBarline? RightBarline = null,
    IReadOnlyList<ScoreDirection>? Directions = null,
    double? LengthInBeats = null,
    TimeSignature? TimeSignature = null)
{
    /// <summary>The sign this measure's own <see cref="TimeSignature"/> is printed as, or null for numbers.</summary>
    public ScoreTimeSymbol? TimeSymbol { get; init; }

    /// <summary>The measure's grace notes in the order they are written.</summary>
    public IReadOnlyList<ScoreGraceNote> GraceNotes { get; init; } = [];
}
