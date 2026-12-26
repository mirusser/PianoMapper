using System.Runtime.CompilerServices;

namespace PianoMapper.Music;

public static class ScoreDerivation
{
    private const double BeatComparisonTolerance = 1e-9;
    // Beats closer than BeatComparisonTolerance are one.
    private const int OnsetDecimals = 9;

    private static readonly ConditionalWeakTable<Score, IReadOnlyList<ScoreEvent>> FlattenedScores = new();

    /// <summary>
    /// Derived once per score instance (a score never changes; an edit makes a new one): a long score takes tens of
    /// milliseconds to flatten, and starting playback, note checking and practice would each repeat it on the same score.
    /// </summary>
    public static IReadOnlyList<ScoreEvent> Flatten(Score score) => FlattenedScores.GetValue(score, DeriveEvents);

    // Every note's onset is worked out once, from the running sum of the measure lengths: looking a measure's start up again
    // for each comparison made this quadratic.
    private static IReadOnlyList<ScoreEvent> DeriveEvents(Score score)
    {
        double[] measureStartBeats = GetMeasureStartBeats(score);
        (ScoreNote Note, double OnsetBeats)[] notes = score.Measures
            .SelectMany(measure => measure.Notes)
            .Select(note => (Note: note, OnsetBeats: GetOnsetBeats(measureStartBeats, note)))
            .OrderBy(item => item.OnsetBeats)
            .ThenBy(item => item.Note.Pitch.MidiNumber)
            .ToArray();
        HashSet<ScoreNote> staccatoNotes = GetNotesOfMarkedChords(
            score, note => note.Articulation?.HasFlag(ScoreArticulation.Staccato) == true);
        HashSet<ScoreNote> fermataNotes = GetNotesOfMarkedChords(score, note => note.Fermata is not null);
        var consumed = new bool[notes.Length];
        var events = new List<ScoreEvent>(notes.Length);

        for (int index = 0; index < notes.Length; index++)
        {
            if (consumed[index])
            {
                continue;
            }

            (ScoreNote note, double onsetBeats) = notes[index];
            double durationBeats = MusicalTime.GetBeats(note.NoteValue, score.TimeSignature);
            var tiedNote = note;
            var sourceNotes = new List<ScoreNote> { note };

            while (tiedNote.TiesToNext)
            {
                int continuationIndex = FindTieContinuation(notes, consumed, tiedNote, onsetBeats + durationBeats);
                if (continuationIndex < 0)
                {
                    break;
                }

                consumed[continuationIndex] = true;
                tiedNote = notes[continuationIndex].Note;
                sourceNotes.Add(tiedNote);
                durationBeats += MusicalTime.GetBeats(tiedNote.NoteValue, score.TimeSignature);
            }

            events.Add(new ScoreEvent(note.Pitch, onsetBeats, durationBeats, note.Staff, sourceNotes.ToArray())
            {
                IsStaccato = sourceNotes.Exists(staccatoNotes.Contains),
                HasFermata = sourceNotes.Exists(fermataNotes.Contains),
            });
        }

        return events;
    }

    // A mark is written once per chord, on any of its notes, and holds for all of them.
    private static HashSet<ScoreNote> GetNotesOfMarkedChords(Score score, Func<ScoreNote, bool> isMarked)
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

                ScoreNote[] chord = [.. measure.Notes.Skip(first).Take(end - first)];
                if (chord.Any(isMarked))
                {
                    result.UnionWith(chord);
                }

