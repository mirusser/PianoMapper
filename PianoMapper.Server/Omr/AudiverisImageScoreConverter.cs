using System.Collections.Frozen;
using System.Runtime.ExceptionServices;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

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
        CancellationToken turn,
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

        string temporaryDirectory = Directory.CreateTempSubdirectory("pianomapper-omr-").FullName;
        string inputPath = Path.Combine(temporaryDirectory, isPdf ? "score.pdf" : "score.png");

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
                ? await ReadPdfAsync(inputPath, turn, cancellationToken).ConfigureAwait(false)
                : await ReadImageAsync(inputPath, turn, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Directory.Delete(temporaryDirectory, recursive: true);
        }
    }

    /// <summary>Use the original reading when it covers the page and has consistent symbols. A distorted or doubtful photo
    /// gets a flattened or differently scaled reading, and a final layout retry if its systems still split.</summary>
    private async Task<AudiverisReading> ReadImageAsync(string inputPath, CancellationToken turn, CancellationToken cancellationToken)
    {
        using Image<L8> source = await Image.LoadAsync<L8>(inputPath, cancellationToken).ConfigureAwait(false);
        if (source.Width < 96 || source.Height < 80 || (long)source.Width * source.Height > 40_000_000)
        {
            return await ReadAsync(inputPath, null, turn, cancellationToken).ConfigureAwait(false);
        }

        ScorePhotoGeometry? geometry = ScorePhotoGeometry.Analyze(source, cancellationToken);
        if (geometry is not null)
        {
            logger.LogInformation("Photo geometry found {Staves} staves and at least {Bars} bars", geometry.StaffCount, geometry.MinimumBars);
        }
        var readings = new List<PhotoReadingQuality>();
        ExceptionDispatchInfo? firstFailure = null;
        PhotoReadingQuality? first = await TryRead(inputPath, false).ConfigureAwait(false);
        if (first is not null && !first.NeedsRetry && geometry?.HasDistortion != true)
        {
            return first.Reading;
        }

        string retryPath = Path.Combine(Path.GetDirectoryName(inputPath)!, "retry.png");
        bool straighten = geometry?.HasDistortion == true && (first is null || geometry.StaffCount >= first.Staves);
        try
        {
            using Image<L8> retry = geometry is null ? CreateResolutionRetry(source) : geometry.CreateRetry(source, straighten, turn);
            await retry.SaveAsPngAsync(retryPath, cancellationToken).ConfigureAwait(false);
            PhotoReadingQuality? second = await TryRead(retryPath, false).ConfigureAwait(false);
            if (geometry is not null && (second is null || second.Coverage.IsIncomplete || second.LayoutIssues > 0))
            {
                await TryRead(retryPath, true).ConfigureAwait(false);
            }
            else if (!straighten && geometry is not null && first is not null && second is not null &&
                first.ProblemRate > 0 && second.ProblemRate >= first.ProblemRate)
            {
                // A stubborn rhythm or doubtful symbol can become clear at a higher resolution than the first retry.
                string largerPath = Path.Combine(Path.GetDirectoryName(inputPath)!, "larger.png");
                using Image<L8> larger = CreateResolutionRetry(source, 1.5);
                await larger.SaveAsPngAsync(largerPath, cancellationToken).ConfigureAwait(false);
                await TryRead(largerPath, false).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is InvalidDataException || IsOutOfTime(exception))
        {
            logger.LogWarning("The photo could not be flattened: {ExceptionType}", exception.GetType().Name);
        }

        if (readings.Count == 0)
        {
            // Without the time for a retry, the first failure says little about the image.
            turn.ThrowIfCancellationRequested();
            firstFailure!.Throw();
        }

        PhotoReadingQuality best = readings.OrderBy(candidate => candidate.Coverage.MissingStaves)
            .ThenBy(candidate => candidate.Coverage.MissingBars).ThenBy(candidate => candidate.Coverage.IsUnverified).ThenBy(candidate => candidate.LayoutIssues)
            .ThenBy(candidate => candidate.ProblemRate).First();
        if (best.Coverage.MissingStaves >= 2 || (best.Coverage.MissingBars >= 2 &&
            best.Coverage.MissingBars * 5 >= best.Bars + best.Coverage.MissingBars))
        {
            throw new InvalidDataException("The photo appears to contain staves or bars that Audiveris could not read. Try a flatter, clearer photo of the whole score.");
        }

        AudiverisReading selected = best.Reading with
        {
            OtherReadings = [.. readings.Where(candidate => candidate != best && candidate.Bars == best.Bars &&
                candidate.Staves == best.Staves).OrderBy(candidate => candidate.ProblemRate).Select(candidate => candidate.Reading)],
        };
        if (best.Coverage.IsIncomplete)
        {
            var archive = MusicXmlArchive.Open(selected.CompressedMusicXml);
            best.Coverage.Write(archive.Score);
            selected = selected with { CompressedMusicXml = archive.Save() };
        }

        logger.LogInformation("Kept the image reading with {Staves} staves, {Bars} bars and {Problems} recognition problems",
            best.Staves, best.Bars, best.Problems.Count + best.DoubtfulBars);
        return selected;

        async Task<PhotoReadingQuality?> TryRead(string path, bool layoutRetry)
        {
            try
            {
                AudiverisReading reading = await ReadAsync(path, null, turn, cancellationToken, layoutRetry).ConfigureAwait(false);
                PhotoReadingQuality assessed = PhotoReadingQuality.Measure(reading, geometry, normalizer, cancellationToken);
                readings.Add(assessed);
                logger.LogInformation("Image reading has {Staves} staves, {Bars} bars, {Problems} structural problems and {Doubtful} doubtful bars",
                    assessed.Staves, assessed.Bars, assessed.Problems.Count, assessed.DoubtfulBars);
                return assessed;
            }
            catch (Exception exception) when (
                exception is InvalidDataException or NotSupportedException or TimeoutException or ImportStoppedException || IsOutOfTime(exception))
            {
                firstFailure ??= ExceptionDispatchInfo.Capture(exception);
                logger.LogWarning("An image reading failed: {ExceptionType}", exception.GetType().Name);
                return null;
            }
        }

        bool IsOutOfTime(Exception exception) =>
            exception is OperationCanceledException && !cancellationToken.IsCancellationRequested;
    }

    private static Image<L8> CreateResolutionRetry(Image<L8> source, double requestedScale = 1.7)
    {
        double scale = Math.Min(requestedScale, Math.Sqrt(40_000_000.0 / ((long)source.Width * source.Height)));
        return source.Clone(context => context.Resize((int)Math.Round(source.Width * scale), (int)Math.Round(source.Height * scale), KnownResamplers.Lanczos3));
    }

    /// <summary>
    /// Reads a short PDF at two resolutions at the same time and keeps the reading with fewer problems, because neither
    /// resolution is better for every score. If bars in it are too long, it tries once more with implied triplets. The
    /// readings not kept go along, as one can hold a bar that the kept one got wrong.
    /// </summary>
    private async Task<AudiverisReading> ReadPdfAsync(string pdfPath, CancellationToken turn, CancellationToken cancellationToken)
    {
        byte[] pdf = await File.ReadAllBytesAsync(pdfPath, cancellationToken).ConfigureAwait(false);
        int? pages = PdfPageCount.Find(pdf);
        if (pages is null or > MaximumPagesToCompare)
        {
            logger.LogInformation("The PDF has {Pages} page(s), so it is read once", pages);
            return await ReadAsync(pdfPath, new PdfSettings(DefaultPdfDpi), turn, cancellationToken).ConfigureAwait(false) with { Pdf = pdf };
        }

        Task<CheckedReading>[] firstReadings =
        [
            ReadAndCheckAsync(pdfPath, new PdfSettings(DefaultPdfDpi), turn, cancellationToken),
            ReadAndCheckAsync(pdfPath, new PdfSettings(FinePdfDpi), turn, cancellationToken),
        ];
        List<CheckedReading> readings = await WaitForSuccessfulAsync(firstReadings, cancellationToken).ConfigureAwait(false);
        if (readings.Count == 0)
        {
            // Report the error a single reading would have given, unless the other one had no time to end.
            turn.ThrowIfCancellationRequested();
            readings.Add(await firstReadings[0].ConfigureAwait(false));
        }

        CheckedReading best = SelectBest(readings);
        if (best.Problems.OverfullMeasures.Count > 0)
        {
            Task<CheckedReading> retry = ReadAndCheckAsync(
                pdfPath, best.Settings with { HasImpliedTriplets = true }, turn, cancellationToken);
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
        string pdfPath, PdfSettings settings, CancellationToken turn, CancellationToken cancellationToken)
    {
        try
        {
            AudiverisReading reading = await ReadAsync(pdfPath, settings, turn, cancellationToken).ConfigureAwait(false);
            // Normalizing throws when the app cannot load the score, which rules the reading out.
            AudiverisReadingProblems problems =
                AudiverisReadingCheck.Find(normalizer.Normalize(reading.CompressedMusicXml), reading.Log);
            logger.LogInformation("The PDF reading with {Settings} has {Problems} problem(s)", settings, problems.Count);
            return new CheckedReading(reading, problems, settings);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("The PDF reading with {Settings} failed: {ExceptionType}", settings, exception.GetType().Name);
            throw;
        }
    }

    /// <param name="pdfSettings">How to read a PDF, or null for an image.</param>
    private async Task<AudiverisReading> ReadAsync(
        string inputPath, PdfSettings? pdfSettings, CancellationToken turn, CancellationToken cancellationToken, bool imageLayoutRetry = false)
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
        else if (imageLayoutRetry)
        {
            pdfArguments.AddRange(["-constant", IndentationSwitch, "-constant", MinimumPdfStaffLength]);
        }

        // Without the second option Audiveris would go on after a failed step, with the rest of the score or for ages.
        string? memoryLimit = options.MemoryLimitMegabytes is { } megabytes
            ? $"-Xmx{megabytes}m -XX:+ExitOnOutOfMemoryError"
            : null;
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
            ], memoryLimit),
            options.Timeout,
            turn).ConfigureAwait(false);
        if (result.HasRunOutOfMemory)
        {
            throw new ImportStoppedException(ImportLimit.Memory);
        }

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
            await MusicXmlArchive.ReadRecognizedFileAsync(outputFiles[0], cancellationToken).ConfigureAwait(false), result.StandardOutput)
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
