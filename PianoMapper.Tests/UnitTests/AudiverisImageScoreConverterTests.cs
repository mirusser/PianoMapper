using System.Collections.Concurrent;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using PianoMapper.Server.Omr;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace PianoMapper.Tests.UnitTests;

public sealed class AudiverisImageScoreConverterTests
{
    private const string PdfResolution = "org.audiveris.omr.image.ImageLoading.pdfResolution=";
    private const string ImpliedTriplets = "org.audiveris.omr.sheet.ProcessingSwitches.implicitTuplets=true";
    // What Java 25 writes when it ends for this reason, in an Audiveris log.
    private const string OutOfMemory = "Terminating due to java.lang.OutOfMemoryError: Java heap space";
    private const string TextResolution = "org.audiveris.omr.text.tesseract.TesseractOrder.typicalImageResolution=";

    [Fact]
    public async Task ConvertAsync_Pdf_PassesOriginalBytesAndDisablesIndentation()
    {
        byte[] pdf = "prefix%PDF-1.7\nscore"u8.ToArray();
        byte[] expected = [1, 2, 3];
        var runner = new FakeAudiverisProcessRunner(command =>
        {
            Assert.Equal("score.pdf", Path.GetFileName(command.Arguments[^1]));
            Assert.Equal(pdf, File.ReadAllBytes(command.Arguments[^1]));
            Assert.Contains("org.audiveris.omr.sheet.ProcessingSwitches.indentations=false", command.Arguments);
            Assert.Contains("org.audiveris.omr.sheet.grid.LinesRetriever.minStaffLength=20", command.Arguments);
            File.WriteAllBytes(Path.Combine(GetArgumentAfter(command.Arguments, "-output"), "score.mxl"), expected);
            return new AudiverisProcessResult(0, string.Empty, "the log");
        });
        var converter = CreateConverter(runner);
        await using var source = new MemoryStream(pdf);

        AudiverisReading reading = await converter.ConvertAsync(source, "score.PDF", CancellationToken.None, CancellationToken.None);

        Assert.Equal(expected, reading.CompressedMusicXml);
        Assert.Equal("the log", reading.Log);
    }

    // Words are only read well when the text recognition knows the resolution of the page it gets.
    [Fact]
    public async Task ConvertAsync_ShortPdf_ReadsItAt300And350DpiAtTheSameTime()
    {
        var bothStarted = new CountdownEvent(2);
        var runner = new FakePdfRunner(_ =>
        {
            bothStarted.Signal();
            Assert.True(bothStarted.Wait(TimeSpan.FromSeconds(10)), "The second reading did not start before the first one ended.");
            return Reading(3);
        });

        await ConvertPdfAsync(runner);

        Assert.Equal(["300", "350"], runner.Resolutions.Order());
        // Told 350, Tesseract misses a tempo mark of the Beethoven page and reads fingerings that are not there.
        Assert.All(runner.Commands, command => Assert.Equal("300", GetConstant(command, TextResolution)));
    }

    // The readings below are bars of quarter notes in 3/4, so any other number than 3 is a bar that does not add up.
    [Theory]
    [InlineData(new[] { 3, 4, 4 }, new[] { 3, 3, 4 }, "350")]
    [InlineData(new[] { 3, 3, 4 }, new[] { 3, 4, 4 }, "300")]
    [InlineData(new[] { 3, 3, 2 }, new[] { 3, 2, 3 }, "300")]
    public async Task ConvertAsync_ShortPdf_KeepsTheReadingWithFewerProblemsAnd300DpiOnATie(int[] at300, int[] at350, string kept)
    {
        var runner = new FakePdfRunner(resolution => Reading(resolution == "300" ? at300 : at350));

        AudiverisReading reading = await ConvertPdfAsync(runner);

        Assert.Equal(CreateScore(kept == "300" ? at300 : at350), reading.CompressedMusicXml);
    }

