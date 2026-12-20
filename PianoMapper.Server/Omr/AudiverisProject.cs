using System.Globalization;
using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>
/// The project file (<c>.omr</c>) Audiveris writes next to its MusicXML. It holds every symbol it recognized with its place
/// on the page, also those it left out of the MusicXML.
/// </summary>
internal sealed class AudiverisProject : IDisposable
{
    /// <summary>The densest test page takes 4 MB.</summary>
    private const int MaximumPageXmlBytes = 32 * 1024 * 1024;

    private const int MaximumImageBytes = 32 * 1024 * 1024;
    private const int StaffLines = 5;

    private readonly ZipArchive archive;
    private readonly ZipArchiveEntry[] pages;

    internal AudiverisProject(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        archive = new ZipArchive(new MemoryStream(content, writable: false), ZipArchiveMode.Read);
        pages = [.. archive.Entries
            .Select(entry => (Entry: entry, Number: ReadPageNumber(entry.FullName)))
            .Where(page => page.Number is not null)
            .OrderBy(page => page.Number)
            .Select(page => page.Entry)];
    }

    internal int PageCount => pages.Length;

    public void Dispose() => archive.Dispose();

    /// <returns>The number of the page in the PDF or image, counted from 1.</returns>
    internal int GetPageNumber(int index) => ReadPageNumber(pages[index].FullName)!.Value;

    internal IReadOnlyList<ProjectSystemLayout> ReadLayout(int index)
    {
        XElement sheet = ParseXml(ReadBounded(pages[index], MaximumPageXmlBytes)).Root!;
        return [.. sheet.Descendants("system").Select(system =>
        {
            XElement[] parts = [.. system.Elements("part")];
            return new ProjectSystemLayout(
                [.. parts.Select(part => part.Attribute("id")?.Value ?? string.Empty)],
                [.. system.Elements("stack").Select(stack => stack.Attribute("id")?.Value ?? string.Empty)],
                parts.Sum(part => part.Elements("staff").Count()),
                CanJoin(system, parts));
        })];
    }

    internal ProjectPage ReadPage(int index)
    {
        ZipArchiveEntry entry = pages[index];
        XElement sheet = ParseXml(ReadBounded(entry, MaximumPageXmlBytes)).Root!;
        XElement picture = GetChild(sheet, "picture");
        XElement interline = GetChild(GetChild(sheet, "scale"), "interline");
        XElement[] systems = [.. sheet.Descendants("system")];
        var symbols = new List<ProjectSymbol>();
        var bars = new List<ProjectBar>();
        foreach (var system in systems)
        {
            ReadSystem(system, symbols, bars);
        }

        ZipArchiveEntry? image = archive.GetEntry(entry.FullName[..(entry.FullName.LastIndexOf('/') + 1)] + "BINARY.png");
        return new ProjectPage(
            ReadInteger(picture, "width"),
            ReadInteger(picture, "height"),
            ReadInteger(interline, "main"),
            bars.Count == 0 ? ReadInteger(interline, "main") : GetStaffSpace(bars[0].Staves[0]),
            bars,
            symbols,
            image is null ? null : ReadBounded(image, MaximumImageBytes));
    }

    private static double GetStaffSpace(ProjectStaff staff) =>
        (staff.GetBottom(staff.TopLine[0].X) - staff.GetTop(staff.TopLine[0].X)) / (StaffLines - 1);

    private static void ReadSystem(XElement system, List<ProjectSymbol> pageSymbols, List<ProjectBar> pageBars)
    {
        XElement[] parts = [.. system.Elements("part")];
        if (parts.Length != 1 && !CanJoin(system, parts))
        {
            throw new InvalidDataException("The Audiveris project has a system with several instruments.");
        }

        ProjectStaff[] staves = [.. parts.SelectMany(part => part.Elements("staff"))
            .Where(staff => staff.Attribute("id") is not null)
            .Select((staff, index) => ReadStaff(staff, index + 1))];
        XElement graph = GetChild(system, "sig");
        Dictionary<string, ProjectSymbol> symbols = GetChild(graph, "inters").Elements()
            .Select(ReadSymbol).OfType<ProjectSymbol>().ToDictionary(symbol => symbol.Id);
        staves = [.. staves.Select(staff => MeasureLedgerSteps(staff, symbols.Values))];
        ILookup<(string Id, string Kind), string> links = ReadLinks(graph);
        XElement[] stacks = [.. system.Elements("stack")];
        XElement[][] measures = [.. parts.Select(part => part.Elements("measure").ToArray())];
        if (measures.Any(own => stacks.Length != own.Length) || staves.Length == 0)
        {
            throw new InvalidDataException("The Audiveris project has bars without a place on the page.");
        }

        foreach (var (index, stack) in stacks.Index())
        {
            ProjectChord[] chords = [.. measures.SelectMany(own => ReadChords(own[index], symbols, links))];
            // Where a clef, key or meter after the last barline announces the next line stands a bar of its own.
            if (chords.Length > 0)
            {
                pageBars.Add(new ProjectBar(ReadInteger(stack, "left"), ReadInteger(stack, "right"), staves, chords));
            }
        }

        pageSymbols.AddRange(symbols.Values);
    }

