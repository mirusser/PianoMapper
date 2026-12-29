namespace PianoMapper.Music;

public static class ScorePlayback
{
    // A conventional starting point for staccato: sound half the written value.
    private const double StaccatoSoundingFraction = 0.5;
    // Long enough to hear each grace note, and short enough for it to lead into the beat at any tempo.
    internal static readonly TimeSpan GraceNoteLength = TimeSpan.FromMilliseconds(100);
    // Of the time since the note before, so that one is still heard.
    private const double LargestGraceGroupShare = 0.5;
    private const double BeatComparisonTolerance = 1e-9;
    // A note under the pedal ends this long before its key is struck again: a MIDI piano has to get that order right.
    internal static readonly TimeSpan RestrikeGap = TimeSpan.FromMilliseconds(20);
    // Times that belong to the same beat can be a rounding apart.
    private static readonly TimeSpan TimeComparisonTolerance = TimeSpan.FromMilliseconds(1);

    /// <summary>
    /// When each note sounds and for how long, in the order they start, with the pedal as the score marks it. Grace notes
    /// sound just before their main note, so one before the first beat starts before <paramref name="anchor"/>; their
    /// <see cref="ScheduledScoreEvent.Event"/> has no source notes.
    /// </summary>
    public static IReadOnlyList<ScheduledScoreEvent> CreateSchedule(Score score, TimeSpan anchor)
    {
        IReadOnlyList<ScheduledScoreEvent> keys = ScheduleKeys(score, anchor);
        IReadOnlyList<ScorePedalSpan> pedal = ScorePedal.GetSpans(score);
        return pedal.Count == 0 ? keys : AddPedalRing(
            keys,
            [.. pedal.Select(span => anchor + MusicalTime.BeatsToDuration(span.StartBeat, score.Tempo))],
            [.. pedal.Select(span => anchor + MusicalTime.BeatsToDuration(span.EndBeat, score.Tempo))]);
    }

    // The pedal, one for both staves, holds what is let go while it is down until it comes up or the key is struck again.
    private static ScheduledScoreEvent[] AddPedalRing(
        IReadOnlyList<ScheduledScoreEvent> keys,
        TimeSpan[] pedalDownTimes,
        TimeSpan[] pedalUpTimes)
    {
        var ringing = new ScheduledScoreEvent[keys.Count];
        var laterStrikes = new Dictionary<int, (TimeSpan DueTime, TimeSpan? Next)>();
        for (int index = keys.Count - 1; index >= 0; index--)
        {
            ScheduledScoreEvent note = keys[index];
            int midiNumber = note.Event.Pitch.MidiNumber;
            // Both hands can strike one key together, which is one strike.
            TimeSpan? nextStrike = !laterStrikes.TryGetValue(midiNumber, out var later) ? null
                : later.DueTime > note.DueTime ? later.DueTime
                : later.Next;
            laterStrikes[midiNumber] = (note.DueTime, nextStrike);

            TimeSpan keyUp = note.DueTime + note.Duration;
            // The last pedal that was down before the key came up, not with it.
            int found = Array.BinarySearch(pedalDownTimes, keyUp - TimeComparisonTolerance);
            int pedalIndex = (found < 0 ? ~found : found) - 1;
            TimeSpan soundEnd = pedalIndex >= 0 && pedalUpTimes[pedalIndex] > keyUp ? pedalUpTimes[pedalIndex] : keyUp;
            if (nextStrike is { } strike && strike - RestrikeGap < soundEnd)
            {
                soundEnd = strike - RestrikeGap;
            }

            ringing[index] = soundEnd > keyUp ? note with { PedalRing = soundEnd - keyUp } : note;
        }

        return ringing;
    }

