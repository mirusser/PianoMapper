using System.Globalization;
using System.Text.RegularExpressions;

namespace PianoMapper.Web.Components;

/// <summary>
/// The outlines of the grand staff canvas. Their one source is the canvas's own scripts, which are embedded in this assembly as
/// well. The brace and the flag are one array of x, y pairs each, <c>export const …Outline = [ … ];</c>. The signs are in
/// <c>grand-staff-signs.js</c>, in staff spaces from the line or space each belongs to.
/// </summary>
internal static partial class CanvasOutline
{
    private static readonly Dictionary<string, StaffGlyph> signs = SignPattern
        .Matches(ReadScript("grand-staff-signs.js"))
        .ToDictionary(match => match.Groups["text"].Value, ToGlyph);

    /// <summary>The brace in front of a grand staff, one unit high.</summary>
    internal static StaffGlyph Brace { get; } = Read("grand-staff-brace.js");

    /// <summary>
    /// The flag of an eighth note whose stem goes up, in staff spaces: right of the stem, from the stem's end down.
    /// </summary>
    internal static StaffGlyph Flag { get; } = Read("grand-staff-flag.js");

    /// <summary>The G clef, from the G line its curl is on.</summary>
    internal static StaffGlyph Treble => signs["𝄞"];

    /// <summary>The F clef, from the F line its dots are around.</summary>
    internal static StaffGlyph Bass => signs["𝄢"];

    internal static StaffGlyph Sharp => signs["♯"];

    internal static StaffGlyph Flat => signs["♭"];

    internal static StaffGlyph DoubleSharp => signs["𝄪"];

    internal static StaffGlyph Natural => signs["♮"];

    /// <summary>The numbers of a time signature, from the middle of the two spaces each fills.</summary>
    internal static IReadOnlyDictionary<int, StaffGlyph> Digits { get; } =
        Enumerable.Range(0, 10).ToDictionary(digit => digit, digit => signs[digit.ToString(CultureInfo.InvariantCulture)]);

    /// <summary>The sign for an altered note, from the note's line or space.</summary>
    internal static StaffGlyph? ForAlteration(int alter) => alter switch
    {
        1 => Sharp,
        2 => DoubleSharp,
        -1 => Flat,
        _ => null,
    };

    [GeneratedRegex(
        """
        "(?<text>[^"]+)": \{\s+width: (?<width>\S+), top: (?<top>\S+), bottom: (?<bottom>\S+),\s+contours: \[(?<contours>.+?\],)\s+\],
        """,
        RegexOptions.Singleline | RegexOptions.ExplicitCapture)]
    private static partial Regex SignPattern { get; }

    private static StaffGlyph ToGlyph(Match sign)
    {
        double GetNumber(string name) => double.Parse(sign.Groups[name].Value, CultureInfo.InvariantCulture);
        // Each contour is [x, y, x, y, …], and SVG takes a line to every pair after the first one.
        string outline = string.Concat(sign.Groups["contours"].Value.Where(character => !char.IsWhiteSpace(character)));
        double top = GetNumber("top");
        return new StaffGlyph(
            outline.Replace("[", "M").Replace("],", "Z").Replace(',', ' '),
            Left: 0,
            Top: top,
            Width: GetNumber("width"),
            Height: GetNumber("bottom") - top);
    }

    private static StaffGlyph Read(string script)
    {
        string source = ReadScript(script);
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

    private static string ReadScript(string script)
    {
        using Stream stream = typeof(CanvasOutline).Assembly.GetManifestResourceStream(script)
            ?? throw new InvalidOperationException($"{script} is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
