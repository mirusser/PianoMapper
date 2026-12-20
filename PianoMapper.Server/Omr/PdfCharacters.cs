using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace PianoMapper.Server.Omr;

/// <summary>Reads the characters a PDF prints. A scan has none.</summary>
internal static class PdfCharacters
{
    /// <summary>How much the proportions of the page and of what Audiveris read of it may differ.</summary>
    private const double PageTolerance = 0.005;

    private const int Precision = 3;

    private static readonly ParsingOptions Options = new() { UseLenientParsing = true, SkipMissingFonts = true };

    /// <param name="number">The number of the page, counted from 1.</param>
    /// <param name="width">The width Audiveris read the page at, in pixels.</param>
    /// <returns>The characters, or none when they cannot be matched with what Audiveris read.</returns>
    internal static IReadOnlyList<PdfCharacter> Read(byte[] pdf, int number, int width, int height)
    {
        using PdfDocument document = PdfDocument.Open(pdf, Options);
        if (number > document.NumberOfPages)
        {
            return [];
        }

        Page page = document.GetPage(number);
        double scale = width / page.Width;
        return Math.Abs((page.Height * scale / height) - 1) > PageTolerance
            ? []
            : [.. page.Letters
                .Where(letter => letter.BoundingBox is { Width: > 0, Height: > 0 })
                .Select(letter => Convert(letter, page.Height, scale))];
    }

    private static PdfCharacter Convert(Letter letter, double pageHeight, double scale)
    {
        var ink = letter.BoundingBox;
        var key = new PdfCharacterKey(
            letter.FontName ?? string.Empty,
            letter.Value,
            Math.Round(letter.PointSize, 1),
            Math.Round(ink.Height, 1),
            Math.Round(ink.Width / ink.Height, Precision),
            Math.Round((letter.StartBaseLine.Y - ink.Bottom) / ink.Height, Precision),
            Math.Round((letter.StartBaseLine.X - ink.Left) / ink.Width, Precision));
        return new PdfCharacter(
            key, new PageBox(ink.Left * scale, (pageHeight - ink.Top) * scale, ink.Width * scale, ink.Height * scale));
    }
}
