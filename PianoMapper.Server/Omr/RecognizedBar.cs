using System.Globalization;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>One bar of an Audiveris reading: how long its notes last and how long its meter asks for.</summary>
/// <param name="Divisions">The MusicXML divisions of a quarter note that its durations count in.</param>
/// <param name="Content">Where the last note or rest ends, in divisions.</param>
/// <param name="IsPickup">Whether Audiveris marked the bar as incomplete by design.</param>
internal sealed record RecognizedBar(XElement Measure, int Divisions, int Beats, int BeatType, int Content, bool IsPickup)
{
    private const int QuarterNotesPerWholeNote = 4;

    /// <summary>What the meter asks for, in divisions.</summary>
    internal double Length => (double)Beats * QuarterNotesPerWholeNote * Divisions / BeatType;

    internal bool IsOverfull => Content > Length;

    /// <summary>Whether it ends early without being marked as incomplete by design.</summary>
    internal bool IsShort => Content < Length && !IsPickup;

    // Without a meter the score reader counts in 4/4, so these bars are measured against that too.
    internal static RecognizedBar[] ReadAll(XDocument score)
    {
        int divisions = 1;
        int beats = 4;
        int beatType = 4;
        var bars = new List<RecognizedBar>();
        foreach (var measure in score.Descendants().Where(element => element.Name.LocalName == "measure"))
        {
            foreach (var attributes in Children(measure, "attributes"))
            {
                divisions = ReadNumber(attributes, "divisions") ?? divisions;
                foreach (var time in Children(attributes, "time"))
                {
                    beats = ReadNumber(time, "beats") ?? beats;
                    beatType = ReadNumber(time, "beat-type") ?? beatType;
                }
            }

            bars.Add(new RecognizedBar(
                measure, divisions, beats, beatType, GetContentLength(measure), measure.Attribute("implicit")?.Value == "yes"));
        }

        return [.. bars];
    }

    /// <summary>
    /// Whether the bar is short because a pickup holds the rest of it. A pickup's missing beats stand right before it,
    /// where a repeat splits a bar, or in the last bar for an opening one.
    /// </summary>
    internal static bool CompletesPickup(RecognizedBar[] bars, int index)
    {
        RecognizedBar other = index == bars.Length - 1 ? bars[0] : bars[index + 1];
        return other.IsPickup && bars[index].Content + other.Content == bars[index].Length;
    }

    /// <summary>Where a staff is silent without a rest. A bar that is incomplete by design has no such place.</summary>
    /// <param name="staves">How many staves the bar has, or null to look only at those with notes or rests.</param>
    internal IReadOnlyList<SilentGap> FindSilentGaps(int? staves)
    {
        var gaps = new List<SilentGap>();
        int end = (int)Length;
        if (IsPickup || end != Length)
        {
            return gaps;
        }

        List<TimedChord> chords = TimedChord.ReadAll(Measure);
        foreach (int staff in staves is null ? chords.Select(chord => chord.Staff).Distinct() : Enumerable.Range(1, staves.Value))
        {
            int silentFrom = 0;
            foreach (var chord in chords.Where(chord => chord.Staff == staff).OrderBy(chord => chord.Start))
            {
                if (chord.Start > silentFrom)
                {
                    gaps.Add(new SilentGap(staff, silentFrom, chord.Start));
                }

                silentFrom = Math.Max(silentFrom, chord.End);
            }

            if (silentFrom < end)
            {
                gaps.Add(new SilentGap(staff, silentFrom, end));
            }
        }

        return gaps;
    }

    internal static IEnumerable<XElement> Children(XElement parent, string name) =>
        parent.Elements().Where(element => element.Name.LocalName == name);

    internal static int? ReadNumber(XElement parent, string name) =>
        int.TryParse(Children(parent, name).FirstOrDefault()?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)
            ? number
            : null;

    private static int GetContentLength(XElement measure)
    {
        int cursor = 0;
        int end = 0;
        foreach (var element in measure.Elements())
        {
            int duration = ReadNumber(element, "duration") ?? 0;
            cursor += element.Name.LocalName switch
            {
                "backup" => -duration,
                "forward" => duration,
                "note" when !Children(element, "chord").Any() => duration,
                _ => 0,
            };
            end = Math.Max(end, cursor);
        }

        return end;
    }
}
