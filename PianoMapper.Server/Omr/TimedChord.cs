using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>A chord or rest of a measure and when it sounds.</summary>
/// <param name="Notes">Its MusicXML notes, the one the others join first.</param>
/// <param name="Start">In divisions from the start of the bar.</param>
internal sealed record TimedChord(IReadOnlyList<XElement> Notes, int Staff, int Start, int End)
{
    /// <returns>The chords and rests of a measure in document order, grace notes aside.</returns>
    internal static List<TimedChord> ReadAll(XElement measure)
    {
        var chords = new List<TimedChord>();
        int cursor = 0;
        foreach (var element in measure.Elements())
        {
            int duration = RecognizedBar.ReadNumber(element, "duration") ?? 0;
            switch (element.Name.LocalName)
            {
                case "backup":
                    cursor -= duration;
                    break;
                case "forward":
                    cursor += duration;
                    break;
                case "note" when RecognizedBar.Children(element, "grace").Any():
                    break;
                case "note" when RecognizedBar.Children(element, "chord").Any() && chords.Count > 0:
                    chords[^1] = chords[^1] with { Notes = [.. chords[^1].Notes, element] };
                    break;
                case "note":
                    chords.Add(new TimedChord([element], RecognizedBar.ReadNumber(element, "staff") ?? 1, cursor, cursor + duration));
                    cursor += duration;
                    break;
            }
        }

        return chords;
    }
}
