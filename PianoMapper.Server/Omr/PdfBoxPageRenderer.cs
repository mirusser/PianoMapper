using System.Globalization;

namespace PianoMapper.Server.Omr;

internal sealed class PdfBoxPageRenderer(PdfRendererOptions options, IAudiverisProcessRunner processRunner) : IPdfPageRenderer
{
    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];

    public async Task<IReadOnlyList<byte[]>> RenderAsync(byte[] pdf, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pdf);
        if (string.IsNullOrWhiteSpace(options.JavaExecutable) || string.IsNullOrWhiteSpace(options.ClassPath))
        {
            throw new PdfRendererUnavailableException("PDF rendering is not configured.");
        }

        string directory = Path.Combine(Path.GetTempPath(), $"pianomapper-pdf-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            string input = Path.Combine(directory, "score.pdf");
            string prefix = Path.Combine(directory, "page");
            await File.WriteAllBytesAsync(input, pdf, cancellationToken).ConfigureAwait(false);
            AudiverisProcessResult result;
            try
            {
                result = await processRunner.RunAsync(new AudiverisCommand(options.JavaExecutable,
                    ["-Djava.awt.headless=true", "-Xmx1g", "-cp", options.ClassPath,
                        "org.apache.pdfbox.tools.PDFBox", "render", "-i", input, "-format", "png",
                        "-dpi", "200", "-color", "GRAY", "-prefix", prefix]),
                    options.Timeout, cancellationToken).ConfigureAwait(false);
            }
            catch (AudiverisUnavailableException exception)
            {
                throw new PdfRendererUnavailableException("Could not start the PDF renderer.", exception);
            }
            catch (TimeoutException exception)
            {
                throw new TimeoutException("PDF rendering timed out.", exception);
            }

            if (result.ExitCode != 0)
            {
                throw new PdfRendererException("PDF rendering failed.");
            }

            var files = Directory.EnumerateFiles(directory, "page-*.png")
                .Select(path => (Path: path, Number: ParsePageNumber(path)))
                .OrderBy(file => file.Number)
                .ToArray();
            if (files.Length == 0)
            {
                throw new PdfRendererException("PDF rendering produced no pages.");
            }

            var pages = new List<byte[]>(files.Length);
            for (int index = 0; index < files.Length; index++)
            {
                if (files[index].Number != index + 1)
                {
                    throw new PdfRendererException("PDF rendering produced missing or invalid page numbers.");
                }
                byte[] bytes = await File.ReadAllBytesAsync(files[index].Path, cancellationToken).ConfigureAwait(false);
                if (!bytes.AsSpan().StartsWith(PngSignature))
                {
                    throw new PdfRendererException("PDF rendering produced an invalid page image.");
                }
                pages.Add(bytes);
            }
            return pages;
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static int ParsePageNumber(string path) =>
        int.TryParse(Path.GetFileNameWithoutExtension(path).AsSpan("page-".Length), NumberStyles.None,
            CultureInfo.InvariantCulture, out int number) ? number : 0;
}
