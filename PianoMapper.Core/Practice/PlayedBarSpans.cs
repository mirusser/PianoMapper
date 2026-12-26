using PianoMapper.Music;

namespace PianoMapper.Practice;

/// <summary>
/// Puts the keys pressed in a timed practice run on the written measures, where the learner can hold them against the notes:
/// each key becomes a played bar from its press to its release on the time axis, split at every barline it crosses.
/// </summary>
public static class PlayedBarSpans
{
    private const double BeatComparisonTolerance = 1e-9;

    /// <param name="performance">The run's performance; its played score is the one practised.</param>
    /// <param name="practiceAnchor">The audio-clock instant of the run's first beat.</param>
    /// <param name="currentTime">The audio-clock instant now: keys pressed later are left out, and it sets the measure a
    /// held key's bar grows in and the pass a repeated measure shows.</param>
    /// <param name="result">The run's grading, which pairs keys with the written notes they were played for.</param>
    public static IReadOnlyList<PlayedBarSpan> Create(
        ScorePerformance performance,
        Tempo tempo,
        TimeSpan practiceAnchor,
        TimeSpan currentTime,
        IReadOnlyList<PerformedNote> performedNotes,
        GradingResult? result)
    {
        ArgumentNullException.ThrowIfNull(performance);
        ArgumentNullException.ThrowIfNull(performedNotes);

        IReadOnlyList<double> measureStarts = performance.PlayedMeasureStartBeats;
        // A measure played more than once shows one pass, the one its verdict colors show while the run goes on.
        int[] shownPlayedMeasures = PerformanceMarkMapper.GetShownPlayedMeasures(
            performance, Math.Max(0, ToBeats(currentTime - practiceAnchor, tempo)));
        Dictionary<PerformedNote, ScoreEvent> matches = GetMatches(result);
        var graceNotes = new Dictionary<PerformedNote, ScoreGraceNote>(ReferenceEqualityComparer.Instance);
        foreach (GradedGraceNote graded in result?.GraceNotes ?? [])
        {
            graceNotes.TryAdd(graded.Performed, graded.Note);
        }

        var spans = new List<PlayedBarSpan>();
        foreach (PerformedNote note in performedNotes)
        {
            if (note.StartTime > currentTime)
            {
                continue;
            }

            double startBeat = ToBeats(note.StartTime - practiceAnchor, tempo);
            double endBeat = ToBeats((note.ReleaseTime ?? currentTime) - practiceAnchor, tempo);
            ScoreEvent? match = matches.GetValueOrDefault(note);
            for (int playedMeasure = FindMeasure(measureStarts, startBeat);
                playedMeasure + 1 < measureStarts.Count && measureStarts[playedMeasure] < endBeat;
                playedMeasure++)
            {
                double measureStart = measureStarts[playedMeasure];
                double measureEnd = measureStarts[playedMeasure + 1];
                double partStart = Math.Max(startBeat, measureStart);
                double partEnd = Math.Min(endBeat, measureEnd);
                bool reachesEnd = endBeat - partEnd <= BeatComparisonTolerance;
                // A held key's last part grows from the clock up to its barline, so it stays the same until then.
                bool isHeld = reachesEnd && note.ReleaseTime is null;
                int writtenMeasure = performance.WrittenMeasures[playedMeasure];
                if ((partEnd - partStart <= BeatComparisonTolerance && !isHeld) ||
                    shownPlayedMeasures[writtenMeasure] != playedMeasure)
                {
                    continue;
                }

                spans.Add(new PlayedBarSpan(
                    note.Pitch,
                    writtenMeasure,
                    partStart - measureStart,
                    (isHeld ? measureEnd : partEnd) - measureStart,
                    HasStart: partStart - startBeat <= BeatComparisonTolerance,
                    HasEnd: reachesEnd && !isHeld,
                    isHeld,
                    GetWrittenNote(performance, match, playedMeasure))
                {
                    GraceNote = graceNotes.GetValueOrDefault(note),
                });
            }
        }

        return spans;
    }

    private static Dictionary<PerformedNote, ScoreEvent> GetMatches(GradingResult? result)
    {
        // A performed note is a record whose release changes, so it is known by reference.
        var matches = new Dictionary<PerformedNote, ScoreEvent>(ReferenceEqualityComparer.Instance);
        foreach (GradedEvent gradedEvent in result?.Events ?? [])
        {
            if (gradedEvent is { Expected: { } expected, Performed: { } performed })
            {
                matches.TryAdd(performed, expected);
            }
        }

        return matches;
    }

    // The written note a part stands for: the tied note of its own measure, or else the note the key was pressed for.
    private static ScoreNote? GetWrittenNote(ScorePerformance performance, ScoreEvent? match, int playedMeasure)
    {
        if (match is null)
        {
            return null;
        }

        ScoreNote playedNote = match.SourceNotes.FirstOrDefault(note => note.MeasureIndex == playedMeasure) ??
            match.SourceNotes[0];
        return performance.GetWrittenNotes(playedNote).FirstOrDefault();
    }

    // The last measure starting at or before the beat (the list ends with the end of the last measure), found by halving, as
    // every key of the run looks its measure up on each rebuild.
    private static int FindMeasure(IReadOnlyList<double> measureStarts, double beat)
    {
        int low = 0;
        int high = measureStarts.Count - 2;
        while (low < high)
        {
            int middle = low + ((high - low + 1) / 2);
            if (measureStarts[middle] <= beat)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    private static double ToBeats(TimeSpan duration, Tempo tempo) => MusicalTime.DurationToBeats(duration, tempo);
}
