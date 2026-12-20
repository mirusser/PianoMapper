using System.Globalization;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>
/// Puts chords back that Audiveris missed. A chord fits where its staff is silent, and lasts as long as the silence: that is
/// what a rest would have been read for otherwise.
/// </summary>
internal static class LostChords
{
    /// <summary>How wide the heads of one chord can spread, in staff spaces.</summary>
    private const double ChordWidth = 1.4;

    /// <summary>How far apart, in staff spaces, chords that are printed above each other can stand.</summary>
    private const double ColumnWidth = 0.8;

    private const int MaximumDots = 2;

    /// <param name="lost">The printed notes of the bar that were not read.</param>
    /// <param name="getBar">Reads the bar as it is now.</param>
    /// <returns>Whether every one of them is back in the bar.</returns>
    internal static bool TryRestore(PlacedBar bar, IEnumerable<PrintedNote> lost, Func<RecognizedBar> getBar)
    {
        bool isComplete = true;
        foreach (var staff in lost.GroupBy(note => note.Staff.Number))
        {
            foreach (PrintedNote[] chord in GroupChords(staff, bar.Page.StaffSpace))
            {
                isComplete &= TryRestore(bar, chord, getBar());
            }
        }

        return isComplete;
    }

    private static List<PrintedNote[]> GroupChords(IEnumerable<PrintedNote> notes, double staffSpace)
    {
        var chords = new List<PrintedNote[]>();
        foreach (var note in notes.OrderBy(note => note.Symbol.Box.Left))
        {
            if (chords.Count > 0 && note.Symbol.Box.Left - chords[^1][0].Symbol.Box.Left < ChordWidth * staffSpace)
            {
                chords[^1] = [.. chords[^1], note];
            }
            else
            {
                chords.Add([note]);
            }
        }

        return chords;
    }

    private static bool TryRestore(PlacedBar bar, PrintedNote[] chord, RecognizedBar recognized)
    {
        if (chord.Any(note => note.Key is null) ||
            FindGap(bar, chord, recognized) is not { } gap ||
            GetValue(gap.End - gap.Start, recognized.Divisions) is not { } value ||
            chord.Any(note => !CanLast(note.Symbol, value.Type)))
        {
            return false;
        }

        XNamespace ns = bar.Measure.Name.Namespace;
        XElement? barline = bar.Measure.Elements().LastOrDefault(element =>
            element.Name.LocalName == "barline" && element.Attribute("location")?.Value != "left");
        int end = GetEnd(bar.Measure);
        string voice = FindVoice(bar.Measure, gap).ToString(CultureInfo.InvariantCulture);
        Add(CreateMove(ns, gap.Start - end));
        foreach (var note in MusicXmlNote.CreateChord(bar, chord, gap.End - gap.Start, voice, value.Type, value.Dots, hasStemUp: null))
        {
            Add(note);
        }

        Add(CreateMove(ns, end - gap.End));
        return true;

        void Add(XElement? element)
        {
            if (barline is null)
            {
                bar.Measure.Add(element);
            }
            else
            {
                barline.AddBeforeSelf(element);
            }
        }
    }

    /// <returns>The silence that starts when the chord does, judging by what is printed above, below and beside it.</returns>
    private static SilentGap? FindGap(PlacedBar bar, PrintedNote[] chord, RecognizedBar recognized)
    {
        double x = chord.Average(note => note.Symbol.Box.Left);
        (int Start, double X)[] printed = [.. TimedChord.ReadAll(bar.Measure)
            .SelectMany(other => other.Notes.Select(note => (other.Start, X: bar.GetX(note))))
            .Where(other => other.X is not null).Select(other => (other.Start, other.X!.Value))];
        int[] together = [.. printed.Where(other => Math.Abs(other.X - x) < ColumnWidth * bar.Page.StaffSpace).Select(other => other.Start).Distinct()];
        int earliest = printed.Where(other => other.X < x).Select(other => other.Start + 1).DefaultIfEmpty(0).Max();
        int latest = printed.Where(other => other.X > x).Select(other => other.Start - 1).DefaultIfEmpty(int.MaxValue).Min();
        SilentGap[] gaps = [.. recognized.FindSilentGaps(bar.Bar.Staves.Count)
            .Where(gap => gap.Staff == chord[0].Staff.Number)
            .Where(gap => together.Length > 0 ? together.Contains(gap.Start) : gap.Start >= earliest && gap.Start <= latest)];
        return gaps.Length == 1 ? gaps[0] : null;
    }

    /// <returns>The voice that stops where the silence starts, else another one of the staff, as none of them sounds then.</returns>
    private static int FindVoice(XElement measure, SilentGap gap)
    {
        List<TimedChord> chords = TimedChord.ReadAll(measure);
        return chords.Where(chord => chord.Staff == gap.Staff)
            .OrderBy(chord => chord.End == gap.Start ? 0 : 1)
            .Select(chord => (int?)GetVoice(chord))
            .FirstOrDefault() ?? chords.Select(GetVoice).DefaultIfEmpty().Max() + 1;

        static int GetVoice(TimedChord chord) => RecognizedBar.ReadNumber(chord.Notes[0], "voice") ?? 1;
    }

    private static (string Type, int Dots)? GetValue(int duration, int divisions)
    {
        for (int type = 0; type < BarRhythm.Types.Length; type++)
        {
            for (int dots = 0; dots <= MaximumDots; dots++)
            {
                // A whole note is four quarters; each dot adds half of what the one before it did.
                if ((long)duration << (type + dots) == (long)divisions * 4 * ((2 << dots) - 1))
                {
                    return (BarRhythm.Types[type], dots);
                }
            }
        }

        return null;
    }

    private static bool CanLast(PrintedSymbol head, string type) => head.Role switch
    {
        PrintedSymbol.WholeNotehead => type == "whole",
        PrintedSymbol.VoidNotehead => type == "half",
        _ => type is not ("whole" or "half"),
    };

    private static int GetEnd(XElement measure) => measure.Elements().Sum(element => element.Name.LocalName switch
    {
        "backup" => -(RecognizedBar.ReadNumber(element, "duration") ?? 0),
        "forward" => RecognizedBar.ReadNumber(element, "duration") ?? 0,
        "note" when !RecognizedBar.Children(element, "chord").Any() => RecognizedBar.ReadNumber(element, "duration") ?? 0,
        _ => 0,
    });

    private static XElement? CreateMove(XNamespace ns, int duration) => duration == 0
        ? null
        : new XElement(ns + (duration > 0 ? "forward" : "backup"), new XElement(ns + "duration", Math.Abs(duration)));
}
