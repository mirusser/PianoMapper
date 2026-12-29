using PianoMapper.Music;

namespace PianoMapper;

public sealed record PerformedNote
{
    public required Pitch Pitch { get; init; }

    public required TimeSpan StartTime { get; init; }

    /// <summary>The original key-down velocity, when supplied by the input source.</summary>
    public int? Velocity { get; init; }

    /// <summary>When the key came up; null while it is down.</summary>
    public TimeSpan? ReleaseTime { get; internal set; }

    /// <summary>Whether the key came up while the sustain pedal was down, which still holds the note.</summary>
    public bool IsHeldByPedal { get; private set; }

    /// <summary>
    /// When the note stopped sounding: when its key came up or, for a note the sustain pedal held, when the pedal did or
    /// the key was struck again. Null while the key or the pedal holds it.
    /// </summary>
    public TimeSpan? SoundEndTime => IsHeldByPedal ? null : PedalSoundEndTime ?? ReleaseTime;

    private TimeSpan? PedalSoundEndTime { get; set; }

    /// <summary>
    /// A note that has already ended, such as one of a scheduled score's, made without a <see cref="NoteTimeline"/> to
    /// complete it in.
    /// </summary>
    public static PerformedNote Completed(Pitch pitch, TimeSpan startTime, TimeSpan releaseTime) =>
        new()
        {
            Pitch = pitch,
            StartTime = startTime,
            ReleaseTime = releaseTime,
        };

    /// <summary>The same note on a clock that reads zero at <paramref name="origin"/>.</summary>
    public PerformedNote RelativeTo(TimeSpan origin) =>
        this with
        {
            StartTime = StartTime - origin,
            ReleaseTime = ReleaseTime - origin,
            PedalSoundEndTime = PedalSoundEndTime - origin,
        };

    internal void HoldByPedal() => IsHeldByPedal = true;

    internal void EndPedalSound(TimeSpan endTime)
    {
        IsHeldByPedal = false;
        PedalSoundEndTime = endTime;
    }
}
