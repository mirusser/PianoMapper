using System.Globalization;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>Rejoins a piano system recognized as two separate parts when the remaining systems establish a single grand staff.</summary>
internal static class AudiverisGrandStaffRepair
{
    internal static AudiverisReading? TryJoin(AudiverisReading reading, IReadOnlyList<ProjectSystemLayout> layout)
    {
        if (layout.Any(system => system.StaffCount != 2 || (system.PartIds.Count != 1 && !system.HasAlignedParts))) return null;
        string[] grandIds = [.. layout.Where(system => system.PartIds.Count == 1).SelectMany(system => system.PartIds).Distinct()];
        ProjectSystemLayout[] split = [.. layout.Where(system => system.PartIds.Count == 2)];
        if (grandIds.Length != 1 || split.Length == 0 || split.Any(system => !system.PartIds.SequenceEqual(split[0].PartIds))) return null;

        string grandId = "P" + grandIds[0];
        string upperId = "P" + split[0].PartIds[0];
        string lowerId = "P" + split[0].PartIds[1];
        if (new[] { grandId, upperId, lowerId }.Distinct().Count() != 3) return null;

        var archive = MusicXmlArchive.Open(reading.CompressedMusicXml);
        XElement root = archive.Score.Root!;
        XElement[] parts = [.. root.Elements("part")];
        if (parts.Length != 3 || parts.Any(part => part.Attribute("id") is null)) return null;
        var byId = parts.ToDictionary(part => part.Attribute("id")!.Value, StringComparer.Ordinal);
        if (!byId.TryGetValue(grandId, out XElement? grand) || !byId.TryGetValue(upperId, out XElement? upper) ||
            !byId.TryGetValue(lowerId, out XElement? lower)) return null;

        string[] numbers = [.. layout.SelectMany(system => system.MeasureNumbers)];
        XElement[] grandBars = [.. grand.Elements("measure")];
        XElement[] upperBars = [.. upper.Elements("measure")];
        XElement[] lowerBars = [.. lower.Elements("measure")];
        if (numbers.Distinct().Count() != numbers.Length || new[] { grandBars, upperBars, lowerBars }.Any(bars =>
                !bars.Select(bar => bar.Attribute("number")?.Value).SequenceEqual(numbers))) return null;

        var splitNumbers = split.SelectMany(system => system.MeasureNumbers).ToHashSet(StringComparer.Ordinal);
        var grandState = new Notation();
        var upperState = new Notation();
        var lowerState = new Notation();
        var changed = new List<int>();
        for (int i = 0; i < numbers.Length; i++)
        {
            XElement a = grandBars[i];
            XElement b = upperBars[i];
            XElement c = lowerBars[i];
            grandState.Read(a);
            upperState.Read(b);
            lowerState.Read(c);
            if (!splitNumbers.Contains(numbers[i]))
            {
                if (!IsPlaceholder(b) || !IsPlaceholder(c)) return null;
                continue;
            }

            if (!IsPlaceholder(a) || !grandState.AgreesWith(upperState, 1) || !grandState.AgreesWith(lowerState, 2) ||
                HasUnsupportedAttributes(a) || HasUnsupportedAttributes(b) || HasUnsupportedAttributes(c) || !TryCombine(a, b, c)) return null;
            changed.Add(i + 1);
        }

        upper.Remove();
        lower.Remove();
        root.Element("part-list")?.Elements("score-part").Where(part => part.Attribute("id")?.Value != grandId).Remove();
        root.Element("part-list")?.Elements("part-group").Remove();
        SuspectMeasures.Write(archive.Score, changed);
        return reading with { CompressedMusicXml = archive.Save() };
    }

    private static bool IsPlaceholder(XElement measure) => measure.Elements("note").All(note => note.Element("rest")?.Attribute("measure")?.Value == "yes") &&
        measure.Elements().All(element => element.Name.LocalName is "print" or "attributes" or "note" or "backup" or "forward");

    private static bool HasUnsupportedAttributes(XElement measure) => measure.Elements("attributes").Any(attributes =>
        attributes.ElementsBeforeSelf().Any(element => element.Name.LocalName is "note" or "forward" or "backup") ||
        attributes.Elements().Any(element => element.Name.LocalName is not ("divisions" or "key" or "time" or "clef" or "staves" or "staff-details")));

