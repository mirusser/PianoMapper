namespace PianoMapper.Server.Omr;

/// <summary>
/// Finds out what the characters of a PDF page are. A font gives them no reliable names, but the same character is always the
/// same symbol, so it is what Audiveris mostly recognized where it stands.
/// </summary>
internal static class PdfSymbolReader
{
    /// <summary>How far apart, in staff spaces, each edge of a character and of what Audiveris recognized there may be.</summary>
    private const double EdgeTolerance = 0.55;

    /// <summary>How many of the noteheads Audiveris is sure of must be characters for the page to print all its notes that way.</summary>
    private const double MinimumCoverage = 0.95;

    /// <summary>Audiveris gives nearly every printed notehead a better grade, and nearly every invented one a worse one.</summary>
    private const double SureGrade = 0.5;

    /// <returns>Every character of the page, named where it can be; none when its notes are not printed as characters.</returns>
    internal static IReadOnlyList<PrintedSymbol> Read(IReadOnlyList<PdfCharacter> characters, ProjectPage page)
    {
        double tolerance = EdgeTolerance * page.StaffSpace;
        ProjectSymbol[] known = [.. page.Symbols.Where(symbol => symbol.Shape.Length > 0 && symbol.Kind is not ("word" or "stem" or "ledger" or "slur"))];
        Dictionary<PdfCharacterKey, string> names = characters
            .GroupBy(character => character.Key)
            .Select(group => (group.Key, Shape: GetUsualShape([.. group], known, tolerance)))
            .Where(name => name.Shape is not null)
            .ToDictionary(name => name.Key, name => name.Shape!);
        foreach (PdfCharacterKey key in characters.Select(character => character.Key).Distinct().Where(key => !names.ContainsKey(key)).ToArray())
        {
            if (names.Keys.Where(key.HasOutlineOf).OrderBy(key.GetOutlineDistance).Select(name => names[name]).FirstOrDefault() is { } shape)
            {
                names.Add(key, shape);
            }
        }

        PrintedSymbol[] symbols = [.. characters.Select(character => new PrintedSymbol(names.GetValueOrDefault(character.Key), character.Box))];
        ProjectSymbol[] heads = [.. page.Symbols.Where(symbol => symbol.Kind == ProjectPage.HeadKind && symbol.Grade > SureGrade)];
        return heads.Count(head => symbols.Any(symbol => symbol.IsNotehead && GetEdgeDistance(symbol.Box, head.Box) < tolerance)) < MinimumCoverage * heads.Length
            ? []
            : symbols;
    }

    /// <returns>What Audiveris mostly recognized where the character stands, or null when it hardly recognized it.</returns>
    private static string? GetUsualShape(PdfCharacter[] occurrences, ProjectSymbol[] known, double tolerance)
    {
        var votes = occurrences
            .Select(character => known.Select(symbol => (symbol.Shape, Distance: GetEdgeDistance(symbol.Box, character.Box)))
                .Where(match => match.Distance < tolerance)
                .OrderBy(match => match.Distance)
                .Select(match => match.Shape)
                .FirstOrDefault())
            .OfType<string>()
            .CountBy(shape => shape)
            .OrderByDescending(count => count.Value)
            .ToArray();
        // Clefs are so large that nothing else is taken for one, but few, and Audiveris can miss most of them.
        return votes.Length > 0 && (votes[0].Value * 2 >= occurrences.Length || new PrintedSymbol(votes[0].Key, default).IsClef)
            ? votes[0].Key
            : null;
    }

    /// <returns>The distance between the edges that are furthest apart.</returns>
    private static double GetEdgeDistance(PageBox first, PageBox second) => Math.Max(
        Math.Max(Math.Abs(first.Left - second.Left), Math.Abs(first.Right - second.Right)),
        Math.Max(Math.Abs(first.Top - second.Top), Math.Abs(first.Bottom - second.Bottom)));
}
