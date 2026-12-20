using System.Globalization;
using System.Numerics;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>
/// Gives the notes of a bar another rhythm and keeps everything else on them. What stands before a note, such as a dynamic or
/// a pedal mark, moves with it.
/// </summary>
internal static class BarRhythmWriter
{
    // The order MusicXML asks for; what is missing here comes later than anything this class adds.
    private static readonly string[] NoteContent =
    [
        "chord", "pitch", "unpitched", "rest", "duration", "tie", "instrument", "footnote", "level", "voice", "type", "dot",
        "accidental", "time-modification", "stem", "notehead", "notehead-text", "staff", "beam", "notations",
    ];

    /// <returns>What to multiply the bar's divisions by so that all its new durations are whole numbers.</returns>
    internal static int GetRequiredScale(
        IReadOnlyList<BarChord> chords, IReadOnlyList<ChordRhythm> rhythms, BarRhythm rhythm, int divisions) =>
        (int)chords.Zip(rhythms, (chord, written) => GetLength(chord, written, rhythm) * divisions)
            .Select(length => rhythm.TicksPerQuarter / (long)BigInteger.GreatestCommonDivisor(length, rhythm.TicksPerQuarter))
            .Aggregate(1L, BarRhythm.LeastCommonMultiple);

    /// <param name="rhythms">The new rhythm of each chord.</param>
    /// <param name="divisions">The divisions of a quarter note, already scaled.</param>
    internal static void Write(
        XElement measure, IReadOnlyList<BarChord> chords, IReadOnlyList<ChordRhythm> rhythms, BarRhythm rhythm, int divisions)
    {
        PlacedChord[] placed = [.. chords.Zip(rhythms, (chord, written) =>
            new PlacedChord(chord, written, written.Onset + GetLength(chord, written, rhythm)))];
        string[] voices = AssignVoices(placed);
        foreach (var (index, chord) in placed.Index())
        {
            int duration = ToDivisions(chord.End - chord.Rhythm.Onset);
            foreach (var note in chord.Chord.Notes)
            {
                SetValue(note, "duration", duration.ToString(CultureInfo.InvariantCulture));
                SetValue(note, "voice", voices[index]);
                if (!chord.Chord.FillsBar)
                {
                    SetValue(note, "type", BarRhythm.Types[chord.Rhythm.TypeIndex]);
                    SetDots(note, chord.Rhythm.Dots);
                }
            }
        }

        foreach (var group in placed.Where(chord => chord.Chord.BeamGroup is not null).GroupBy(chord => chord.Chord.BeamGroup))
        {
            PlacedChord[] members = [.. group.OrderBy(chord => chord.Rhythm.Onset)];
            if (members.Any(chord => chord.Rhythm.TypeIndex != chord.Chord.Written.TypeIndex ||
                !RecognizedBar.Children(chord.Chord.Notes[0], "beam").Any()))
            {
                WriteBeams(members);
            }

            if (members.Any(chord => !chord.Rhythm.HasRatioOf(chord.Chord.Written)))
            {
                WriteTuplet(members);
            }
        }

        WriteTimeline(measure, placed, voices, ToDivisions);

        int ToDivisions(long ticks) => (int)(ticks * divisions / rhythm.TicksPerQuarter);
    }

    private static long GetLength(BarChord chord, ChordRhythm written, BarRhythm rhythm) =>
        chord.FillsBar ? rhythm.Length : rhythm.GetLength(written);

    /// <summary>
    /// Audiveris starts a new voice wherever a misread bar seems to need one. The notes under one beam stay in one voice;
    /// it goes on in a voice that ends where it starts, if possible its own.
    /// </summary>
    private static string[] AssignVoices(PlacedChord[] placed)
    {
        string[] voices = new string[placed.Length];
        int highest = placed.Max(chord => int.TryParse(chord.Chord.Voice, CultureInfo.InvariantCulture, out int number) ? number : 0);
        foreach (var staff in placed.Index().GroupBy(item => item.Item.Chord.Staff))
        {
            var ends = staff.Select(item => item.Item.Chord.Voice).Distinct().ToDictionary(voice => voice, _ => 0L);
            var runs = staff
                .GroupBy(item => item.Item.Chord.BeamGroup is { } group ? (group, -1) : (-1, item.Index))
                .OrderBy(run => run.Min(item => item.Item.Rhythm.Onset));
            foreach (var run in runs)
            {
                long start = run.Min(item => item.Item.Rhythm.Onset);
                string own = run.First().Item.Chord.Voice;
                string voice = ends.Where(end => end.Value <= start)
                    .OrderBy(end => end.Value == start ? 0 : 1)
                    .ThenBy(end => end.Key == own ? 0 : 1)
                    .Select(end => end.Key)
                    .FirstOrDefault() ?? (++highest).ToString(CultureInfo.InvariantCulture);
                ends[voice] = run.Max(item => item.Item.End);
                foreach (var item in run)
                {
                    voices[item.Index] = voice;
                }
            }
        }

        return voices;
    }