    // The log knows about problems the score does not show.
    [Fact]
    public async Task ConvertAsync_ShortPdf_CountsTheProblemsInTheLogToo()
    {
        var runner = new FakePdfRunner(resolution => Reading(resolution == "300" ? [3, 3] : [3]) with
        {
            Log = resolution == "300" ? "Staff#2 no recognized header clef." : "fine",
        });

        AudiverisReading reading = await ConvertPdfAsync(runner);

        Assert.Equal("fine", reading.Log);
        Assert.Equal(CreateScore(3), reading.CompressedMusicXml);
    }

    public static TheoryData<string> FailedReadings => ["exit", "no score", "two scores", "timeout", "not loadable", "memory"];

    [Theory]
    [MemberData(nameof(FailedReadings))]
    public async Task ConvertAsync_OneReadingFails_KeepsTheOther(string failure)
    {
        foreach (string failed in new[] { "300", "350" })
        {
            var runner = new FakePdfRunner(resolution => resolution == failed ? Fail(failure) : Reading(3, 4));

            AudiverisReading reading = await ConvertPdfAsync(runner);

            Assert.Equal(CreateScore(3, 4), reading.CompressedMusicXml);
        }
    }

    [Fact]
    public async Task ConvertAsync_EveryReadingFails_ReportsWhatWentWrongAt300Dpi()
    {
        var runner = new FakePdfRunner(resolution => Fail(resolution == "300" ? "two scores" : "timeout"));

        await Assert.ThrowsAsync<NotSupportedException>(() => ConvertPdfAsync(runner));
    }

    [Fact]
    public async Task ConvertAsync_PdfNeedsTooMuchMemory_IsStoppedForThat()
    {
        var runner = new FakePdfRunner(_ => Fail("memory"));

        var exception = await Assert.ThrowsAsync<ImportStoppedException>(() => ConvertPdfAsync(runner));

        Assert.Equal(ImportLimit.Memory, exception.Limit);
    }

    [Fact]
    public async Task ConvertAsync_ImageNeedsTooMuchMemory_IsStoppedForThat()
    {
        var runner = new FakeAudiverisProcessRunner(_ => new AudiverisProcessResult(3, string.Empty, OutOfMemory));
        using Image<L8> image = ScorePhotoGeometryTests.CreatePage(curved: false);
        await using var source = new MemoryStream();
        await image.SaveAsPngAsync(source);
        source.Position = 0;

        var exception = await Assert.ThrowsAsync<ImportStoppedException>(() =>
            CreateConverter(runner).ConvertAsync(source, "photo.png", CancellationToken.None, CancellationToken.None));

        Assert.Equal(ImportLimit.Memory, exception.Limit);
    }

    // Without a limit, Audiveris uses the one of its own installation.
    [Theory]
    [InlineData(1024, "-Xmx1024m -XX:+ExitOnOutOfMemoryError")]
    [InlineData(null, null)]
    public async Task ConvertAsync_MemoryLimit_HoldsForEveryReading(int? megabytes, string? expected)
    {
        var runner = new FakePdfRunner(_ => Reading(3));

        await ConvertPdfAsync(runner, memoryLimitMegabytes: megabytes);

        Assert.All(runner.Commands, command => Assert.Equal(expected, command.JavaOptions));
    }

    [Theory]
    [InlineData(5, 2)]
    [InlineData(6, 1)]
    public async Task ConvertAsync_LongPdf_IsReadOnceAt300Dpi(int pages, int readings)
    {
        var runner = new FakePdfRunner(_ => Reading(3));

        await ConvertPdfAsync(runner, pages);

        Assert.Equal(readings, runner.Commands.Count);
        Assert.Contains("300", runner.Resolutions);
    }

