using PianoMapper.Music;

namespace PianoMapper;

/// <summary>
/// Tracks note start, release, and pitch metadata independently of platform audio and rendering.
/// </summary>
public sealed class NoteTimeline
{
    // Keeps finished notes around long enough for a piano-roll's rolling window
    // to fully scroll them off before they're pruned.
    internal const double RetentionSeconds = 15.0;

    private readonly TimeProvider timeProvider;
    private readonly Func<TimeSpan, TimeSpan?>? getAdditionalRetentionStart;
    private readonly long startTimestamp;
    private readonly List<PerformedNote> notes = [];
    private readonly HashSet<PerformedNote> noteIdentities = new(ReferenceEqualityComparer.Instance);
    private readonly Lock notesLock = new();
    private TimeSpan? earliestReleaseTime;
    private IReadOnlyList<PerformedNote>? snapshot;

    public NoteTimeline() : this(TimeProvider.System)
    {
    }

    public NoteTimeline(TimeProvider timeProvider) : this(timeProvider, null)
    {
    }

    /// <param name="timeProvider">Clock for calls without explicit timestamps.</param>
    /// <param name="getAdditionalRetentionStart">
    /// Optional earliest time still needed by a consumer, such as the first visible staff measure.
    /// This can extend the default rolling retention window.
    /// </param>
    public NoteTimeline(TimeProvider timeProvider, Func<TimeSpan, TimeSpan?>? getAdditionalRetentionStart)
    {
        this.timeProvider = timeProvider;
        this.getAdditionalRetentionStart = getAdditionalRetentionStart;
        startTimestamp = timeProvider.GetTimestamp();
    }

    public TimeSpan Now => timeProvider.GetElapsedTime(startTimestamp);

    public PerformedNote Start(Pitch pitch) => Start(pitch, Now);

    public PerformedNote Start(Pitch pitch, TimeSpan startTime) => Start(pitch, startTime, null);

    public PerformedNote Start(Pitch pitch, TimeSpan startTime, int? velocity)
    {
        var note = new PerformedNote
        {
            Pitch = pitch,
            StartTime = startTime,
            Velocity = velocity,
        };

        lock (notesLock)
        {
            notes.Add(note);
            noteIdentities.Add(note);
            snapshot = null;
            PruneExpiredLocked(startTime);
        }

        return note;
    }

    /// <summary>
    /// Records that the note's key came up. With <paramref name="isHeldByPedal"/> the note sounds on until
    /// <see cref="EndPedalSound"/>.
    /// </summary>
    public void Complete(PerformedNote note, TimeSpan releaseTime, bool isHeldByPedal = false)
    {
        lock (notesLock)
        {
            if (noteIdentities.Contains(note))
            {
                note.ReleaseTime = releaseTime;
                if (isHeldByPedal)
                {
                    note.HoldByPedal();
                }

                if (earliestReleaseTime is null || releaseTime < earliestReleaseTime)
                {
                    earliestReleaseTime = releaseTime;
                }

                snapshot = null;
            }
        }
    }

    /// <summary>
    /// Ends the sound of a note that the sustain pedal held, also one pruned meanwhile, as a practice run still grades it.
    /// The snapshot stays: it is about the keys.
    /// </summary>
    public void EndPedalSound(PerformedNote note, TimeSpan endTime)
    {
        lock (notesLock)
        {
            note.EndPedalSound(endTime);
        }
    }

    public IReadOnlyList<PerformedNote> Snapshot() => Snapshot(Now);

    /// <summary>
    /// Returns the notes in arrival order, reusing the collection until a start, release, removal or prune changes it.
    /// Individual notes retain their identity and receive their release time through <see cref="Complete"/>.
    /// </summary>
    public IReadOnlyList<PerformedNote> Snapshot(TimeSpan currentTime)
    {
        lock (notesLock)
        {
            PruneExpiredLocked(currentTime);
            return snapshot ??= Array.AsReadOnly(notes.ToArray());
        }
    }

    public void Prune() => Prune(Now);

    public void Prune(TimeSpan currentTime)
    {
        lock (notesLock)
        {
            PruneExpiredLocked(currentTime);
        }
    }

    public void Remove(IReadOnlyCollection<PerformedNote> notesToRemove)
    {
        if (notesToRemove.Count == 0)
        {
            return;
        }

        lock (notesLock)
        {
            var identities = new HashSet<PerformedNote>(notesToRemove, ReferenceEqualityComparer.Instance);
            if (notes.RemoveAll(identities.Contains) > 0)
            {
                noteIdentities.ExceptWith(identities);
                snapshot = null;
            }
        }
    }

    private void PruneExpiredLocked(TimeSpan currentTime)
    {
        if (earliestReleaseTime is null)
        {
            return;
        }

        TimeSpan cutoff = currentTime - TimeSpan.FromSeconds(RetentionSeconds);
        if (getAdditionalRetentionStart?.Invoke(currentTime) is { } additionalStart && additionalStart < cutoff)
        {
            cutoff = additionalStart;
        }

        if (earliestReleaseTime >= cutoff)
        {
            return;
        }

        earliestReleaseTime = null;
        if (notes.RemoveAll(note =>
            {
                if (note.ReleaseTime is not { } releaseTime)
                {
                    return false;
                }

                if (releaseTime < cutoff)
                {
                    noteIdentities.Remove(note);
                    return true;
                }

                if (earliestReleaseTime is null || releaseTime < earliestReleaseTime)
                {
                    earliestReleaseTime = releaseTime;
                }

                return false;
            }) > 0)
        {
            snapshot = null;
        }
    }
}
