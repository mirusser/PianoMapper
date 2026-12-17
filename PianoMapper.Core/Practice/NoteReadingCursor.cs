using PianoMapper.Music;

namespace PianoMapper.Practice;

/// <summary>A span of played beats that starts with a correct attack and stops at the next prompt or the last note's end.</summary>
public readonly record struct NoteReadingCursor(double StartBeats, double EndBeats, TimeSpan? StartedAt)
{
    public double GetBeats(TimeSpan currentTime, Tempo tempo) => StartedAt is { } start
        ? Math.Clamp(StartBeats + MusicalTime.DurationToBeats(currentTime - start, tempo), StartBeats, EndBeats)
        : StartBeats;
}
