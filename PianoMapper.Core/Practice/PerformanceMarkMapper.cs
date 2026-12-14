using PianoMapper.Music;

namespace PianoMapper.Practice;

/// <summary>
/// Puts what was graded on a performance back on the written notes on screen, where a measure that is played more than once
/// can show only one of its passes. Results are keyed by reference; a linear performance's input is returned as it is.
/// </summary>
public static class PerformanceMarkMapper
{
    /// <summary>The verdicts to show.</summary>
    /// <param name="playedBeats">
    /// Where the run is: a measure of the current run then shows only this pass, any other its latest pass before it. Null once
    /// it has finished: a note then shows the last mistake of any pass, so that none disappears, or is correct when all were.
    /// </param>
    public static IReadOnlyDictionary<ScoreNote, Verdict> MapVerdicts(
        ScorePerformance performance,
        IReadOnlyDictionary<ScoreNote, Verdict> playedVerdicts,
        double? playedBeats)
    {
        ArgumentNullException.ThrowIfNull(performance);
        ArgumentNullException.ThrowIfNull(playedVerdicts);
        if (performance.IsLinear)
        {
            return playedVerdicts;
        }

        return playedBeats is { } beats
            ? MapRunningVerdicts(performance, playedVerdicts, beats)
            : MapFinishedVerdicts(performance, playedVerdicts);
    }

    /// <summary>The written notes of played ones, for what is expected or held.</summary>
    public static IReadOnlySet<ScoreNote> MapNotes(ScorePerformance performance, IReadOnlySet<ScoreNote> playedNotes)
    {
        ArgumentNullException.ThrowIfNull(performance);
        ArgumentNullException.ThrowIfNull(playedNotes);
        return performance.IsLinear
            ? playedNotes
            : new HashSet<ScoreNote>(
                playedNotes.SelectMany(performance.GetWrittenNotes),
                ReferenceEqualityComparer.Instance);
    }

    /// <summary>The presses with the written notes of the played ones they hold.</summary>
    public static IReadOnlyList<NoteReadingPress> MapPresses(
        ScorePerformance performance,
        IReadOnlyList<NoteReadingPress> presses)
    {
        ArgumentNullException.ThrowIfNull(performance);
        ArgumentNullException.ThrowIfNull(presses);
        return performance.IsLinear
            ? presses
            : [.. presses.Select(press => press with
            {
                Notes = [.. press.Notes.SelectMany(note => performance.GetWrittenNotes(note).Take(1))],
            })];
    }

    private static Dictionary<ScoreNote, Verdict> MapRunningVerdicts(
        ScorePerformance performance,
        IReadOnlyDictionary<ScoreNote, Verdict> playedVerdicts,
        double playedBeats)
    {
        int[] shownPlayedMeasures = GetShownPlayedMeasures(performance, playedBeats);
        var verdicts = new Dictionary<ScoreNote, Verdict>(ReferenceEqualityComparer.Instance);
        foreach ((ScoreNote playedNote, Verdict verdict) in playedVerdicts)
        {
            foreach (ScoreNote writtenNote in performance.GetWrittenNotes(playedNote))
            {
                if (shownPlayedMeasures[writtenNote.MeasureIndex] == playedNote.MeasureIndex)
                {
                    verdicts[writtenNote] = verdict;
                }
            }
        }

        return verdicts;
    }

    /// <summary>For each written measure the played measure whose verdicts it shows, or -1 for none yet.</summary>
    internal static int[] GetShownPlayedMeasures(ScorePerformance performance, double playedBeats)
    {
        var shown = new int[performance.Written.Measures.Count];
        Array.Fill(shown, -1);
        int lastOfRun = performance.FindLastMeasureOfRun(playedBeats);
        for (int playedMeasure = 0; playedMeasure <= lastOfRun; playedMeasure++)
        {
            shown[performance.WrittenMeasures[playedMeasure]] = playedMeasure;
        }

        return shown;
    }

    private static Dictionary<ScoreNote, Verdict> MapFinishedVerdicts(
        ScorePerformance performance,
        IReadOnlyDictionary<ScoreNote, Verdict> playedVerdicts)
    {
        var verdicts = new Dictionary<ScoreNote, Verdict>(ReferenceEqualityComparer.Instance);
        foreach ((ScoreNote playedNote, Verdict verdict) in playedVerdicts.OrderBy(pair => pair.Key.MeasureIndex))
        {
            foreach (ScoreNote writtenNote in performance.GetWrittenNotes(playedNote))
            {
                if (verdict != Verdict.Correct || !verdicts.ContainsKey(writtenNote))
                {
                    verdicts[writtenNote] = verdict;
                }
            }
        }

        return verdicts;
    }
}
