namespace PianoMapper.Music;

public static class ScorePlayback
{
    // A conventional starting point for staccato: sound half the written value.
    private const double StaccatoSoundingFraction = 0.5;

    public static IReadOnlyList<ScheduledScoreEvent> CreateSchedule(Score score, TimeSpan anchor)
    {
        var staccatoNotes = GetStaccatoNotes(score);
        return ScoreDerivation.Flatten(score)
            .Select(scoreEvent => new ScheduledScoreEvent(
                scoreEvent,
                anchor + MusicalTime.BeatsToDuration(scoreEvent.OnsetBeats, score.Tempo),
                MusicalTime.BeatsToDuration(GetSoundingBeats(scoreEvent, score.TimeSignature, staccatoNotes), score.Tempo)))
            .ToArray();
    }

    private static double GetSoundingBeats(
        ScoreEvent scoreEvent,
        TimeSignature timeSignature,
        HashSet<ScoreNote> staccatoNotes)
    {
        if (!scoreEvent.SourceNotes.Any(staccatoNotes.Contains))
        {
            return scoreEvent.DurationBeats;
        }

        // A tied note must reach its continuation; shorten only its final written segment.
        ScoreNote finalNote = scoreEvent.SourceNotes[^1];
        double finalSegmentBeats = MusicalTime.GetBeats(finalNote.NoteValue, timeSignature);
        return scoreEvent.DurationBeats - (finalSegmentBeats * (1 - StaccatoSoundingFraction));
    }

    private static HashSet<ScoreNote> GetStaccatoNotes(Score score)
    {
        var result = new HashSet<ScoreNote>(ReferenceEqualityComparer.Instance);
        foreach (ScoreMeasure measure in score.Measures)
        {
            for (int first = 0; first < measure.Notes.Count;)
            {
                int end = first + 1;
                while (end < measure.Notes.Count && measure.Notes[end].IsChordContinuation)
                {
                    end++;
                }

                bool isStaccato = false;
                for (int index = first; index < end; index++)
                {
                    isStaccato |= measure.Notes[index].Articulation?.HasFlag(ScoreArticulation.Staccato) == true;
                }

                if (isStaccato)
                {
                    for (int index = first; index < end; index++)
                    {
                        result.Add(measure.Notes[index]);
                    }
                }

                first = end;
            }
        }

        return result;
    }

    public static IReadOnlyList<ScheduledScoreEvent> GetDueEvents(
        IReadOnlyList<ScheduledScoreEvent> schedule,
        TimeSpan now,
        int startIndex) =>
        schedule.Skip(startIndex).TakeWhile(item => item.DueTime <= now).ToArray();

    public static double GetCursorBeats(TimeSpan now, TimeSpan anchor, Tempo tempo) =>
        MusicalTime.DurationToBeats(now - anchor, tempo);
}