    /// <summary>A split system must have the same two horizontal staff extents and actual barline locations.</summary>
    private static bool CanJoin(XElement system, XElement[] parts)
    {
        if (parts.Length != 2 || parts.Any(part => part.Elements("staff").Count() != 1))
        {
            return false;
        }

        ProjectStaff upper = ReadStaff(parts[0].Element("staff")!, 1);
        ProjectStaff lower = ReadStaff(parts[1].Element("staff")!, 2);
        double space = GetStaffSpace(upper);
        if (space <= 0 || upper.Id == lower.Id || Math.Abs(GetStaffSpace(lower) - space) > space * 0.3 ||
            upper.GetBottom(upper.TopLine[0].X) >= lower.GetTop(lower.TopLine[0].X) ||
            Math.Abs(upper.TopLine[0].X - lower.TopLine[0].X) > space ||
            Math.Abs(upper.TopLine[^1].X - lower.TopLine[^1].X) > space)
        {
            return false;
        }

        XElement[] stacks = [.. system.Elements("stack")];
        XElement[] first = [.. parts[0].Elements("measure")];
        XElement[] second = [.. parts[1].Elements("measure")];
        if (stacks.Length == 0 || first.Length != stacks.Length || second.Length != stacks.Length)
        {
            return false;
        }

        Dictionary<string, ProjectSymbol> barlines = GetChild(GetChild(system, "sig"), "inters").Elements("staff-barline")
            .Select(ReadSymbol).OfType<ProjectSymbol>().ToDictionary(symbol => symbol.Id);
        return stacks.Index().All(item => item.Item.Attribute("id") is { } id &&
            first[item.Index].Attribute("id")?.Value == id.Value && second[item.Index].Attribute("id")?.Value == id.Value &&
            AlignedRightBarlines(first[item.Index], second[item.Index]));

        bool AlignedRightBarlines(XElement a, XElement b)
        {
            string? firstId = a.Element("right-barline")?.Element("staff-barlines")?.Value.Trim();
            string? secondId = b.Element("right-barline")?.Element("staff-barlines")?.Value.Trim();
            return firstId is not null && secondId is not null && barlines.TryGetValue(firstId, out var firstLine) &&
                barlines.TryGetValue(secondId, out var secondLine) && firstLine.Staff == upper.Id && secondLine.Staff == lower.Id &&
                Math.Abs(firstLine.Box.CenterX - secondLine.Box.CenterX) <= space;
        }
    }

    private static ProjectStaff ReadStaff(XElement staff, int number)
    {
        (double X, double Y)[][] lines = [.. GetChild(staff, "lines").Elements("line")
            .Select(line => line.Descendants("point")
                .Select(point => (ReadNumber(point, "x"), ReadNumber(point, "y"))).ToArray())];
        if (lines.Length != StaffLines || lines.Any(line => line.Length == 0))
        {
            throw new InvalidDataException("The Audiveris project has a staff without its five lines.");
        }

        return new ProjectStaff(staff.Attribute("id")!.Value, number, lines[0], lines[^1]);
    }

    /// <summary>Measures from the notes that were read how far apart their ledger lines stand.</summary>
    private static ProjectStaff MeasureLedgerSteps(ProjectStaff staff, IEnumerable<ProjectSymbol> symbols)
    {
        var above = new List<double>();
        var below = new List<double>();
        foreach (var head in symbols.Where(symbol => symbol.Kind == ProjectPage.HeadKind && symbol.Staff == staff.Id && symbol.Pitch is not null))
        {
            // Audiveris counts down from the middle line.
            double steps = Math.Abs(head.Pitch!.Value) - (ProjectStaff.TopLinePosition / 2);
            if (steps > 0)
            {
                (head.Pitch < 0 ? above : below).Add(head.Pitch < 0
                    ? (staff.GetTop(head.Box.CenterX) - head.Box.CenterY) / steps
                    : (head.Box.CenterY - staff.GetBottom(head.Box.CenterX)) / steps);
            }
        }

        return staff with
        {
            StepAbove = GetMedian(above) ?? staff.StepAbove,
            StepBelow = GetMedian(below) ?? staff.StepBelow,
        };
    }

    private static double? GetMedian(List<double> values)
    {
        values.Sort();
        return values.Count == 0 ? null : values[values.Count / 2];
    }

    private static ProjectSymbol? ReadSymbol(XElement symbol) =>
        symbol.Attribute("id") is { } id && symbol.Element("bounds") is { } bounds
            ? new ProjectSymbol(
                id.Value,
                symbol.Name.LocalName,
                symbol.Attribute("shape")?.Value ?? string.Empty,
                symbol.Attribute("staff")?.Value,
                symbol.Attribute("pitch") is null ? null : ReadNumber(symbol, "pitch"),
                symbol.Attribute("grade") is null ? 1 : ReadNumber(symbol, "grade"),
                new PageBox(ReadNumber(bounds, "x"), ReadNumber(bounds, "y"), ReadNumber(bounds, "w"), ReadNumber(bounds, "h")))
            : null;