    // A piece that prints the "3" of its triplets only once gets overfull bars unless Audiveris may assume the rest.
    [Fact]
    public async Task ConvertAsync_BestReadingHasOverfullBars_RetriesItWithImpliedTriplets()
    {
        var runner = new FakePdfRunner(reading => reading switch
        {
            "300" => Reading(4, 4, 4),
            "350" => Reading(4, 4, 3),
            "350 triplets" => Reading(3, 3, 4),
            _ => throw new InvalidOperationException(reading),
        });

        AudiverisReading kept = await ConvertPdfAsync(runner);

        Assert.Equal(CreateScore(3, 3, 4), kept.CompressedMusicXml);
        Assert.Equal(3, runner.Commands.Count);
    }

    // A bar that the kept reading got wrong can be right in one of them.
    [Fact]
    public async Task ConvertAsync_SeveralReadings_PassesTheOthersAlongBestFirst()
    {
        var runner = new FakePdfRunner(reading => reading switch
        {
            "300" => Reading(4, 4, 4),
            "350" => Reading(4, 4, 3),
            _ => Reading(3, 3, 4),
        });

        AudiverisReading kept = await ConvertPdfAsync(runner);

        Assert.Equal([CreateScore(4, 4, 3), CreateScore(4, 4, 4)], kept.OtherReadings.Select(other => other.CompressedMusicXml));
    }

    // The repair compares a reading with its pages: what Audiveris recognized there and what the PDF prints.
    [Theory]
    [InlineData(1)]
    [InlineData(6)]
    public async Task ConvertAsync_Pdf_PassesTheProjectsAndThePdfAlong(int pages)
    {
        var runner = new FakePdfRunner(reading => Reading(3) with { Projects = [Encoding.UTF8.GetBytes(reading)] });

        AudiverisReading kept = await ConvertPdfAsync(runner, pages);

        Assert.Equal("300", Encoding.UTF8.GetString(kept.Project!));
        Assert.StartsWith("%PDF-1.4", Encoding.UTF8.GetString(kept.Pdf!), StringComparison.Ordinal);
        Assert.Equal(pages == 1 ? ["350"] : [], kept.OtherReadings.Select(other => Encoding.UTF8.GetString(other.Project!)));
        Assert.All(kept.OtherReadings, other => Assert.Same(kept.Pdf, other.Pdf));
    }

    // It cannot be told which of them belongs to the score.
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task ConvertAsync_NotExactlyOneProject_PassesNoneAlong(int projects)
    {
        var runner = new FakePdfRunner(_ => Reading(3) with { Projects = [.. Enumerable.Repeat(new byte[] { 1 }, projects)] });

        Assert.Null((await ConvertPdfAsync(runner)).Project);
    }

    [Fact]
    public async Task ConvertAsync_OtherReadingFailed_IsNotPassedAlong()
    {
        var runner = new FakePdfRunner(reading => reading == "350" ? Fail("not loadable") : Reading(3, 2));

        Assert.Empty((await ConvertPdfAsync(runner)).OtherReadings);
    }

    [Fact]
    public async Task ConvertAsync_BestReadingHasOnlyShortBars_IsNotRetried()
    {
        var runner = new FakePdfRunner(reading => reading == "300" ? Reading(3, 2, 3) : Reading(4, 4, 4));

        await ConvertPdfAsync(runner);

        Assert.Equal(2, runner.Commands.Count);
    }

    [Theory]
    [InlineData(new[] { 4, 3, 3 })]
    [InlineData(new[] { 2, 2, 3 })]
    [InlineData(null)]
    public async Task ConvertAsync_RetryIsNoBetterOrFails_KeepsTheFirstReading(int[]? retried)
    {
        var runner = new FakePdfRunner(reading =>
            reading != "300 triplets" ? Reading(3, 3, 4) : retried is null ? Fail("timeout") : Reading(retried));

        AudiverisReading kept = await ConvertPdfAsync(runner);

        Assert.Equal(CreateScore(3, 3, 4), kept.CompressedMusicXml);
        Assert.Equal(3, runner.Commands.Count);
    }

