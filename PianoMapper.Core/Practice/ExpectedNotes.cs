using PianoMapper.Music;

namespace PianoMapper.Practice;

/// <summary>
/// The notes a timed run expects, and when a right key counts for each of them. The cursor moves on by itself, so a note is
/// open from the entrance before it until the cursor reaches the next note on its staff, and for at least one beat before and
/// after its onset. All times are offsets from the run's first beat. Worked out once per run, as every key grades it again.
/// </summary>
internal sealed class ExpectedNotes
{
    private const double BeatComparisonTolerance = 1e-9;
    // Rhythm-only practice: any key is right, so all notes are in one list.
    private const int AnyKey = -1;

    private readonly GradingOptions options;
    private readonly TimeSpan[] onsets;
    private readonly TimeSpan[] openings;
    private readonly TimeSpan[] closings;
    private readonly int[][] entrances;
    private readonly int[][] entranceByNote;
    private readonly TimeSpan[] entranceOnsets;
    private readonly Dictionary<int, int[]> notesByKey;
    private readonly ILookup<int, OpenGraceNote> graceNotesByKey;

    internal ExpectedNotes(
        IReadOnlyList<ScoreEvent> events,
        Tempo tempo,
        GradingOptions options,
        IReadOnlyList<ScoreGraceEvent> graceNotes)
    {
        Events = events;
        Tempo = tempo;
        this.options = options;
        onsets = [.. events.Select(scoreEvent => MusicalTime.BeatsToDuration(scoreEvent.OnsetBeats, tempo))];
        int[] byOnset = [.. Enumerable.Range(0, events.Count).OrderBy(index => events[index].OnsetBeats)];
        entrances = GroupByOnset(byOnset);
        entranceOnsets = [.. entrances.Select(entrance => onsets[entrance[0]])];
        notesByKey = byOnset.GroupBy(index => GetKey(events[index].Pitch)).ToDictionary(group => group.Key, group => group.ToArray());

        TimeSpan beat = Max(MusicalTime.BeatsToDuration(options.BeatsPerPulse, tempo), options.OnsetTolerance);
        // In the count-in, the beat before the first note is its last click, which a learner may well tap along with.
        EarliestKey = -Max(beat / 2, options.OnsetTolerance);
        entranceByNote = new int[events.Count][];
        openings = new TimeSpan[events.Count];
        closings = new TimeSpan[events.Count];
        for (int index = 0; index < entrances.Length; index++)
        {
            foreach (int note in entrances[index])
            {
                entranceByNote[note] = entrances[index];
                openings[note] = index == 0 ? EarliestKey : Min(entranceOnsets[index - 1], onsets[note] - beat);
                closings[note] = Max(GetNextOnset(index, events[note].Staff) ?? GetEnd(note), onsets[note] + beat);
                LastClosing = Max(LastClosing, closings[note]);
            }
        }

        graceNotesByKey = graceNotes.Select(CreateOpenGraceNote).ToLookup(graceNote => graceNote.Note.Pitch.MidiNumber);

        // It can be played as long as a note on the beat of its main note could be, whether that beat has one or not.
        OpenGraceNote CreateOpenGraceNote(ScoreGraceEvent graceNote)
        {
            TimeSpan mainOnset = MusicalTime.BeatsToDuration(graceNote.MainOnsetBeats, tempo);
            int entrance = FindEntrance(mainOnset);
            TimeSpan previousOnset = entrance == 0 ? EarliestKey : entranceOnsets[entrance - 1];
            bool isMainOnset = entrance < entrances.Length && entranceOnsets[entrance] == mainOnset;
            return new OpenGraceNote(
                graceNote.Note,
                mainOnset,
                mainOnset - (ScorePlayback.GraceNoteLength * graceNote.StepsBeforeMain),
                Min(previousOnset, mainOnset - beat),
                Max(GetNextOnset(isMainOnset ? entrance : entrance - 1, graceNote.Note.Staff) ?? mainOnset, mainOnset + beat));
        }
    }

