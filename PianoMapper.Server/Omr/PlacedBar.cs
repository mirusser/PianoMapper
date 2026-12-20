using System.Globalization;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>A MusicXML measure together with the bar of the page it was read from.</summary>
/// <param name="Notes">The notes of the measure that stand at a notehead Audiveris recognized, from left to right.</param>
internal sealed record PlacedBar(XElement Measure, ProjectPage Page, ProjectBar Bar, IReadOnlyList<PlacedNote> Notes)
{
    /// <summary>How far apart, in staff spaces, a note and its notehead may be; Audiveris rounds and scans are not straight.</summary>
    private const double PlaceTolerance = 0.5;

    private const double TenthsPerStaffSpace = 10;

    internal static PlacedBar Create(XElement measure, ProjectPage page, ProjectBar bar)
    {
        var notes = new List<PlacedNote>();
        foreach (var staff in bar.Staves)
        {
            ProjectSymbol[] heads = [.. bar.Chords.Where(chord => chord is { IsTimed: true, IsRest: false })
                .SelectMany(chord => chord.Symbols).Where(head => head.Staff == staff.Id)];
            foreach (var column in GetColumns(measure, staff, page, bar))
            {
                double tolerance = PlaceTolerance * page.StaffSpace;
                ProjectSymbol[] matches = [.. heads
                    .Where(head => head.Box.Left > column[0].X - tolerance && head.Box.Left < column[^1].X + tolerance)
                    .OrderByDescending(head => head.Box.CenterY)];
                if (matches.Length == column.Count)
                {
                    notes.AddRange(column.OrderBy(note => note.Key)
                        .Zip(matches, (note, head) => new PlacedNote(note.Element, staff, head)));
                }
            }
        }

        return new PlacedBar(measure, page, bar, [.. notes.OrderBy(note => note.Head.Box.Left)]);
    }

    /// <returns>Where the note or rest is printed, in pixels from the left of the page, or null when it does not say.</returns>
    internal double? GetX(XElement note) => GetX(note, Page, Bar);

    /// <returns>The <c>default-x</c> of something printed there.</returns>
    internal double ToTenths(double x) => Math.Round((x - Bar.Left) * TenthsPerStaffSpace / Page.Unit);

    private static double? GetX(XElement note, ProjectPage page, ProjectBar bar) =>
        double.TryParse(note.Attribute("default-x")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double tenths)
            ? bar.Left + (tenths * page.Unit / TenthsPerStaffSpace)
            : null;

    /// <summary>The notes of one staff, those that stand above each other together.</summary>
    private static List<List<(XElement Element, double X, int Key)>> GetColumns(
        XElement measure, ProjectStaff staff, ProjectPage page, ProjectBar bar)
    {
        var columns = new List<List<(XElement Element, double X, int Key)>>();
        foreach (var note in RecognizedBar.Children(measure, "note")
                     .Where(note => (RecognizedBar.ReadNumber(note, "staff") ?? 1) == staff.Number)
                     .Select(note => (Element: note, X: GetX(note, page, bar), Pitch: MusicXmlPitch.Read(note)))
                     .Where(note => note is { X: not null, Pitch: not null })
                     .Select(note => (note.Element, X: note.X!.Value, note.Pitch!.Value.Key))
                     .OrderBy(note => note.X))
        {
            if (columns.Count > 0 && note.X - columns[^1][^1].X < PlaceTolerance * page.StaffSpace)
            {
                columns[^1].Add(note);
            }
            else
            {
                columns.Add([note]);
            }
        }

        return columns;
    }
}
