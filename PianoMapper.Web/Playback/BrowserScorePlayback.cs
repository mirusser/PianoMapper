using PianoMapper.Music;

namespace PianoMapper.Web.Playback;

internal sealed class BrowserScorePlayback(IBrowserScoreAudio audio)
{
    // Time for the first notes to reach the audio thread, which took up to 13 ms in Firefox right after a long score was
    // loaded. All of it is heard as delay after pressing Play.
    private static readonly TimeSpan SchedulingLead = TimeSpan.FromMilliseconds(30);
    private TimeSpan? anchor;
    private TimeSpan? pausedPosition;
    private TimeSpan completionTime;
    private Tempo? tempo;
    private IReadOnlyList<PerformedNote> scheduledNotes = [];

    /// <summary>True from a score's start until it ends or is stopped, including while it is paused.</summary>
    internal bool IsActive { get; private set; }

    internal bool IsPaused => pausedPosition.HasValue;

    /// <summary>
    /// Schedules the score, and the click if there is one, from an anchor the audio engine picks when it takes the notes
    /// over, and returns that anchor. Picking it here instead would leave the first notes past by the time they arrive,
    /// because building and passing a long score's events takes longer than the lead.
    /// </summary>
    internal ValueTask<TimeSpan> StartAsync(Score score, CancellationToken cancellationToken = default) =>
        StartAsync(score, null, null, cancellationToken);

    internal ValueTask<TimeSpan> StartAsync(
        Score score,
        Staff? staff,
        ScoreClick? click = null,
        CancellationToken cancellationToken = default) =>
        PlayFromAsync(score, TimeSpan.Zero, staff, click, cancellationToken);

    /// <summary>
    /// Plays a paused score on from where it paused, and returns the audio-clock time of its first beat, which lies
    /// before the clock by the score time already played. A note whose key was down at the pause is struck again for
    /// what is left of it, but not one that only the pedal held.
    /// </summary>
    internal ValueTask<TimeSpan> ResumeAsync(Score score, CancellationToken cancellationToken = default) =>
        ResumeAsync(score, null, null, cancellationToken);

    internal ValueTask<TimeSpan> ResumeAsync(
        Score score,
        Staff? staff,
        ScoreClick? click = null,
        CancellationToken cancellationToken = default) =>
        PlayFromAsync(score, pausedPosition ?? TimeSpan.Zero, staff, click, cancellationToken);

    /// <summary>Stops the sound and holds the score at <paramref name="currentAudioTime"/> until it is resumed.</summary>
    internal async ValueTask PauseAsync(TimeSpan currentAudioTime, CancellationToken cancellationToken = default)
    {
        if (!IsActive || IsPaused || anchor is not { } scoreStart)
        {
            return;
        }

        await audio.StopScoreAsync(cancellationToken);
        TimeSpan playedUntil = currentAudioTime < completionTime ? currentAudioTime : completionTime;
        pausedPosition = playedUntil > scoreStart ? playedUntil - scoreStart : TimeSpan.Zero;
        scheduledNotes = [];
    }

    private async ValueTask<TimeSpan> PlayFromAsync(
        Score score,
        TimeSpan position,
        Staff? staff,
        ScoreClick? click,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(score);
        await audio.StopScoreAsync(cancellationToken);
        var schedule = ScorePlayback.CreateSchedule(score, TimeSpan.Zero);
        // From the start of the score, grace notes before its first beat sound ahead of it.
        bool isFromTheStart = position == TimeSpan.Zero;
        var remainingEvents = schedule
            .Where(scheduledEvent => (staff is null || scheduledEvent.Event.Staff == staff) &&
                (isFromTheStart || scheduledEvent.DueTime >= position ||
                    scheduledEvent.DueTime + scheduledEvent.Duration > position))
            .ToArray();
        var audioEvents = remainingEvents.Select((scheduledEvent, index) =>
            {
                TimeSpan start = isFromTheStart || scheduledEvent.DueTime > position ? scheduledEvent.DueTime : position;
                return new BrowserScoreAudioEvent(
                    $"score-{index}",
                    scheduledEvent.Event.Pitch.Frequency,
                    start - position,
                    scheduledEvent.DueTime + scheduledEvent.SoundingDuration - start);
            })
            .ToArray();
        TimeSpan scoreDuration = schedule.Count == 0
            ? TimeSpan.Zero
            : schedule.Max(scheduledEvent => scheduledEvent.DueTime +
                MusicalTime.BeatsToDuration(scheduledEvent.Event.DurationBeats, score.Tempo));
        bool hasMoreToPlay = position < scoreDuration;
        ScoreClick? clickFromPosition = hasMoreToPlay && click is not null ? click with { ScorePosition = position } : null;
        TimeSpan timeAheadOfTheFirstBeat = audioEvents is [{ StartTime: var firstStart }, ..] && firstStart < TimeSpan.Zero
            ? -firstStart
            : TimeSpan.Zero;
        TimeSpan firstEventTime = await audio.ScheduleScoreAheadAsync(
            audioEvents,
            SchedulingLead + timeAheadOfTheFirstBeat,
            clickFromPosition,
            cancellationToken);
        TimeSpan scoreStart = firstEventTime - position;
        anchor = scoreStart;
        pausedPosition = null;
        tempo = score.Tempo;
        // The keys on the on-screen piano, which come up while the pedal holds the sound.
        scheduledNotes = remainingEvents.Select((scheduledEvent, index) => PerformedNote.Completed(
            scheduledEvent.Event.Pitch,
            firstEventTime + audioEvents[index].StartTime,
            scoreStart + scheduledEvent.DueTime + scheduledEvent.Duration)).ToArray();
        completionTime = scoreStart + scoreDuration;
        IsActive = hasMoreToPlay;
        return scoreStart;
    }

    internal double? GetCursorBeats(TimeSpan currentAudioTime)
    {
        if (GetPausedBeats() is { } pausedBeats)
        {
            return pausedBeats;
        }

        if (!anchor.HasValue || !tempo.HasValue)
        {
            return null;
        }

        if (currentAudioTime >= completionTime)
        {
            IsActive = false;
        }

        return Math.Max(0, ScorePlayback.GetCursorBeats(currentAudioTime, anchor.Value, tempo.Value));
    }

    internal IReadOnlyList<PerformedNote> GetStartedNotes(TimeSpan currentAudioTime) =>
        scheduledNotes.Where(note => note.StartTime <= currentAudioTime).ToArray();

    /// <summary>
    /// Exposes the audio-clock anchor, tempo, and completion time needed to animate the
    /// playback cursor entirely client-side (JS), instead of recomputing its position in C#
    /// on every tick.
    /// </summary>
    internal ScoreCursorAnchor? GetCursorAnchor() =>
        anchor.HasValue && tempo.HasValue
            ? new ScoreCursorAnchor(
                anchor.Value.TotalSeconds,
                tempo.Value.BeatsPerMinute,
                completionTime.TotalSeconds,
                GetPausedBeats())
            : null;

    private double? GetPausedBeats() =>
        pausedPosition is { } position && tempo is { } scoreTempo
            ? ScorePlayback.GetCursorBeats(position, TimeSpan.Zero, scoreTempo)
            : null;

    internal async ValueTask StopAsync(CancellationToken cancellationToken = default)
    {
        await audio.StopScoreAsync(cancellationToken);
        anchor = null;
        tempo = null;
        completionTime = default;
        scheduledNotes = [];
        pausedPosition = null;
        IsActive = false;
    }
}
