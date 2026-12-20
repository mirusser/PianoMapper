using System.Globalization;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>
/// Reads a bar anew from the project file. Audiveris leaves the chords it finds no time for out of its MusicXML, and one
/// chord that is not printed can cause that for all that follow.
/// </summary>
internal static class BarRebuild
{
    /// <summary>How far a stem can be from the end of a beam that stops at it, in staff spaces.</summary>
    private const double StemTolerance = 0.5;

    private const int HalfTypeIndex = 1;
    private const int QuarterTypeIndex = 2;

    private static readonly string[] RestShapes =
    [
        "WHOLE_REST", "HALF_REST", "QUARTER_REST", "EIGHTH_REST", "ONE_16TH_REST", "ONE_32ND_REST", "ONE_64TH_REST", "ONE_128TH_REST",
    ];

    /// <param name="recognized">The bar as it is in the MusicXML.</param>
    /// <param name="isInvented">Whether nothing is printed where a notehead was read.</param>
    /// <param name="find">The printed note of a notehead.</param>
    /// <returns>The chords of the bar with the rhythm that fits them, or null when none does.</returns>
    internal static BarRebuildResult? Find(
        PlacedBar bar, RecognizedBar recognized, Predicate<ProjectSymbol> isInvented, Func<ProjectSymbol, PrintedNote?> find)
    {
        var rhythm = new BarRhythm(recognized);
        if (BarChord.ReadAll(recognized, rhythm) is not { } written ||
            ReadChords(bar, written, isInvented, find) is not { } chords)
        {
            return null;
        }

        BarChord[] found = [.. chords.Select(chord => chord.Written)];
        return BarRhythmSearch.FindRepair(found, rhythm) is { } rhythms ? new BarRebuildResult(found, rhythms, rhythm) : null;
    }

    private static List<(ProjectChord? Source, BarChord Written)>? ReadChords(
        PlacedBar bar, BarChord[] written, Predicate<ProjectSymbol> isInvented, Func<ProjectSymbol, PrintedNote?> find)
    {
        var chords = new List<(ProjectChord? Source, BarChord Written)>();
        Dictionary<XElement, ProjectSymbol> heads = bar.Notes.ToDictionary(note => note.Element, note => note.Head);
        HashSet<int> staves = [.. written
            .Where(chord => chord.Notes.All(note => heads.TryGetValue(note, out var head) && isInvented(head))).Select(chord => chord.Staff)];
        foreach (var chord in written)
        {
            ProjectChord? source = chord.FillsBar ? null : FindSource(bar, chord, heads);
            XElement[] notes = [.. chord.Notes.Where(note => !heads.TryGetValue(note, out var head) || !isInvented(head))];
            if ((source is null && !chord.FillsBar) || chord.Notes.Except(notes).Any(IsStartOrEnd))
            {
                // It cannot be told which chord of the page it is, or a slur or tie would lose its end.
                return null;
            }

            if (notes.Length > 0)
            {
                // A single note that Audiveris joined with an invented one into a tuplet is in none.
                bool isInTuplet = source?.Beams.Count > 0 || !staves.Contains(chord.Staff);
                chords.Add((source, chord with { Notes = notes, Written = isInTuplet ? chord.Written : chord.Written with { ActualNotes = 1, NormalNotes = 1 } }));
            }
        }

        foreach (var chord in bar.Bar.Chords.Where(chord => !chord.IsTimed))
        {
            PrintedNote?[] notes = [.. chord.Symbols.Where(symbol => !chord.IsRest && !isInvented(symbol)).Select(find)];
            if (notes.Any(note => note?.Key is null) || (chord.IsRest && GetTypeIndex(bar, chord) < 0))
            {
                return null;
            }

            if (chord.IsRest || notes.Length > 0)
            {
                chords.Add((chord, Create(bar, chord, notes!)));
            }
        }

        return GroupBeams(bar, chords);
    }

    /// <summary>Whether a tie, slur or other line has an end at the note.</summary>
    private static bool IsStartOrEnd(XElement note) =>
        note.Descendants().Any(element => element.Name.LocalName is "tied" or "slur" or "glissando" or "slide" or "wavy-line");