    private static IReadOnlyList<ScheduledScoreEvent> ScheduleKeys(Score score, TimeSpan anchor)
    {
        ScheduledScoreEvent[] notes = ScoreDerivation.Flatten(score)
            .Select(scoreEvent => new ScheduledScoreEvent(
                scoreEvent,
                anchor + MusicalTime.BeatsToDuration(scoreEvent.OnsetBeats, score.Tempo),
                MusicalTime.BeatsToDuration(GetSoundingBeats(scoreEvent, score.TimeSignature), score.Tempo)))
            .ToArray();
        IReadOnlyList<ScoreGraceEvent> graceNotes = ScoreDerivation.GetGraceNotes(score);
        if (graceNotes.Count == 0)
        {
            return notes;
        }

        var scheduledGraceNotes = new List<ScheduledScoreEvent>(graceNotes.Count);
        foreach (var group in graceNotes.GroupBy(grace => (grace.Note.Staff, grace.Note.Voice, grace.MainOnsetBeats)))
        {
            ScheduleGraceNotes([.. group], notes, scheduledGraceNotes, score.Tempo, anchor);
        }

        return [.. notes.Concat(scheduledGraceNotes).OrderBy(item => item.DueTime)];
    }

    // The group ends on the beat, and what it takes from the note before is that note's end. A key it strikes has to be up.
    private static void ScheduleGraceNotes(
        ScoreGraceEvent[] group,
        ScheduledScoreEvent[] notes,
        List<ScheduledScoreEvent> scheduledGraceNotes,
        Tempo tempo,
        TimeSpan anchor)
    {
        (ScoreGraceNote first, double mainOnsetBeats, int steps) = group[0];
        TimeSpan mainOnset = anchor + MusicalTime.BeatsToDuration(mainOnsetBeats, tempo);
        TimeSpan length = GraceNoteLength;
        ScheduledScoreEvent? previous = notes.LastOrDefault(note =>
            note.Event.Staff == first.Staff && note.Event.OnsetBeats < mainOnsetBeats - BeatComparisonTolerance);
        if (previous is not null)
        {
            TimeSpan longest = (mainOnset - previous.DueTime) * LargestGraceGroupShare / steps;
            length = longest < length ? longest : length;
        }

        TimeSpan start = mainOnset - (length * steps);
        var keys = group.Select(grace => grace.Note.Pitch.MidiNumber).ToHashSet();
        for (int index = 0; index < notes.Length; index++)
        {
            ScheduledScoreEvent note = notes[index];
            TimeSpan end = note.DueTime + note.Duration;
            bool leadsIntoMain = note.Event.Staff == first.Staff && note.Event.SourceNotes[^1].Voice == first.Voice && end <= mainOnset;
            if (note.DueTime < start && end > start && (leadsIntoMain || keys.Contains(note.Event.Pitch.MidiNumber)))
            {
                notes[index] = note with { Duration = start - note.DueTime };
            }
        }

        double lengthBeats = MusicalTime.DurationToBeats(length, tempo);
        scheduledGraceNotes.AddRange(group.Select(grace => new ScheduledScoreEvent(
            new ScoreEvent(
                grace.Note.Pitch,
                mainOnsetBeats - (lengthBeats * grace.StepsBeforeMain),
                lengthBeats,
                grace.Note.Staff,
                []),
            mainOnset - (length * grace.StepsBeforeMain),
            length)));
    }

    private static double GetSoundingBeats(ScoreEvent scoreEvent, TimeSignature timeSignature)
    {
        if (!scoreEvent.IsStaccato)
        {
            return scoreEvent.DurationBeats;
        }

        // A tied note must reach its continuation; shorten only its final written segment.
        ScoreNote finalNote = scoreEvent.SourceNotes[^1];
        double finalSegmentBeats = MusicalTime.GetBeats(finalNote.NoteValue, timeSignature);
        return scoreEvent.DurationBeats - (finalSegmentBeats * (1 - StaccatoSoundingFraction));
    }

    public static IReadOnlyList<ScheduledScoreEvent> GetDueEvents(
        IReadOnlyList<ScheduledScoreEvent> schedule,
        TimeSpan now,
        int startIndex) =>
        schedule.Skip(startIndex).TakeWhile(item => item.DueTime <= now).ToArray();

    public static double GetCursorBeats(TimeSpan now, TimeSpan anchor, Tempo tempo) =>
        MusicalTime.DurationToBeats(now - anchor, tempo);
}