    internal IReadOnlyList<ScoreEvent> Events { get; }

    internal Tempo Tempo { get; }

    /// <summary>The earliest a key can count for the first note, before the first beat.</summary>
    internal TimeSpan EarliestKey { get; }

    /// <summary>When the last of the notes closes.</summary>
    internal TimeSpan LastClosing { get; }

    internal TimeSpan GetOnset(int note) => onsets[note];

    /// <summary>From when a note without a right key is missed.</summary>
    internal TimeSpan GetClosing(int note) => closings[note];

    /// <summary>The notes <paramref name="pitch"/> is the right key for, in the order they are played.</summary>
    internal IReadOnlyList<int> GetNotes(Pitch pitch) => notesByKey.GetValueOrDefault(GetKey(pitch)) ?? [];

    /// <summary>The notes that start together with <paramref name="note"/>, itself included.</summary>
    internal IReadOnlyList<int> GetEntrance(int note) => entranceByNote[note];

    internal bool HasOpened(int note, TimeSpan time) => time > openings[note] || time >= onsets[note] - options.OnsetTolerance;

    internal bool HasClosed(int note, TimeSpan time) => time >= closings[note] && time > onsets[note] + options.OnsetTolerance;

    /// <summary>The grace note <paramref name="pitch"/> can be played for at <paramref name="time"/>, the nearest one, or null for none.</summary>
    internal OpenGraceNote? FindGraceNote(Pitch pitch, TimeSpan time) => options.IgnorePitch
        ? null
        : graceNotesByKey[pitch.MidiNumber]
            .Where(graceNote => time > graceNote.Opening && time < graceNote.Closing)
            .MinBy(graceNote => (time - graceNote.Onset).Duration());

    internal TimeSpan GetDistance(int note, TimeSpan time) => (time - onsets[note]).Duration();

    /// <summary>The notes that start together nearest to <paramref name="time"/>, the earlier ones when two are as near.</summary>
    internal IReadOnlyList<int> FindNearestEntrance(TimeSpan time)
    {
        int next = FindEntrance(time);
        if (next == entranceOnsets.Length || (next > 0 && time - entranceOnsets[next - 1] <= entranceOnsets[next] - time))
        {
            next--;
        }

        return next < 0 ? [] : entrances[next];
    }

    // The first entrance at or after the time, or the number of them.
    private int FindEntrance(TimeSpan time)
    {
        int index = Array.BinarySearch(entranceOnsets, time);
        return index < 0 ? ~index : index;
    }

    private int GetKey(Pitch pitch) => options.IgnorePitch ? AnyKey : pitch.MidiNumber;

    private TimeSpan GetEnd(int note) =>
        MusicalTime.BeatsToDuration(Events[note].OnsetBeats + Events[note].DurationBeats, Tempo);

    private TimeSpan? GetNextOnset(int entrance, Staff staff)
    {
        for (int index = entrance + 1; index < entrances.Length; index++)
        {
            if (Array.Exists(entrances[index], note => Events[note].Staff == staff))
            {
                return entranceOnsets[index];
            }
        }

        return null;
    }

    private int[][] GroupByOnset(int[] byOnset)
    {
        var groups = new List<List<int>>();
        foreach (int note in byOnset)
        {
            if (groups.Count == 0 ||
                Events[note].OnsetBeats - Events[groups[^1][0]].OnsetBeats > BeatComparisonTolerance)
            {
                groups.Add([]);
            }

            groups[^1].Add(note);
        }

        return [.. groups.Select(group => group.ToArray())];
    }

    /// <param name="MainOnset">When its main note is due.</param>
    /// <param name="Onset">When it is played, just before that.</param>
    internal sealed record OpenGraceNote(
        ScoreGraceNote Note,
        TimeSpan MainOnset,
        TimeSpan Onset,
        TimeSpan Opening,
        TimeSpan Closing);

    private static TimeSpan Min(TimeSpan left, TimeSpan right) => left < right ? left : right;

    private static TimeSpan Max(TimeSpan left, TimeSpan right) => left > right ? left : right;
}
