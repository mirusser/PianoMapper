namespace PianoMapper.Music;

/// <param name="Duration">How long the note's key is down.</param>
public sealed record ScheduledScoreEvent(
    ScoreEvent Event,
    TimeSpan DueTime,
    TimeSpan Duration)
{
    /// <summary>How long the sustain pedal keeps the note sounding after its key has come up.</summary>
    public TimeSpan PedalRing { get; init; }

    /// <summary>How long the note is heard.</summary>
    public TimeSpan SoundingDuration => Duration + PedalRing;
}