    [Fact]
    public async Task ConvertAsync_Cancelled_StopsWithoutKeepingAReadingOrItsFiles()
    {
        using var cancellation = new CancellationTokenSource();
        var runner = new FakePdfRunner(resolution =>
        {
            if (resolution == "300")
            {
                return Reading(3);
            }

            cancellation.Cancel();
            throw new OperationCanceledException(cancellation.Token);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ConvertPdfAsync(runner, cancellationToken: cancellation.Token, turn: cancellation.Token));

        Assert.All(runner.Commands, command => Assert.False(Directory.Exists(Path.GetDirectoryName(command.Arguments[^1]))));
    }

    // A retry only improves the score, so an import that has no time left for it is as good as one that needs none.
    [Theory]
    [InlineData("350")]
    [InlineData("300 triplets")]
    public async Task ConvertAsync_TurnEndsDuringAnotherReading_KeepsTheFinishedOne(string unfinished)
    {
        using var turn = new CancellationTokenSource();
        using var hasFinished = new ManualResetEventSlim();
        var runner = new FakePdfRunner(reading =>
        {
            if (reading == unfinished)
            {
                hasFinished.Wait(TimeSpan.FromSeconds(10));
                turn.Cancel();
                throw new OperationCanceledException(turn.Token);
            }

            hasFinished.Set();
            return Reading(3, 3, 4);
        });

        AudiverisReading kept = await ConvertPdfAsync(runner, turn: turn.Token);

        Assert.Equal(CreateScore(3, 3, 4), kept.CompressedMusicXml);
    }

    [Theory]
    [InlineData("score.pdf")]
    [InlineData("photo.png")]
    public async Task ConvertAsync_TurnEndsAfterAFailedReading_Stops(string name)
    {
        using var turn = new CancellationTokenSource();
        int calls = 0;
        var runner = new FakeAudiverisProcessRunner(_ =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                return new AudiverisProcessResult(1, "no staves");
            }

            turn.Cancel();
            throw new OperationCanceledException(turn.Token);
        });
        await using var source = new MemoryStream();
        if (name.EndsWith(".pdf", StringComparison.Ordinal))
        {
            await source.WriteAsync("%PDF-1.4 <</Type/Page>>"u8.ToArray());
        }
        else
        {
            using Image<L8> image = ScorePhotoGeometryTests.CreatePage(curved: true);
            await image.SaveAsPngAsync(source);
        }

