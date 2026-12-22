using System.Globalization;

namespace PianoMapper.Web.Components;

/// <summary>
/// The outlines traced for the grand staff canvas. Their one source is the canvas's own scripts, which are embedded in this
/// assembly as well: each holds one array of x, y pairs, <c>export const …Outline = [ … ];</c>.
/// </summary>
internal static class CanvasOutline
{
    /// <summary>The brace in front of a grand staff, one unit high.</summary>
    internal static StaffGlyph Brace { get; } = Read("grand-staff-brace.js");

    /// <summary>
    /// The flag of an eighth note whose stem goes up, in staff spaces: right of the stem, from the stem's end down.
    /// </summary>
    internal static StaffGlyph Flag { get; } = Read("grand-staff-flag.js");

    private static StaffGlyph Read(string script)
    {
        using Stream stream = typeof(CanvasOutline).Assembly.GetManifestResourceStream(script)
            ?? throw new InvalidOperationException($"{script} is not embedded.");
        using var reader = new StreamReader(stream);
        string source = reader.ReadToEnd();
        int start = source.IndexOf("Outline = [", StringComparison.Ordinal) + "Outline = [".Length;
        string[][] points = source[start..source.IndexOf(']', start)]
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Chunk(2)
            .ToArray();
        return new StaffGlyph(
            $"M{string.Join('L', points.Select(point => string.Join(' ', point)))}Z",
            Left: 0,
            Top: 0,
            Width: points.Max(point => double.Parse(point[0], CultureInfo.InvariantCulture)),
            Height: 1);
    }
}
