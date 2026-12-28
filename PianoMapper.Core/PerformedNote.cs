using PianoMapper.Music;

namespace PianoMapper;

public sealed record PerformedNote
{
    public required Pitch Pitch { get; init; }

    public required TimeSpan StartTime { get; init; }

    /// <summary>The original key-down velocity, when supplied by the input source.</summary>
    public int? Velocity { get; init; }

    public TimeSpan? ReleaseTime { get; internal set; }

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
        this with { StartTime = StartTime - origin, ReleaseTime = ReleaseTime - origin };
}
