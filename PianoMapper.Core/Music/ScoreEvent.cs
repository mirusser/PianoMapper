namespace PianoMapper.Music;

public sealed record ScoreEvent(
    Pitch Pitch,
    double OnsetBeats,
    double DurationBeats,
    Staff Staff,
    IReadOnlyList<ScoreNote> SourceNotes)
{
    /// <summary>A staccato dot shortens it: it sounds for less than its written length, and letting it go early is right.</summary>
    public bool IsStaccato { get; init; }

    /// <summary>It is held for as long as the player likes, so holding it past its written length is right.</summary>
    public bool HasFermata { get; init; }
}
