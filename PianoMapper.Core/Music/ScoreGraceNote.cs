namespace PianoMapper.Music;

/// <summary>
/// A small note printed before a main note, and played just before it. It takes no time of its measure and is optional in
/// practice: it is not one of the measure's <see cref="ScoreMeasure.Notes"/>, which are counted and graded.
/// </summary>
/// <param name="NoteValue">What it is written as, which gives its flags or beams.</param>
/// <param name="BeatOffset">Its main note's onset, or the measure's length when it stands before the closing barline.</param>
/// <param name="HasSlash">Whether a stroke runs through its stem.</param>
/// <param name="IsChordContinuation">Whether it shares the stem of the grace note before it.</param>
public sealed record ScoreGraceNote(
    Pitch Pitch,
    NoteValue NoteValue,
    double BeatOffset,
    Staff Staff,
    bool HasSlash = false,
    bool IsChordContinuation = false,
    ScoreStemDirection? StemDirection = null,
    ScoreAccidental? Accidental = null,
    ScoreSlur? Slur = null,
    int SoundingOctavesAboveNotated = 0)
{
    /// <summary>The beam levels between it and the grace notes beside it.</summary>
    public IReadOnlyList<ScoreBeam> Beams { get; init; } = [];

    /// <inheritdoc cref="ScoreNote.Voice"/>
    public string? Voice { get; init; }
}
