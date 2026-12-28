using PianoMapper.Music;
using PianoMapper.Rendering;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// The time axis of the free-play staff: zero until the learner's first key, then the time since that key. The audio clock
/// itself cannot be that axis, because it runs from the moment audio is enabled: the red line would set off before anything
/// is played, and the first note would stand wherever the line had got to by then.
/// </summary>
internal sealed class FreePlayClock
{
    /// <summary>The audio-clock time of the first key, or null while the red line waits for it.</summary>
    internal TimeSpan? StartTime { get; private set; }

    /// <summary>
    /// Starts the clock at the first key. The keys of one chord can reach the page slightly out of order, so an earlier key
    /// moves the start back to it.
    /// </summary>
    internal void KeyPressed(TimeSpan eventTime)
    {
        if (StartTime is not { } startTime || eventTime < startTime)
        {
            StartTime = eventTime;
        }
    }

    /// <summary>Puts the red line back at the start of the staff, where it waits for the next key.</summary>
    internal void Reset() => StartTime = null;

    internal TimeSpan GetStaffTime(TimeSpan audioTime) =>
        StartTime is { } startTime && audioTime > startTime ? audioTime - startTime : TimeSpan.Zero;

    /// <summary>The start of the earliest page still displayed by either row, on the audio clock.</summary>
    internal TimeSpan? GetVisibleStartTime(TimeSpan audioTime, TimeSignature timeSignature, Tempo tempo)
    {
        if (StartTime is not { } startTime)
        {
            return null;
        }

        int firstVisibleMeasure = GrandStaffLayout.GetLiveFirstVisibleMeasure(GetStaffTime(audioTime), timeSignature, tempo);
        int earliestMeasure = Math.Max(0, firstVisibleMeasure - GrandStaffLayout.DefaultVisibleMeasureCount);
        return startTime + MusicalTime.BeatsToDuration((double)earliestMeasure * timeSignature.Numerator, tempo);
    }

    /// <summary>
    /// The notes played since the first key, on the staff's own time axis. The timeline also holds notes from before it,
    /// such as those of an exercise that has just ended. Notes ending before an optional visible start need no layout.
    /// </summary>
    internal IReadOnlyList<PerformedNote> PlaceOnStaff(IReadOnlyList<PerformedNote> notes, TimeSpan? visibleStartTime = null) =>
        StartTime is { } startTime
            ? [.. notes.Where(note => note.StartTime >= startTime &&
                (visibleStartTime is null || note.ReleaseTime is null || note.ReleaseTime >= visibleStartTime))
                .Select(note => note.RelativeTo(startTime))]
            : [];
}
