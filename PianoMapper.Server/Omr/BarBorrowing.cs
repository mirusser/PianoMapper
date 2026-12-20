using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>
/// Takes a bar over from another reading of the same pages, when that reading has the same bars, the same clefs, key and
/// meter around this one, and a rhythm that adds up and lines up with how its notes are printed.
/// </summary>
internal static class BarBorrowing
{
    /// <summary>A voice may start late or end early, but no symbol may need a change.</summary>
    private const int MaximumCost = 3 * BarRhythmSearch.VoiceChangeCost;

    internal static RecognizedBar? Find(RecognizedBar[] bars, int index, IEnumerable<RecognizedBar[]> otherReadings,
        Func<RecognizedBar, bool>? canBorrow = null) =>
        otherReadings.Where(other => CanCompare(bars, other, index) && (canBorrow is null || canBorrow(other[index])))
            .Select(other => other[index])
            .FirstOrDefault(LinesUp);

    internal static bool CanCompare(RecognizedBar[] bars, RecognizedBar[] other, int index) =>
        other.Length == bars.Length && bars[index].Measure.Attribute("number")?.Value == other[index].Measure.Attribute("number")?.Value &&
        HasSameNotation(bars, other, index);

    /// <summary>Replaces what is in the bar, but not its barlines, line break, or the clefs, key and meter it starts with.</summary>
    /// <param name="scale">What to multiply the borrowed durations by.</param>
    internal static void Write(XElement measure, RecognizedBar borrowed, int scale)
    {
        XElement[] start = [.. measure.Elements().Where(element => IsFrame(element) && !IsRightBarline(element))];
        XElement[] end = [.. measure.Elements().Where(IsRightBarline)];
        XElement[] content = [.. borrowed.Measure.Elements().Where(element => !IsFrame(element)).Select(element => new XElement(element))];
        foreach (var element in content)
        {
            BarRhythm.ScaleDurations(element, scale);
        }

        measure.RemoveNodes();
        measure.Add(start, content, end);
    }

    private static bool IsFrame(XElement element) => element.Name.LocalName switch
    {
        "print" or "barline" => true,
        "attributes" => !element.ElementsBeforeSelf().Any(earlier => earlier.Name.LocalName == "note"),
        _ => false,
    };

    private static bool IsRightBarline(XElement element) =>
        element.Name.LocalName == "barline" && element.Attribute("location")?.Value != "left";

    private static bool LinesUp(RecognizedBar bar)
    {
        var rhythm = new BarRhythm(bar);
        return !bar.IsOverfull && !bar.IsShort && !bar.IsPickup && BarChord.ReadAll(bar, rhythm) is { } chords &&
            BarRhythmSearch.FindCheapest(chords, rhythm, MaximumCost)
                .Any(found => chords.Zip(found).All(pair => pair.First.FillsBar || pair.First.Written == pair.Second));
    }

    private static bool HasSameNotation(RecognizedBar[] bars, RecognizedBar[] other, int index) =>
        (bars[index].Beats, bars[index].BeatType) == (other[index].Beats, other[index].BeatType) &&
        ReadNotation(bars.Take(index)) == ReadNotation(other.Take(index)) &&
        ReadNotation(bars.Take(index + 1)) == ReadNotation(other.Take(index + 1));

    /// <summary>The clef and key of each staff and the octave shift in force after these bars.</summary>
    private static string ReadNotation(IEnumerable<RecognizedBar> bars)
    {
        var inForce = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var element in bars.SelectMany(bar => bar.Measure.Descendants()))
        {
            string name = element.Name.LocalName;
            string? number = element.Attribute("number")?.Value;
            switch (name)
            {
                case "clef":
                    inForce[$"clef {number ?? "1"}"] = element.Value;
                    break;
                case "key":
                    foreach (string staff in number is null ? ["1", "2"] : new[] { number })
                    {
                        inForce[$"key {staff}"] = element.Value;
                    }

                    break;
                case "octave-shift":
                    inForce[name] = element.Attribute("type")?.Value ?? string.Empty;
                    break;
            }
        }

        return string.Join('|', inForce);
    }
}