    private static bool TryCombine(XElement grand, XElement upper, XElement lower)
    {
        XElement[] upperLines = [.. upper.Elements("barline")];
        XElement[] lowerLines = [.. lower.Elements("barline")];
        if (upperLines.Length > 0 && lowerLines.Length > 0 &&
            !upperLines.Select(LineNotation).SequenceEqual(lowerLines.Select(LineNotation))) return false;

        XElement[] top = Content(upper, 1);
        XElement[] bottom = Content(lower, 2);
        int cursor = 0;
        foreach (XElement element in top)
        {
            int duration = RecognizedBar.ReadNumber(element, "duration") ?? 0;
            cursor += element.Name.LocalName switch
            {
                "backup" => -duration,
                "forward" => duration,
                "note" when element.Element("chord") is null && element.Element("grace") is null => duration,
                _ => 0,
            };
            if (cursor < 0) return false;
        }

        grand.Elements().Where(element => element.Name.LocalName is not ("print" or "attributes")).Remove();
        grand.Descendants("staff-details").Remove();
        XElement[] lines = upperLines.Length > 0 ? upperLines : lowerLines;
        grand.Add(lines.Where(line => line.Attribute("location")?.Value == "left").Select(line => new XElement(line)), top);
        if (cursor > 0) grand.Add(new XElement("backup", new XElement("duration", cursor)));
        grand.Add(bottom, lines.Where(line => line.Attribute("location")?.Value != "left").Select(line => new XElement(line)));
        return true;
    }

    private static string LineNotation(XElement line) => $"{line.Attribute("location")?.Value}:{string.Join(',', line.Elements().Select(element => element.ToString(SaveOptions.DisableFormatting)))}";

    private static XElement[] Content(XElement measure, int staff) => [.. measure.Elements()
        .Where(element => element.Name.LocalName is not ("print" or "attributes" or "barline"))
        .Select(element => OnStaff(new XElement(element), staff))];

    private static XElement OnStaff(XElement element, int staff)
    {
        if (element.Name.LocalName is "note" or "direction" or "harmony" or "forward")
        {
            element.Element("staff")?.Remove();
            var label = new XElement("staff", staff);
            XElement? following = element.Elements().FirstOrDefault(child => child.Name.LocalName is "beam" or "notations" or "lyric" or "sound");
            if (following is null) element.Add(label);
            else following.AddBeforeSelf(label);
            if (staff == 2 && element.Element("voice") is { } voice && int.TryParse(voice.Value, out int number) && number <= 4)
            {
                voice.Value = (number + 4).ToString(CultureInfo.InvariantCulture);
            }
        }

        return element;
    }

    private sealed class Notation
    {
        private int divisions = 1;
        private string meter = "4/4";
        private readonly Dictionary<int, string> keys = [];
        private readonly Dictionary<int, string> clefs = [];

        internal void Read(XElement measure)
        {
            foreach (XElement attributes in measure.Elements("attributes"))
            {
                divisions = RecognizedBar.ReadNumber(attributes, "divisions") ?? divisions;
                if (attributes.Element("time") is { } time) meter = string.Join('/', time.Elements().Select(element => element.Value.Trim()));
                foreach (XElement key in attributes.Elements("key"))
                {
                    string value = string.Join('|', key.Elements().Select(element => element.Value.Trim()));
                    foreach (int number in (int?)key.Attribute("number") is { } own ? new[] { own } : new[] { 1, 2 }) keys[number] = value;
                }
                foreach (XElement clef in attributes.Elements("clef"))
                {
                    int number = (int?)clef.Attribute("number") ?? 1;
                    clefs[number] = string.Join('|', clef.Elements().Select(element => element.Value.Trim()));
                }
            }
        }

        internal bool AgreesWith(Notation other, int staff) => divisions == other.divisions && meter == other.meter &&
            keys.GetValueOrDefault(staff, "0") == other.keys.GetValueOrDefault(1, "0") &&
            clefs.TryGetValue(staff, out string? clef) && other.clefs.TryGetValue(1, out string? own) && clef == own;
    }
}