        source.Position = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CreateConverter(runner).ConvertAsync(source, name, turn.Token, CancellationToken.None));
    }

    [Fact]
    public async Task ConvertAsync_TurnEndsDuringTheRetryOfAPhoto_KeepsTheFirstReading()
    {
        using var turn = new CancellationTokenSource();
        byte[] score = new RecognizedPage(bars: 6).AddGoodBars(0, 1, 2, 3, 4, 5).CreateMusicXml();
        byte[] project = new RecognizedPage(bars: 3).AddGoodBars(0, 1, 2).CreateProject(sheet =>
            sheet.Descendants("system").Single().AddAfterSelf(new System.Xml.Linq.XElement(sheet.Descendants("system").Single())));
        int calls = 0;
        var runner = new FakeAudiverisProcessRunner(command =>
        {
            if (++calls > 1)
            {
                turn.Cancel();
                throw new OperationCanceledException(turn.Token);
            }

            string output = GetArgumentAfter(command.Arguments, "-output");
            File.WriteAllBytes(Path.Combine(output, "score.mxl"), score);
            File.WriteAllBytes(Path.Combine(output, "score.omr"), project);
            return new AudiverisProcessResult(0, string.Empty);
        });
        using Image<L8> image = ScorePhotoGeometryTests.CreatePage(curved: true);
        await using var source = new MemoryStream();
        await image.SaveAsPngAsync(source);
        source.Position = 0;

        AudiverisReading result = await CreateConverter(runner).ConvertAsync(source, "photo.png", turn.Token, CancellationToken.None);

        Assert.Equal(6, MusicXmlArchive.Open(result.CompressedMusicXml).Score.Descendants("measure").Count());
    }

    [Fact]
    public async Task ConvertAsync_InvalidPdf_DoesNotStartAudiveris()
    {
        var runner = new FakeAudiverisProcessRunner(_ => throw new InvalidOperationException());
        var converter = CreateConverter(runner);
        await using var source = new MemoryStream(new byte[1024].Concat("%PDF-"u8.ToArray()).ToArray());

        await Assert.ThrowsAsync<InvalidDataException>(() => converter.ConvertAsync(source, "score.pdf", CancellationToken.None, CancellationToken.None));
        Assert.Null(runner.Command);
    }

    [Fact]
    public async Task ConvertAsync_PdfWithSeveralMovements_ReportsPdfSplit()
    {
        var runner = new FakeAudiverisProcessRunner(command =>
        {
            string output = GetArgumentAfter(command.Arguments, "-output");
            File.WriteAllBytes(Path.Combine(output, "one.mxl"), [1]);
            File.WriteAllBytes(Path.Combine(output, "two.mxl"), [2]);
            return new AudiverisProcessResult(0, string.Empty);
        });
        var converter = CreateConverter(runner);
        await using var source = new MemoryStream("%PDF-1.7"u8.ToArray());

        var exception = await Assert.ThrowsAsync<NotSupportedException>(() => converter.ConvertAsync(source, "score.pdf", CancellationToken.None, CancellationToken.None));
        Assert.Contains("PDF", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConvertAsync_Jpeg_RunsBatchTranscriptionWithFingeringAndReturnsMxl()
    {
        byte[] expectedMusicXml = [0x50, 0x4b, 0x03, 0x04];
        byte[] imageBytes = await CreateImageBytesAsync(saveAsJpeg: true);
        var runner = new FakeAudiverisProcessRunner(command =>
        {
            string outputDirectory = GetArgumentAfter(command.Arguments, "-output");
            string inputPath = command.Arguments[^1];
            using var preparedImage = Image.Load<Rgba32>(inputPath);
            Assert.Equal(new Rgba32(255, 255, 255), preparedImage[0, 0]);
            File.WriteAllBytes(Path.Combine(outputDirectory, "piano-example.mxl"), expectedMusicXml);
            File.WriteAllBytes(Path.Combine(outputDirectory, "piano-example.omr"), [1, 2]);
            return new AudiverisProcessResult(0, string.Empty);
        });
        var converter = CreateConverter(runner, "custom-audiveris");
        await using var source = new MemoryStream(imageBytes);

        AudiverisReading result = await converter.ConvertAsync(source, "piano-example.jpg", CancellationToken.None, CancellationToken.None);

        Assert.Equal(expectedMusicXml, result.CompressedMusicXml);
        Assert.Equal([1, 2], result.Project);
        Assert.Null(result.Pdf);
        Assert.NotNull(runner.Command);
        Assert.Equal("custom-audiveris", runner.Command.ExecutablePath);
        Assert.Contains("-batch", runner.Command.Arguments);
        Assert.Contains("-transcribe", runner.Command.Arguments);
        Assert.Contains("-export", runner.Command.Arguments);
        Assert.Contains("org.audiveris.omr.sheet.ProcessingSwitches.fingerings=true", runner.Command.Arguments);
        Assert.Contains("org.audiveris.omr.sheet.ProcessingSwitches.lyrics=false", runner.Command.Arguments);
        Assert.DoesNotContain("org.audiveris.omr.sheet.ProcessingSwitches.indentations=false", runner.Command.Arguments);
        Assert.Equal([
            "-batch", "-transcribe", "-export",
            "-constant", "org.audiveris.omr.sheet.ProcessingSwitches.fingerings=true",
            "-constant", "org.audiveris.omr.sheet.ProcessingSwitches.lyrics=false",
            "-constant", "org.audiveris.omr.sheet.ProcessingSwitches.lyricsAboveStaff=false",
            "-output", GetArgumentAfter(runner.Command.Arguments, "-output"), "--", runner.Command.Arguments[^1],
        ], runner.Command.Arguments);
        Assert.Equal("--", runner.Command.Arguments[^2]);
        Assert.EndsWith(".png", runner.Command.Arguments[^1], StringComparison.OrdinalIgnoreCase);
        Assert.Equal(TimeSpan.FromMinutes(2), runner.Timeout);
    }

    [Fact]
    public async Task ConvertAsync_PhotoWithMissingSystem_PrefersTheReadingCoveringThePage()
    {
        RecognizedPage partial = new RecognizedPage(bars: 3).AddGoodBars(0, 1, 2);
        RecognizedPage complete = new RecognizedPage(bars: 6).AddGoodBars(0, 1, 2, 3, 4, 5);
        byte[] fullProject = partial.CreateProject(sheet => sheet.Descendants("system").Single().AddAfterSelf(new System.Xml.Linq.XElement(sheet.Descendants("system").Single())));
        int calls = 0;
        var runner = new FakeAudiverisProcessRunner(command =>
        {
            string output = GetArgumentAfter(command.Arguments, "-output");
            bool retry = ++calls > 1;
            File.WriteAllBytes(Path.Combine(output, "score.mxl"), (retry ? complete : partial).CreateMusicXml());
            File.WriteAllBytes(Path.Combine(output, "score.omr"), retry ? fullProject : partial.CreateProject());
            return new AudiverisProcessResult(0, string.Empty);
        });
        using Image<L8> image = ScorePhotoGeometryTests.CreatePage(curved: true);
        await using var source = new MemoryStream();
        await image.SaveAsPngAsync(source);
        source.Position = 0;

        AudiverisReading result = await CreateConverter(runner).ConvertAsync(source, "photo.png", CancellationToken.None, CancellationToken.None);

        Assert.Equal(2, calls);
        Assert.Equal(6, MusicXmlArchive.Open(result.CompressedMusicXml).Score.Descendants("measure").Count());
        Assert.Empty(result.OtherReadings);
    }

    [Fact]
    public async Task ConvertAsync_PhotoStillMissingASystemAfterRetry_RejectsIncompletePage()
    {
        RecognizedPage partial = new RecognizedPage(bars: 3).AddGoodBars(0, 1, 2);
        int calls = 0;
        var runner = new FakeAudiverisProcessRunner(command =>
        {
            calls++;
            string output = GetArgumentAfter(command.Arguments, "-output");
            File.WriteAllBytes(Path.Combine(output, "score.mxl"), partial.CreateMusicXml());
            File.WriteAllBytes(Path.Combine(output, "score.omr"), partial.CreateProject());
            return new AudiverisProcessResult(0, string.Empty);
        });
        using Image<L8> image = ScorePhotoGeometryTests.CreatePage(curved: true);
        await using var source = new MemoryStream();
        await image.SaveAsPngAsync(source);
        source.Position = 0;

        await Assert.ThrowsAsync<InvalidDataException>(() => CreateConverter(runner).ConvertAsync(source, "photo.png", CancellationToken.None, CancellationToken.None));
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task ConvertAsync_PhotoWithUnresolvedSymbol_RetriesAtALargerResolution()
    {
        RecognizedPage page = new RecognizedPage(bars: 3).AddGoodBars(0, 1, 2);
        byte[] score = new RecognizedPage(bars: 6).AddGoodBars(0, 1, 2, 3, 4, 5).CreateMusicXml();
        byte[] Project(bool uncertain) => page.CreateProject(sheet =>
        {
            if (uncertain) sheet.Descendants("head").First().SetAttributeValue("grade", "0.3");
            sheet.Descendants("system").Single().AddAfterSelf(new System.Xml.Linq.XElement(sheet.Descendants("system").Single()));
        });
        var widths = new List<int>();
        var runner = new FakeAudiverisProcessRunner(command =>
        {
            using Image<L8> prepared = Image.Load<L8>(command.Arguments[^1]);
            widths.Add(prepared.Width);
            string output = GetArgumentAfter(command.Arguments, "-output");
            File.WriteAllBytes(Path.Combine(output, "score.mxl"), score);
            File.WriteAllBytes(Path.Combine(output, "score.omr"), Project(widths.Count < 3));
            return new AudiverisProcessResult(0, string.Empty);
        });
        using Image<L8> image = ScorePhotoGeometryTests.CreatePage(curved: false);
        await using var source = new MemoryStream();
        await image.SaveAsPngAsync(source);
        source.Position = 0;

        AudiverisReading result = await CreateConverter(runner).ConvertAsync(source, "photo.png", CancellationToken.None, CancellationToken.None);

        Assert.Equal(3, widths.Count);
        Assert.Equal(image.Width * 3 / 2, widths[2]);
        Assert.Equal(2, result.OtherReadings.Count);
    }

    [Fact]
    public async Task ConvertAsync_AudiverisFailure_ThrowsReadableError()
    {
        var runner = new FakeAudiverisProcessRunner(_ =>
            new AudiverisProcessResult(1, "No staff lines found."));
        var converter = CreateConverter(runner);
        await using var source = new MemoryStream(await CreateImageBytesAsync(saveAsJpeg: false));

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => converter.ConvertAsync(source, "score.png", CancellationToken.None, CancellationToken.None));

        Assert.Contains("No staff lines found.", exception.Message);
    }

    [Fact]
    public async Task ConvertAsync_NoMusicXmlOutput_ThrowsReadableError()
    {
        var runner = new FakeAudiverisProcessRunner(_ =>
            new AudiverisProcessResult(0, string.Empty));
        var converter = CreateConverter(runner);
        await using var source = new MemoryStream(await CreateImageBytesAsync(saveAsJpeg: true));

        var exception = await Assert.ThrowsAsync<InvalidDataException>(
            () => converter.ConvertAsync(source, "score.jpg", CancellationToken.None, CancellationToken.None));

        Assert.Contains("did not produce", exception.Message);
    }

    private static AudiverisImageScoreConverter CreateConverter(
        IAudiverisProcessRunner runner, string executable = "audiveris", int? memoryLimitMegabytes = null) => new(
        new AudiverisOptions(executable, TimeSpan.FromMinutes(2), memoryLimitMegabytes), runner, new AudiverisMusicXmlNormalizer(),
        NullLogger<AudiverisImageScoreConverter>.Instance);

    private static async Task<AudiverisReading> ConvertPdfAsync(
        FakePdfRunner runner, int pages = 1, CancellationToken cancellationToken = default, CancellationToken turn = default,
        int? memoryLimitMegabytes = null)
    {
        string pageObjects = string.Concat(Enumerable.Repeat("<</Type/Page>>", pages));
        await using var source = new MemoryStream(Encoding.Latin1.GetBytes("%PDF-1.4 " + pageObjects));
        return await CreateConverter(runner, memoryLimitMegabytes: memoryLimitMegabytes)
            .ConvertAsync(source, "score.pdf", turn, cancellationToken);
    }

    private static byte[] CreateScore(params int[] quartersPerBar) =>
        RecognizedScore.CreateThreeFour([.. quartersPerBar.Select((quarters, index) => ($"{index + 1}", quarters))]);

    private static FakeReading Reading(params int[] quartersPerBar) => new([CreateScore(quartersPerBar)]);

    private static FakeReading Fail(string failure) => failure switch
    {
        "exit" => new FakeReading([CreateScore(3)], ExitCode: 1),
        "no score" => new FakeReading([]),
        "two scores" => new FakeReading([CreateScore(3), CreateScore(3)]),
        "timeout" => throw new TimeoutException(),
        "memory" => new FakeReading([], OutOfMemory, ExitCode: 3),
        "not loadable" => new FakeReading([[1, 2, 3]]),
        _ => throw new ArgumentOutOfRangeException(nameof(failure), failure, null),
    };

    private static string? GetConstant(AudiverisCommand command, string name) =>
        command.Arguments.SingleOrDefault(argument => argument.StartsWith(name, StringComparison.Ordinal))?[name.Length..];

    private static string GetArgumentAfter(IReadOnlyList<string> arguments, string option)
    {
        int index = arguments.ToList().IndexOf(option);
        Assert.InRange(index, 0, arguments.Count - 2);
        return arguments[index + 1];
    }

    private static async Task<byte[]> CreateImageBytesAsync(bool saveAsJpeg)
    {
        var white = new Rgba32(255, 255, 255);
        var black = new Rgba32(0, 0, 0);
        using var image = new Image<Rgba32>(10, 10, white);
        for (int index = 0; index < image.Width; index++)
        {
            image[index, 0] = black;
            image[index, image.Height - 1] = black;
            image[0, index] = black;
            image[image.Width - 1, index] = black;
        }

        await using var stream = new MemoryStream();
        if (saveAsJpeg)
        {
            await image.SaveAsJpegAsync(stream);
        }
        else
        {
            await image.SaveAsPngAsync(stream);
        }

        return stream.ToArray();
    }

    private sealed class FakeAudiverisProcessRunner(
        Func<AudiverisCommand, AudiverisProcessResult> resultFactory) : IAudiverisProcessRunner
    {
        internal AudiverisCommand? Command { get; private set; }

        internal TimeSpan Timeout { get; private set; }

        public Task<AudiverisProcessResult> RunAsync(
            AudiverisCommand command,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            Command = command;
            Timeout = timeout;
            return Task.FromResult(resultFactory(command));
        }
    }

    /// <param name="Scores">The archives Audiveris writes; one when all goes well.</param>
    private sealed record FakeReading(IReadOnlyList<byte[]> Scores, string Log = "", int ExitCode = 0)
    {
        internal IReadOnlyList<byte[]> Projects { get; init; } = [];
    }

    /// <summary>
    /// Answers each reading of a PDF by what it asks for, such as "350" or "350 triplets", on a thread of its own as a real
    /// process would.
    /// </summary>
    private sealed class FakePdfRunner(Func<string, FakeReading> read) : IAudiverisProcessRunner
    {
        private readonly ConcurrentQueue<AudiverisCommand> commands = new();

        internal IReadOnlyCollection<AudiverisCommand> Commands => commands;

        internal IEnumerable<string?> Resolutions => commands.Select(command => GetConstant(command, PdfResolution));

        public Task<AudiverisProcessResult> RunAsync(
            AudiverisCommand command,
            TimeSpan timeout,
            CancellationToken cancellationToken) => Task.Run(() =>
        {
            commands.Enqueue(command);
            bool hasImpliedTriplets = command.Arguments.Contains(ImpliedTriplets);
            FakeReading reading = read(GetConstant(command, PdfResolution) + (hasImpliedTriplets ? " triplets" : string.Empty));
            foreach (var (index, score) in reading.Scores.Index())
            {
                File.WriteAllBytes(Path.Combine(GetArgumentAfter(command.Arguments, "-output"), $"score-{index}.mxl"), score);
            }

            foreach (var (index, project) in reading.Projects.Index())
            {
                File.WriteAllBytes(Path.Combine(GetArgumentAfter(command.Arguments, "-output"), $"score-{index}.omr"), project);
            }

            return new AudiverisProcessResult(reading.ExitCode, string.Empty, reading.Log);
        }, CancellationToken.None);
    }
}
