using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace PianoMapper.Server.Omr;

/// <summary>Counts a PDF's pages without a PDF library, well enough to tell a short score from a long one.</summary>
internal static partial class PdfPageCount
{
    /// <returns>The number of page objects, or null when none can be read, as in an encrypted PDF.</returns>
    internal static int? Find(byte[] pdf)
    {
        ArgumentNullException.ThrowIfNull(pdf);

        // Latin-1 keeps one character per byte, so a match's position is also its place in the file.
        string text = Encoding.Latin1.GetString(pdf);
        int pages = PagePattern().Count(text);
        foreach (Match objects in ObjectStreamPattern().Matches(text))
        {
            pages += PagePattern().Count(Decompress(pdf, objects.Index + objects.Length));
        }

        return pages == 0 ? null : pages;
    }

    private static string Decompress(byte[] pdf, int start)
    {
        using var source = new MemoryStream(pdf, start, pdf.Length - start, writable: false);
        using var objects = new StreamReader(new ZLibStream(source, CompressionMode.Decompress), Encoding.Latin1);
        try
        {
            return objects.ReadToEnd();
        }
        catch (InvalidDataException)
        {
            // Encrypted, or compressed in a way only old PDFs use.
            return string.Empty;
        }
    }

    [GeneratedRegex(@"/Type\s*/Page\b")]
    private static partial Regex PagePattern();

    [GeneratedRegex(@"/Type\s*/ObjStm\b.*?stream\r?\n", RegexOptions.Singleline)]
    private static partial Regex ObjectStreamPattern();
}
