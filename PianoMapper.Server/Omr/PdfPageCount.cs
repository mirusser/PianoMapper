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
        int remaining = 10 * 1024 * 1024;
        foreach (Match objects in ObjectStreamPattern().Matches(text))
        {
            pages += PagePattern().Count(Decompress(pdf, objects.Index + objects.Length, ref remaining));
        }

        return pages == 0 ? null : pages;
    }

    private static string Decompress(byte[] pdf, int start, ref int remaining)
    {
        using var source = new MemoryStream(pdf, start, pdf.Length - start, writable: false);
        using var objects = new StreamReader(new ZLibStream(source, CompressionMode.Decompress), Encoding.Latin1);
        try
        {
            var text = new StringBuilder();
            char[] buffer = new char[8192];
            int count;
            while ((count = objects.Read(buffer)) > 0)
            {
                remaining -= count;
                if (remaining < 0)
                {
                    throw new InvalidDataException("The expanded PDF object streams exceed the size limit.");
                }

                text.Append(buffer, 0, count);
            }

            return text.ToString();
        }
        catch (InvalidDataException) when (remaining >= 0)
        {
            // Encrypted, or compressed in a way only old PDFs use.
            return string.Empty;
        }
    }

    [GeneratedRegex(@"/Type\s*/Page\b")]
    private static partial Regex PagePattern();

    [GeneratedRegex(@"/Type\s*/ObjStm\b.*?stream\r?\n", RegexOptions.Singleline | RegexOptions.NonBacktracking)]
    private static partial Regex ObjectStreamPattern();
}