    /// <summary>The symbols linked to each symbol, in both directions, by the kind of the link.</summary>
    private static ILookup<(string Id, string Kind), string> ReadLinks(XElement graph) =>
        (graph.Element("relations")?.Elements("relation") ?? [])
            .Where(relation => relation.HasElements)
            .Select(relation => (
                Source: relation.Attribute("source")?.Value ?? string.Empty,
                Target: relation.Attribute("target")?.Value ?? string.Empty,
                Kind: relation.Elements().First().Name.LocalName))
            .SelectMany(link => new[] { (Key: (link.Source, link.Kind), Other: link.Target), (Key: (link.Target, link.Kind), Other: link.Source) })
            .ToLookup(link => link.Key, link => link.Other);

    private static ProjectChord[] ReadChords(
        XElement measure, Dictionary<string, ProjectSymbol> symbols, ILookup<(string Id, string Kind), string> links)
    {
        var timed = measure.Elements("voice").Descendants()
            .SelectMany(element => new[] { element.Attribute("chord")?.Value, element.HasElements ? null : element.Value.Trim() })
            .OfType<string>().ToHashSet();
        var chords = new List<ProjectChord>();
        foreach (string id in measure.Elements()
                     .Where(element => element.Name.LocalName is "head-chords" or "rest-chords" or "whole-rest-chords")
                     .SelectMany(element => element.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
        {
            ProjectSymbol[] content = [.. Follow(id, "containment")
                .Where(symbol => symbol.Kind is ProjectPage.HeadKind or ProjectPage.RestKind)];
            // Audiveris gives not every chord a staff, but every head and rest.
            if (content.Select(symbol => symbol.Staff).FirstOrDefault() is not { } staff)
            {
                continue;
            }

            ProjectSymbol? stem = Follow(id, "chord-stem").FirstOrDefault();
            chords.Add(new ProjectChord(
                id,
                staff,
                content,
                stem is null ? [] : [.. Follow(stem.Id, "beam-stem")],
                stem is null ? 0 : Follow(stem.Id, "flag-stem").Select(flag => CountFlags(flag.Shape)).FirstOrDefault(),
                content.Max(symbol => CountDots(symbol.Id)),
                timed.Contains(id),
                stem is null ? null : stem.Box.CenterY < content.Average(symbol => symbol.Box.CenterY)));
        }

        return [.. chords];

        IEnumerable<ProjectSymbol> Follow(string from, string kind) =>
            links[(from, kind)].Distinct().Select(symbols.GetValueOrDefault).OfType<ProjectSymbol>();

        int CountDots(string head)
        {
            ProjectSymbol[] dots = [.. Follow(head, "augmentation")];
            return dots.Length == 0 ? 0 : 1 + dots.Max(dot => Follow(dot.Id, "double-dot").Count());
        }
    }

    /// <summary>The number in FLAG_2 or FLAG_2_DOWN.</summary>
    private static int CountFlags(string shape) =>
        shape.Split('_') is [_, var count, ..] && int.TryParse(count, CultureInfo.InvariantCulture, out int flags) ? flags : 0;

    /// <returns>The N of <c>sheet#N/sheet#N.xml</c>, or null for another file.</returns>
    private static int? ReadPageNumber(string path) =>
        path.Split('/') is [var folder, var file] && file == folder + ".xml" && folder.Split('#') is ["sheet", var number] &&
        int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out int page)
            ? page
            : null;

    private static XElement GetChild(XElement parent, string name) =>
        parent.Element(name) ?? throw new InvalidDataException($"The Audiveris project has no '{name}' in a '{parent.Name.LocalName}'.");

    private static int ReadInteger(XElement element, string attribute) => (int)ReadNumber(element, attribute);

    private static double ReadNumber(XElement element, string attribute) =>
        double.TryParse(element.Attribute(attribute)?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) &&
        double.IsFinite(number)
            ? number
            : throw new InvalidDataException($"The Audiveris project has an invalid '{attribute}' in a '{element.Name.LocalName}'.");

    private static byte[] ReadBounded(ZipArchiveEntry entry, int limit)
    {
        using var input = entry.Open();
        using var output = new MemoryStream();
        byte[] buffer = new byte[81920];
        int count;
        while ((count = input.Read(buffer)) != 0)
        {
            if (output.Length + count > limit)
            {
                throw new InvalidDataException("The Audiveris project exceeds its expanded size limit.");
            }

            output.Write(buffer, 0, count);
        }

        return output.ToArray();
    }

    private static XDocument ParseXml(byte[] content)
    {
        using var stream = new MemoryStream(content, writable: false);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaximumPageXmlBytes,
        });
        return XDocument.Load(reader);
    }
}
