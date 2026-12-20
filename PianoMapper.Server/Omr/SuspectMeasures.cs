using System.Globalization;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>
/// The list of measures worth checking that a score carries in its own MusicXML, because they were repaired or do not match
/// their page, and nothing in the score tells.
/// </summary>
internal static class SuspectMeasures
{
    private const string FieldName = "suspect-measures";

    /// <param name="positions">The 1-based positions of the measures.</param>
    internal static void Write(XDocument score, IEnumerable<int> positions)
        => WriteField(score, FieldName, string.Join(' ', positions.Union(Read(score)).Order()));

    internal static void WriteField(XDocument score, string name, string value)
    {
        XElement root = score.Root!;
        XNamespace ns = root.Name.Namespace;
        XElement? identification = Find(root, "identification");
        if (identification is null)
        {
            identification = new XElement(ns + "identification");
            root.Elements().First(element => element.Name.LocalName is "defaults" or "credit" or "part-list").AddBeforeSelf(identification);
        }

        XElement? miscellaneous = Find(identification, "miscellaneous");
        if (miscellaneous is null)
        {
            miscellaneous = new XElement(ns + "miscellaneous");
            identification.Add(miscellaneous);
        }

        miscellaneous.Elements().Where(element => element.Name.LocalName == "miscellaneous-field" && element.Attribute("name")?.Value == name).Remove();
        miscellaneous.Add(new XElement(ns + "miscellaneous-field", new XAttribute("name", name), value));
    }

    /// <returns>The 1-based positions of the measures, in order.</returns>
    internal static int[] Read(XDocument score) =>
        [.. score.Descendants()
            .Where(element => element.Name.LocalName == "miscellaneous-field" && element.Attribute("name")?.Value == FieldName)
            .SelectMany(field => field.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Select(position => int.Parse(position, CultureInfo.InvariantCulture))];

    private static XElement? Find(XElement parent, string name) =>
        parent.Elements().FirstOrDefault(element => element.Name.LocalName == name);
}
