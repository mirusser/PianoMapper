using System.Collections.Frozen;

namespace PianoMapper.Server.Omr;

internal sealed class AudiverisImageScoreConverter(
    AudiverisOptions options,
    IAudiverisProcessRunner processRunner) : IImageScoreConverter
{
    private const string FingeringSwitch = "org.audiveris.omr.sheet.ProcessingSwitches.fingerings=true";
    private const string LyricsSwitch = "org.audiveris.omr.sheet.ProcessingSwitches.lyrics=false";
    private const string LyricsAboveStaffSwitch =
        "org.audiveris.omr.sheet.ProcessingSwitches.lyricsAboveStaff=false";
    private const string IndentationSwitch = "org.audiveris.omr.sheet.ProcessingSwitches.indentations=false";
    // Permit short final systems that are narrower than Audiveris's default 30 staff spaces.
    private const string MinimumPdfStaffLength = "org.audiveris.omr.sheet.grid.LinesRetriever.minStaffLength=20";

    private static readonly FrozenSet<string> SupportedImageExtensions = new[]
    {
        ".jpeg",
        ".jpg",
        ".png",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    public async Task<byte[]> ConvertAsync(
        Stream image,
        string sourceName,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentException.ThrowIfNullOrEmpty(sourceName);

        string extension = Path.GetExtension(sourceName);
        bool isPdf = extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase);
        if (!isPdf && !SupportedImageExtensions.Contains(extension))
        {
            throw new NotSupportedException($"Unsupported score image extension '{extension}'.");
        }

        string temporaryDirectory = Path.Combine(
            Path.GetTempPath(),
            $"pianomapper-omr-{Guid.NewGuid():N}");
        string outputDirectory = Path.Combine(temporaryDirectory, "output");
        string inputPath = Path.Combine(temporaryDirectory, isPdf ? "score.pdf" : "score.png");
        Directory.CreateDirectory(outputDirectory);

        try
        {
            if (isPdf)
            {
                byte[] header = new byte[1024];
                int count = await image.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
                if (header.AsSpan(0, count).IndexOf("%PDF-"u8) < 0)
                {
                    throw new InvalidDataException("The file does not contain a valid PDF header.");
                }

                await using var pdfFile = File.Create(inputPath);
                await pdfFile.WriteAsync(header.AsMemory(0, count), cancellationToken);
                await image.CopyToAsync(pdfFile, cancellationToken);
            }
            else
            {
                await ScoreImagePreprocessor.PrepareAsync(image, inputPath, cancellationToken).ConfigureAwait(false);
            }

            List<string> arguments =
            [
                "-batch",
                "-transcribe",
                "-export",
                "-constant",
                FingeringSwitch,
                "-constant",
                LyricsSwitch,
                "-constant",
                LyricsAboveStaffSwitch,
                "-output",
                outputDirectory,
                "--",
                inputPath,
            ];
            if (isPdf)
            {
                int outputIndex = arguments.IndexOf("-output");
                arguments.InsertRange(outputIndex, ["-constant", IndentationSwitch, "-constant", MinimumPdfStaffLength]);
            }
            var result = await processRunner.RunAsync(
                new AudiverisCommand(options.ExecutablePath, arguments),
                options.Timeout,
                cancellationToken);
            if (result.ExitCode != 0)
            {
                string detail = string.IsNullOrWhiteSpace(result.StandardError)
                    ? $"exit code {result.ExitCode}"
                    : result.StandardError.Trim();
                throw new InvalidDataException(isPdf
                    ? $"Audiveris could not recognize the PDF; a page may be blank or unreadable: {detail}"
                    : $"Audiveris could not recognize the score: {detail}");
            }

            string[] outputFiles = Directory
                .EnumerateFiles(outputDirectory, "*.mxl", SearchOption.AllDirectories)
                .ToArray();
            if (outputFiles.Length == 0)
            {
                throw new InvalidDataException(isPdf
                    ? "Audiveris did not produce a score from the PDF; it may be unreadable or password-protected."
                    : "Audiveris did not produce a MusicXML score.");
            }

            if (outputFiles.Length > 1)
            {
                throw new NotSupportedException(isPdf
                    ? "Audiveris split this PDF into several scores; a page between them may have no readable music."
                    : "Audiveris produced multiple MusicXML movements; import one movement at a time.");
            }

            return await File.ReadAllBytesAsync(outputFiles[0], cancellationToken);
        }
        finally
        {
            Directory.Delete(temporaryDirectory, recursive: true);
        }
    }
}
