using PianoMapper.Music;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// One written tuplet, found from its note values (a score keeps each one's ratio, not where a tuplet starts): the notes and
/// rests of one voice that follow each other with one ratio, until they fill it.
/// </summary>
internal sealed record ScoreTupletGroup(
    int ActualNotes,
    double StartBeat,
    double LastBeat,
    IReadOnlyList<ScoreNote> Notes,
    bool HasRests)
{
    private const double Tolerance = 1e-6;

    private readonly record struct Event(double Beat, NoteValue Value, ScoreNote[] Notes);

    internal static IReadOnlyList<ScoreTupletGroup> Find(
        IReadOnlyList<ScoreNote> notes,
        IReadOnlyList<ScoreRest> rests,
        TimeSignature timeSignature)
    {
        var groups = new List<ScoreTupletGroup>();
        var events = notes
            .GroupBy(note => (note.Staff, note.Voice, note.BeatOffset))
            .Select(chord => (chord.Key.Staff, chord.Key.Voice, Event: new Event(chord.Key.BeatOffset, chord.First().NoteValue, [.. chord])))
            .Concat(rests
                .Where(rest => !rest.IsMeasureRest)
                .Select(rest => (rest.Staff, rest.Voice, Event: new Event(rest.BeatOffset, rest.NoteValue, []))));
        foreach (var voice in events.GroupBy(item => (item.Staff, item.Voice), item => item.Event))
        {
            var current = new List<Event>();
            foreach (Event item in voice.OrderBy(item => item.Beat))
            {
                if (current.Count > 0 && !Follows(current[^1], item, timeSignature))
                {
                    AddGroup(groups, current);
                }

                if (item.Value.TupletActualNotes == item.Value.TupletNormalNotes ||
                    item.Notes.Any(GrandStaffTremoloPlacement.IsOfAPair))
                {
                    continue;
                }

                current.Add(item);
                if (IsFull(current))
                {
                    AddGroup(groups, current);
                }
            }

            AddGroup(groups, current);
        }

        return groups;
    }

    private static bool Follows(Event previous, Event next, TimeSignature timeSignature) =>
        previous.Value.TupletActualNotes == next.Value.TupletActualNotes &&
        previous.Value.TupletNormalNotes == next.Value.TupletNormalNotes &&
        Math.Abs(previous.Beat + MusicalTime.GetBeats(previous.Value, timeSignature) - next.Beat) < Tolerance;

    // Three in the time of two are full when their written values add up to three of one plain value, which is not shorter
    // than any of them: an eighth, a quarter and an eighth are not two halves of two triplets.
    private static bool IsFull(IReadOnlyList<Event> events)
    {
        double unit = events.Sum(item => GetWrittenLength(item.Value)) / events[0].Value.TupletActualNotes;
        double octaves = Math.Log2(unit);
        return Math.Abs(octaves - Math.Round(octaves)) < Tolerance &&
            unit > events.Min(item => 1.0 / item.Value.Denominator) - Tolerance;
    }

    // In whole notes, as if the note were in no tuplet.
    private static double GetWrittenLength(NoteValue value) => (2 - Math.Pow(0.5, value.Dots)) / value.Denominator;

    private static void AddGroup(List<ScoreTupletGroup> groups, List<Event> events)
    {
        if (events.Count > 0)
        {
            groups.Add(new ScoreTupletGroup(
                events[0].Value.TupletActualNotes,
                events[0].Beat,
                events[^1].Beat,
                [.. events.SelectMany(item => item.Notes)],
                events.Any(item => item.Notes.Length == 0)));
            events.Clear();
        }
    }
}