    private static ProjectChord? FindSource(PlacedBar bar, BarChord chord, Dictionary<XElement, ProjectSymbol> heads)
    {
        if (RecognizedBar.Children(chord.Notes[0], "rest").Any())
        {
            double x = bar.GetX(chord.Notes[0])!.Value;
            return bar.Bar.Chords
                .Where(candidate => candidate is { IsTimed: true, IsRest: true } && GetStaff(bar, candidate) == chord.Staff)
                .MinBy(candidate => Math.Abs(candidate.Symbols[0].Box.Left - x));
        }

        HashSet<string> own = [.. chord.Notes.Where(heads.ContainsKey).Select(note => heads[note].Id)];
        return bar.Bar.Chords.FirstOrDefault(candidate => candidate.IsTimed && own.SetEquals(candidate.Symbols.Select(symbol => symbol.Id)));
    }

    private static BarChord Create(PlacedBar bar, ProjectChord chord, PrintedNote[] notes)
    {
        int type = GetTypeIndex(bar, chord);
        string voice = GetStaff(bar, chord).ToString(CultureInfo.InvariantCulture);
        XNamespace ns = bar.Measure.Name.Namespace;
        XElement[] elements = chord.IsRest
            ? [new XElement(ns + "note", new XAttribute("default-x", bar.ToTenths(chord.Symbols[0].Box.Left)), new XElement(ns + "rest"), new XElement(ns + "staff", GetStaff(bar, chord)))]
            : MusicXmlNote.CreateChord(bar, notes, 0, voice, BarRhythm.Types[type], chord.Dots, chord.HasStemUp);
        return new BarChord(elements, GetStaff(bar, chord), voice, BarChord.GetColumn(elements), null, new ChordRhythm(0, type, chord.Dots, 1, 1));
    }

    internal static int GetTypeIndex(PlacedBar bar, ProjectChord chord) => chord.IsRest
        ? Array.IndexOf(RestShapes, chord.Symbols[0].Shape)
        : chord.Symbols[0].Shape switch
        {
            PrintedSymbol.WholeNotehead => 0,
            PrintedSymbol.VoidNotehead => HalfTypeIndex,
            _ => Math.Min(BarRhythm.Types.Length - 1, QuarterTypeIndex + Math.Max(chord.Flags, CountBeams(chord, bar.Page.StaffSpace))),
        };

    /// <summary>A stem in the middle of a beam can reach two beams on the same level, one on each side.</summary>
    private static int CountBeams(ProjectChord chord, double staffSpace)
    {
        double stem = chord.HasStemUp == true
            ? chord.Symbols.Max(head => head.Box.Right)
            : chord.Symbols.Min(head => head.Box.Left);
        return Math.Max(
            chord.Beams.Count(beam => beam.Box.Left < stem - (StemTolerance * staffSpace)),
            chord.Beams.Count(beam => beam.Box.Right > stem + (StemTolerance * staffSpace)));
    }

    private static int GetStaff(PlacedBar bar, ProjectChord chord) =>
        bar.Bar.Staves.First(staff => staff.Id == chord.Staff).Number;

    /// <summary>The chords that share a beam belong together.</summary>
    private static List<(ProjectChord? Source, BarChord Written)> GroupBeams(
        PlacedBar bar, List<(ProjectChord? Source, BarChord Written)> chords)
    {
        var groups = new Dictionary<string, int>();
        (ProjectChord? Source, BarChord Written)[] ordered =
            [.. chords.OrderBy(chord => chord.Written.Staff).ThenBy(chord => chord.Source?.Symbols[0].Box.Left ?? bar.Bar.Left)];
        int?[] group = new int?[ordered.Length];
        for (int index = 0; index < ordered.Length; index++)
        {
            string[] beams = [.. (ordered[index].Source?.Beams ?? []).Select(beam => $"{ordered[index].Written.Staff} {beam.Id}")];
            if (beams.Length > 0)
            {
                group[index] = beams.Where(groups.ContainsKey).Select(beam => (int?)groups[beam]).FirstOrDefault() ?? index;
                foreach (string beam in beams)
                {
                    groups[beam] = group[index]!.Value;
                }
            }
        }

        return [.. ordered.Select((chord, index) =>
            (chord.Source, chord.Written with { BeamGroup = group.Count(other => other == group[index]) > 1 ? group[index] : null }))];
    }
}