                first = end;
            }
        }

        return result;
    }

    /// <summary>
    /// The score's grace notes, group by group in the order they are played. A group belongs to one voice; grace notes before a
    /// closing barline and those that open the next measure lead into the same beat, so they are one group.
    /// </summary>
    public static IReadOnlyList<ScoreGraceEvent> GetGraceNotes(Score score)
    {
        ArgumentNullException.ThrowIfNull(score);
        double[] measureStartBeats = GetMeasureStartBeats(score);
        var events = new List<ScoreGraceEvent>();
        foreach (var group in score.Measures
            .SelectMany((measure, index) => measure.GraceNotes.Select(note => (Note: note, MainOnset: measureStartBeats[index] + note.BeatOffset)))
            .GroupBy(item => (item.Note.Staff, item.Note.Voice, Onset: Math.Round(item.MainOnset, OnsetDecimals)))
            .OrderBy(group => group.Key.Onset))
        {
            double mainOnset = group.First().MainOnset;
            int steps = group.Count(item => !item.Note.IsChordContinuation);
            int stepsLeft = steps + 1;
            foreach ((ScoreGraceNote note, _) in group)
            {
                if (!note.IsChordContinuation)
                {
                    stepsLeft--;
                }

                events.Add(new ScoreGraceEvent(note, mainOnset, Math.Clamp(stepsLeft, 1, Math.Max(1, steps))));
            }
        }

        return events;
    }

    /// <summary>The elapsed score beats before each measure, and at the end of the last one.</summary>
    internal static double[] GetMeasureStartBeats(Score score)
    {
        var startBeats = new double[score.Measures.Count + 1];
        for (int index = 0; index < score.Measures.Count; index++)
        {
            startBeats[index + 1] = startBeats[index] +
                (score.Measures[index].LengthInBeats ?? score.TimeSignature.Numerator);
        }

        return startBeats;
    }

    private static double GetOnsetBeats(double[] measureStartBeats, ScoreNote note)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(note.MeasureIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(note.MeasureIndex, measureStartBeats.Length);
        return measureStartBeats[note.MeasureIndex] + note.BeatOffset;
    }

    /// <summary>
    /// Groups events into prompts: events whose onsets lie within a billionth of a beat of the group's first onset
    /// are one chord (the same tolerance wherever a prompt is formed, so every engine agrees on what a prompt is).
    /// Groups are in onset order.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<ScoreEvent>> GroupByOnset(IReadOnlyList<ScoreEvent> scoreEvents)
    {
        ArgumentNullException.ThrowIfNull(scoreEvents);
        var groups = new List<IReadOnlyList<ScoreEvent>>();
        List<ScoreEvent>? currentGroup = null;
        double currentGroupOnsetBeats = 0;
        foreach (ScoreEvent scoreEvent in scoreEvents.OrderBy(candidate => candidate.OnsetBeats))
        {
            if (currentGroup is null || scoreEvent.OnsetBeats - currentGroupOnsetBeats > BeatComparisonTolerance)
            {
                currentGroupOnsetBeats = scoreEvent.OnsetBeats;
                currentGroup = [];
                groups.Add(currentGroup);
            }

            currentGroup.Add(scoreEvent);
        }

        return groups;
    }

    /// <summary>
    /// The note that continues <paramref name="tiedNote"/>'s tie: same staff and pitch, starting where it ends (in the
    /// same measure or the next one), or null when the score has none. The same rule <see cref="Flatten"/> merges by.
    /// </summary>
    public static ScoreNote? FindTieContinuation(Score score, ScoreNote tiedNote)
    {
        ArgumentNullException.ThrowIfNull(score);
        ArgumentNullException.ThrowIfNull(tiedNote);
        double endBeats = GetOnsetBeats(score, tiedNote) +
            MusicalTime.GetBeats(tiedNote.NoteValue, score.TimeSignature);
        return score.Measures.SelectMany(measure => measure.Notes).FirstOrDefault(candidate =>
            candidate.Pitch == tiedNote.Pitch &&
            candidate.Staff == tiedNote.Staff &&
            Math.Abs(GetOnsetBeats(score, candidate) - endBeats) <= BeatComparisonTolerance);
    }

    private static int FindTieContinuation(
        (ScoreNote Note, double OnsetBeats)[] notes,
        bool[] consumed,
        ScoreNote tiedNote,
        double expectedOnset)
    {
        for (int index = 0; index < notes.Length; index++)
        {
            (ScoreNote candidate, double onsetBeats) = notes[index];
            if (!consumed[index] &&
                candidate.Pitch == tiedNote.Pitch &&
                candidate.Staff == tiedNote.Staff &&
                Math.Abs(onsetBeats - expectedOnset) <= BeatComparisonTolerance)
            {
                return index;
            }
        }

        return -1;
    }

    public static double GetOnsetBeats(ScoreNote note, TimeSignature timeSignature) =>
        (note.MeasureIndex * timeSignature.Numerator) + note.BeatOffset;

    /// <summary>The elapsed score beats before a measure, accounting for an initial implicit pickup.</summary>
    public static double GetMeasureStartBeats(Score score, int measureIndex)
    {
        ArgumentNullException.ThrowIfNull(score);
        if (measureIndex < 0 || measureIndex > score.Measures.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(measureIndex));
        }

        return score.Measures.Take(measureIndex).Sum(measure =>
            measure.LengthInBeats ?? score.TimeSignature.Numerator);
    }

    /// <summary>The elapsed score beats at a note's onset, accounting for an initial implicit pickup.</summary>
    public static double GetOnsetBeats(Score score, ScoreNote note)
    {
        ArgumentNullException.ThrowIfNull(score);
        ArgumentNullException.ThrowIfNull(note);

        return GetMeasureStartBeats(score, note.MeasureIndex) + note.BeatOffset;
    }
}
