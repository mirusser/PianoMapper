namespace PianoMapper.Web.Rendering;

/// <summary>
/// A playing measure changes on every key event, but its released presses normally keep their
/// geometry. Cache by input identity so neither a rapid run nor two sources sharing a pitch lose a head.
/// </summary>
internal sealed class LiveGrandStaffHeadCache(TimeSpan measureEnd)
{
    private readonly Dictionary<PerformedNote, Entry> entries = new(ReferenceEqualityComparer.Instance);

    internal bool TryGetRaw(PerformedNote note, TimeSpan audioTime, int clockPhase, int inputIndex, out GrandStaffLiveHead? head)
    {
        var (release, phase) = Stamp(note, audioTime, clockPhase);
        if (entries.TryGetValue(note, out Entry? entry) && entry.Release == release && entry.ClockPhase == phase)
        {
            head = entry.Raw is { } raw ? raw with { InputIndex = inputIndex } : null;
            return true;
        }
        head = null;
        return false;
    }

    internal void RememberRaw(PerformedNote note, TimeSpan audioTime, int clockPhase, GrandStaffLiveHead? head)
    {
        var (release, phase) = Stamp(note, audioTime, clockPhase);
        entries[note] = new Entry(release, phase, head);
    }

    internal bool TryGetEngraved(GrandStaffLiveHead head, bool isNamed, out LiveGrandStaffEngravedHead? engraved)
    {
        if (entries.TryGetValue(head.Note, out Entry? entry) && entry.Placed is { } placed && entry.Engraved is not null &&
            entry.IsNamed == isNamed && placed.X == head.X && placed.ColumnX == head.ColumnX &&
            placed.IsActive == head.IsActive && placed.NoteValue == head.NoteValue &&
            placed.StemDirection == head.StemDirection && placed.StemEndY == head.StemEndY && placed.FlagCount == head.FlagCount &&
            placed.Segment.HasIncomingTie == head.Segment.HasIncomingTie &&
            (head.IsActive || placed.Segment.EndBeat == head.Segment.EndBeat))
        {
            engraved = entry.Engraved;
            return true;
        }
        engraved = null;
        return false;
    }

    internal void RememberEngraved(GrandStaffLiveHead head, bool isNamed, LiveGrandStaffEngravedHead engraved)
    {
        Entry entry = entries[head.Note];
        entry.Placed = head;
        entry.IsNamed = isNamed;
        entry.Engraved = engraved;
    }

    private (TimeSpan? Release, int ClockPhase) Stamp(PerformedNote note, TimeSpan audioTime, int clockPhase)
    {
        TimeSpan? release = (note.ReleaseTime ?? audioTime) > measureEnd ? TimeSpan.MaxValue : note.ReleaseTime;
        return (release, release is null ? clockPhase : 0);
    }

    private sealed class Entry(TimeSpan? release, int clockPhase, GrandStaffLiveHead? raw)
    {
        internal TimeSpan? Release { get; } = release;
        internal int ClockPhase { get; } = clockPhase;
        internal GrandStaffLiveHead? Raw { get; } = raw;
        internal GrandStaffLiveHead? Placed { get; set; }
        internal bool IsNamed { get; set; }
        internal LiveGrandStaffEngravedHead? Engraved { get; set; }
    }
}
