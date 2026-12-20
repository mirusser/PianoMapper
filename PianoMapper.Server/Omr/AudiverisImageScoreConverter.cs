using System.Collections.Frozen;

namespace PianoMapper.Server.Omr;

internal sealed class AudiverisImageScoreConverter(
    AudiverisOptions options,
    IAudiverisProcessRunner processRunner,
    AudiverisMusicXmlNormalizer normalizer,
    ILogger<AudiverisImageScoreConverter> logger) : IImageScoreConverter
{
    private const string FingeringSwitch = "org.audiveris.omr.sheet.ProcessingSwitches.fingerings=true";
    private const string LyricsSwitch = "org.audiveris.omr.sheet.ProcessingSwitches.lyrics=false";
    private const string LyricsAboveStaffSwitch =
        "org.audiveris.omr.sheet.ProcessingSwitches.lyricsAboveStaff=false";
    private const string IndentationSwitch = "org.audiveris.omr.sheet.ProcessingSwitches.indentations=false";
    // Permit short final systems that are narrower than Audiveris's default 30 staff spaces.
    private const string MinimumPdfStaffLength = "org.audiveris.omr.sheet.grid.LinesRetriever.minStaffLength=20";
    private const string PdfResolution = "org.audiveris.omr.image.ImageLoading.pdfResolution=";
    // At 300 DPI Tesseract guesses the resolution too high by itself and misses whole lines of text. At 350 it is no
    // better for being told 350: the Beethoven page then loses a tempo mark and gets fingerings that are not there.
    private const string PdfTextResolution =
        "org.audiveris.omr.text.tesseract.TesseractOrder.typicalImageResolution=300";

    private const string ImpliedTripletSwitch = "org.audiveris.omr.sheet.ProcessingSwitches.implicitTuplets=true";

    /// <summary>The resolution Audiveris reads PDFs at by default, and the one to keep when another is no better.</summary>
    private const int DefaultPdfDpi = 300;

    /// <summary>At which 300 DPI misses clefs, meters and keys in small print. Higher still, Audiveris refuses large pages.</summary>
    private const int FinePdfDpi = 350;

    /// <summary>Every reading takes seconds per page, so a longer PDF gets only one.</summary>
    private const int MaximumPagesToCompare = 5;

    /// <summary>Audiveris writes less than a megabyte per page.</summary>
    private const int MaximumProjectBytes = 100 * 1024 * 1024;

    private static readonly FrozenSet<string> SupportedImageExtensions = new[]
    {
        ".jpeg",
        ".jpg",
        ".png",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    public async Task<AudiverisReading> ConvertAsync(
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
        string inputPath = Path.Combine(temporaryDirectory, isPdf ? "score.pdf" : "score.png");
        Directory.CreateDirectory(temporaryDirectory);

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

            return isPdf
                ? await ReadPdfAsync(inputPath, cancellationToken).ConfigureAwait(false)
                : await ReadAsync(inputPath, null, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Directory.Delete(temporaryDirectory, recursive: true);
        }
    }

    /// <summary>
    /// Reads a short PDF at two resolutions at the same time and keeps the reading with fewer problems, because neither
    /// resolution is better for every score. If bars in it are too long, it tries once more with implied triplets. The
    /// readings not kept go along, as one can hold a bar that the kept one got wrong.
    /// </summary>
    private async Task<AudiverisReading> ReadPdfAsync(string pdfPath, CancellationToken cancellationToken)
    {
        byte[] pdf = await File.ReadAllBytesAsync(pdfPath, cancellationToken).ConfigureAwait(false);
        int? pages = PdfPageCount.Find(pdf);
        if (pages is null or > MaximumPagesToCompare)
        {
            logger.LogInformation("The PDF has {Pages} page(s), so it is read once", pages);
            return await ReadAsync(pdfPath, new PdfSettings(DefaultPdfDpi), cancellationToken).ConfigureAwait(false) with { Pdf = pdf };
        }

        Task<CheckedReading>[] firstReadings =
        [
            ReadAndCheckAsync(pdfPath, new PdfSettings(DefaultPdfDpi), cancellationToken),
            ReadAndCheckAsync(pdfPath, new PdfSettings(FinePdfDpi), cancellationToken),
        ];
        List<CheckedReading> readings = await WaitForSuccessfulAsync(firstReadings, cancellationToken).ConfigureAwait(false);
        if (readings.Count == 0)
        {
            // Report the error a single reading would have given.
            readings.Add(await firstReadings[0].ConfigureAwait(false));
        }

        CheckedReading best = SelectBest(readings);
        if (best.Problems.OverfullMeasures.Count > 0)
        {
            Task<CheckedReading> retry = ReadAndCheckAsync(
                pdfPath, best.Settings with { HasImpliedTriplets = true }, cancellationToken);
            readings.AddRange(await WaitForSuccessfulAsync([retry], cancellationToken).ConfigureAwait(false));
            best = SelectBest(readings);
        }

        logger.LogInformation("Kept the PDF reading with {Settings}", best.Settings);
        return best.Reading with
        {
            Pdf = pdf,
            OtherReadings = [.. readings.Where(reading => reading != best)
                .OrderBy(reading => reading.Problems.Count)
                .Select(reading => reading.Reading with { Pdf = pdf })],
        };
    }

    private static async Task<List<CheckedReading>> WaitForSuccessfulAsync(
        Task<CheckedReading>[] readings, CancellationToken cancellationToken)
    {
        await ((Task)Task.WhenAll(readings)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        cancellationToken.ThrowIfCancellationRequested();
        return [.. readings.Where(reading => reading.IsCompletedSuccessfully).Select(reading => reading.Result)];
    }

    /// <returns>The first of the readings with the fewest problems.</returns>
    private static CheckedReading SelectBest(List<CheckedReading> readings) =>
        readings.MinBy(reading => reading.Problems.Count)!;

    private async Task<CheckedReading> ReadAndCheckAsync(
        string pdfPath, PdfSettings settings, CancellationToken cancellationToken)
    {
        try
        {
            AudiverisReading reading = await ReadAsync(pdfPath, settings, cancellationToken).ConfigureAwait(false);
            // Normalizing throws when the app cannot load the score, which rules the reading out.
            AudiverisReadingProblems problems =
                AudiverisReadingCheck.Find(normalizer.Normalize(reading.CompressedMusicXml), reading.Log);
            logger.LogInformation("The PDF reading with {Settings} has {Problems} problem(s)", settings, problems.Count);
            return new CheckedReading(reading, problems, settings);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("The PDF reading with {Settings} failed: {Reason}", settings, exception.Message);
            throw;
        }
    }

    /// <param name="pdfSettings">How to read a PDF, or null for an image.</param>
    private async Task<AudiverisReading> ReadAsync(
        string inputPath, PdfSettings? pdfSettings, CancellationToken cancellationToken)
    {
        bool isPdf = pdfSettings is not null;
        string outputDirectory = Path.Combine(Path.GetDirectoryName(inputPath)!, $"output-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outputDirectory);
        List<string> pdfArguments = [];
        if (pdfSettings is not null)
        {
            pdfArguments.AddRange(
            [
                "-constant", IndentationSwitch,
                "-constant", MinimumPdfStaffLength,
                "-constant", $"{PdfResolution}{pdfSettings.Dpi}",
                "-constant", PdfTextResolution,
            ]);
            if (pdfSettings.HasImpliedTriplets)
            {
                pdfArguments.AddRange(["-constant", ImpliedTripletSwitch]);
            }
        }

        var result = await processRunner.RunAsync(
            new AudiverisCommand(options.ExecutablePath,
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
                .. pdfArguments,
                "-output",
                outputDirectory,
                "--",
                inputPath,
            ]),
            options.Timeout,
            cancellationToken).ConfigureAwait(false);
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

        return new AudiverisReading(
            await File.ReadAllBytesAsync(outputFiles[0], cancellationToken).ConfigureAwait(false), result.StandardOutput)
        {
            Project = await ReadProjectAsync(outputDirectory, cancellationToken).ConfigureAwait(false),
        };
    }

    /// <returns>The project file, or null when there is none to rely on: the score is importable without it.</returns>
    private static async Task<byte[]?> ReadProjectAsync(string outputDirectory, CancellationToken cancellationToken)
    {
        string[] projects = Directory.GetFiles(outputDirectory, "*.omr", SearchOption.AllDirectories);
        return projects.Length == 1 && new FileInfo(projects[0]).Length <= MaximumProjectBytes
            ? await File.ReadAllBytesAsync(projects[0], cancellationToken).ConfigureAwait(false)
            : null;
    }

    /// <param name="HasImpliedTriplets">
    /// Whether Audiveris may make triplets that are not marked when a bar is too long without them. Some scores print the
    /// "3" only once; in others this breaks good bars.
    /// </param>
    private sealed record PdfSettings(int Dpi, bool HasImpliedTriplets = false);

    private sealed record CheckedReading(AudiverisReading Reading, AudiverisReadingProblems Problems, PdfSettings Settings);
}
