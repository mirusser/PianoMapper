using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>Writes printed notes that a reading lacks as MusicXML notes.</summary>
internal static class MusicXmlNote
{
    /// <param name="bar">The bar the notes are printed in.</param>
    /// <param name="chord">The notes; each needs a pitch.</param>
    /// <param name="duration">In divisions.</param>
    /// <param name="hasStemUp">Where its stem points, or null when that is not known.</param>
    internal static XElement[] CreateChord(
        PlacedBar bar, IEnumerable<PrintedNote> chord, int duration, string voice, string type, int dots, bool? hasStemUp)
    {
        XNamespace ns = bar.Measure.Name.Namespace;
        return [.. chord.DistinctBy(note => note.Key).OrderBy(note => note.Key).Select((note, index) => new XElement(
            ns + "note",
            new XAttribute("default-x", bar.ToTenths(note.Symbol.Box.Left)),
            index > 0 ? new XElement(ns + "chord") : null,
            MusicXmlPitch.Create(ns, note.Key!.Value, note.Alter),
            new XElement(ns + "duration", duration),
            new XElement(ns + "voice", voice),
            new XElement(ns + "type", type),
            Enumerable.Range(0, dots).Select(_ => new XElement(ns + "dot")),
            CreateAccidental(ns, note.Accidental),
            hasStemUp is null ? null : new XElement(ns + "stem", hasStemUp.Value ? "up" : "down"),
            new XElement(ns + "staff", note.Staff.Number)))];
    }

    internal static XElement? CreateAccidental(XNamespace ns, PrintedSymbol? accidental) =>
        accidental?.Alteration switch
        {
            1 => new XElement(ns + "accidental", "sharp"),
            -1 => new XElement(ns + "accidental", "flat"),
            0 => new XElement(ns + "accidental", "natural"),
            2 => new XElement(ns + "accidental", "double-sharp"),
            -2 => new XElement(ns + "accidental", "flat-flat"),
            _ => null,
        };
}