    private static void WriteTimeline(XElement measure, PlacedChord[] placed, string[] voices, Func<long, int> toDivisions)
    {
        var indexByHead = placed.Index().ToDictionary(item => item.Item.Chord.Notes[0], item => item.Index);
        var before = new Dictionary<int, XElement[]>();
        var start = new List<XElement>();
        var pending = new List<XElement>();
        var end = new List<XElement>();
        foreach (var element in measure.Elements())
        {
            switch (element.Name.LocalName)
            {
                case "note" when indexByHead.TryGetValue(element, out int index):
                    before[index] = [.. pending];
                    pending.Clear();
                    break;
                case "note" or "backup" or "forward":
                    break;
                case "barline":
                    (element.Attribute("location")?.Value == "left" ? start : end).Add(element);
                    break;
                case "print":
                case "attributes" when before.Count == 0:
                    start.Add(element);
                    break;
                default:
                    pending.Add(element);
                    break;
            }
        }

        XNamespace ns = measure.Name.Namespace;
        measure.RemoveNodes();
        measure.Add(start);
        long cursor = 0;
        foreach (var (index, chord) in placed.Index()
                     .OrderBy(item => item.Item.Chord.Staff)
                     .ThenBy(item => Array.IndexOf(voices, voices[item.Index]))
                     .ThenBy(item => item.Item.Rhythm.Onset))
        {
            if (chord.Rhythm.Onset != cursor)
            {
                measure.Add(new XElement(
                    ns + (chord.Rhythm.Onset > cursor ? "forward" : "backup"),
                    new XElement(ns + "duration", toDivisions(Math.Abs(chord.Rhythm.Onset - cursor)))));
            }

            measure.Add(before[index]);
            measure.Add(chord.Chord.Notes);
            cursor = chord.End;
        }

        measure.Add(pending);
        measure.Add(end);
    }

    private static void SetDots(XElement note, int dots)
    {
        RecognizedBar.Children(note, "dot").Remove();
        for (int dot = 0; dot < dots; dot++)
        {
            Insert(note, new XElement(note.Name.Namespace + "dot"));
        }
    }

    private static void WriteBeams(PlacedChord[] members)
    {
        int[] levels = [.. members.Select(chord => Math.Max(0, chord.Rhythm.TypeIndex - BarRhythm.EighthTypeIndex + 1))];
        for (int index = 0; index < members.Length; index++)
        {
            int previous = index > 0 ? levels[index - 1] : 0;
            int next = index < members.Length - 1 ? levels[index + 1] : 0;
            foreach (var note in members[index].Chord.Notes)
            {
                RecognizedBar.Children(note, "beam").Remove();
                for (int level = 1; level <= levels[index] && Math.Max(previous, next) > 0; level++)
                {
                    string beam = (previous >= level, next >= level) switch
                    {
                        (true, true) => "continue",
                        (true, false) => "end",
                        (false, true) => "begin",
                        _ => previous > 0 ? "backward hook" : "forward hook",
                    };
                    Insert(note, new XElement(note.Name.Namespace + "beam", new XAttribute("number", level), beam));
                }
            }
        }
    }

    private static void WriteTuplet(PlacedChord[] members)
    {
        foreach (var (chord, note) in members.SelectMany(chord => chord.Chord.Notes.Select(note => (chord, note))))
        {
            XNamespace ns = note.Name.Namespace;
            RemoveTuplet(note);
            if (chord.Rhythm.IsTuplet)
            {
                Insert(note, new XElement(
                    ns + "time-modification",
                    new XElement(ns + "actual-notes", chord.Rhythm.ActualNotes),
                    new XElement(ns + "normal-notes", chord.Rhythm.NormalNotes)));
            }
        }

        if (members[0].Rhythm.IsTuplet)
        {
            AddTupletMark(members[0].Chord.Notes[0], "start");
            AddTupletMark(members[^1].Chord.Notes[0], "stop");
        }
    }

    internal static void RemoveTuplet(XElement note)
    {
        RecognizedBar.Children(note, "time-modification").Remove();
        foreach (var notations in RecognizedBar.Children(note, "notations").ToArray())
        {
            RecognizedBar.Children(notations, "tuplet").Remove();
            if (!notations.HasElements)
            {
                notations.Remove();
            }
        }
    }

    private static void AddTupletMark(XElement note, string type)
    {
        XNamespace ns = note.Name.Namespace;
        XElement? notations = RecognizedBar.Children(note, "notations").FirstOrDefault();
        if (notations is null)
        {
            notations = new XElement(ns + "notations");
            Insert(note, notations);
        }

        notations.AddFirst(new XElement(ns + "tuplet", new XAttribute("type", type), new XAttribute("number", 1)));
    }

    private static void SetValue(XElement note, string name, string value)
    {
        XElement? element = RecognizedBar.Children(note, name).FirstOrDefault();
        if (element is null)
        {
            Insert(note, new XElement(note.Name.Namespace + name, value));
        }
        else
        {
            element.Value = value;
        }
    }

    /// <summary>Adds something to a note where MusicXML wants it.</summary>
    internal static void Insert(XElement note, XElement content)
    {
        int place = Array.IndexOf(NoteContent, content.Name.LocalName);
        note.Elements().Last(element => Array.IndexOf(NoteContent, element.Name.LocalName) is var other && other >= 0 && other <= place)
            .AddAfterSelf(content);
    }

    /// <param name="End">When it ends, in ticks.</param>
    private readonly record struct PlacedChord(BarChord Chord, ChordRhythm Rhythm, long End);
}
