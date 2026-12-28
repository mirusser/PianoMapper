using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PianoMapper.Music;
using PianoMapper.Server.Omr;
using Xunit.Abstractions;

namespace PianoMapper.Tests.IntegrationTests;

[Trait("Category", "LiveApi")]
public sealed class LiveAiComplexPdfEvaluationTests(ITestOutputHelper output)
{
    [LiveAiFact]
    public async Task Evaluate_ComplexPdfCorpus_SavesRecognitionAndReviewArtifacts()
    {
        string fixtureRoot = Path.Combine(AppContext.BaseDirectory, "Fixtures", "complex-score-import");
        string outputRoot = Path.GetFullPath(RequiredEnvironment("PIANOMAPPER_AI_EVALUATION_OUTPUT"));
        string directory = Path.Combine(outputRoot, $"complex-pdf-evaluation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);

        var runner = new AudiverisProcessRunner();
        var converter = new AudiverisImageScoreConverter(new AudiverisOptions(
            RequiredEnvironment("Omr__AudiverisExecutable"), TimeSpan.FromMinutes(5)), runner, new AudiverisMusicXmlNormalizer(),
            NullLogger<AudiverisImageScoreConverter>.Instance);
        var renderer = new PdfBoxPageRenderer(new PdfRendererOptions(
            RequiredEnvironment("Omr__JavaExecutable"), RequiredEnvironment("Omr__PdfRendererClassPath"),
            TimeSpan.FromMinutes(2)), runner);
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };
        string key = RequiredEnvironment("OPENROUTER_API_KEY");
        var client = new OpenRouterScoreReviewClient(http, new OpenRouterScoreReviewOptions(true,
            RequiredEnvironment("AiScoreReview__Model"),
            new Uri(Environment.GetEnvironmentVariable("AiScoreReview__Endpoint") ?? OpenRouterScoreReviewOptions.DefaultEndpoint),
            TimeSpan.FromMinutes(3)), TimeProvider.System, NullLogger<OpenRouterScoreReviewClient>.Instance);

        string? selectedCase = Environment.GetEnvironmentVariable("PIANOMAPPER_COMPLEX_PDF_CASE");
        string[] cases = Directory.EnumerateFiles(fixtureRoot, "*.pdf")
            .Where(path => selectedCase is null || Path.GetFileNameWithoutExtension(path) == selectedCase)
            .Order(StringComparer.Ordinal).ToArray();
        Assert.NotEmpty(cases);
        foreach (string path in cases)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            string caseDirectory = Path.Combine(directory, name);
            Directory.CreateDirectory(caseDirectory);
            var elapsed = Stopwatch.StartNew();
            string status;
            ScoreReviewUsage? usage = null;
            int? operationCount = null;
            int? unsupportedCount = null;
            int? measureCount = null;
            AiScoreErrorReport? errors = null;
            string? referenceFailure = null;
            try
            {
                byte[] pdf = await File.ReadAllBytesAsync(path);
                using var input = new MemoryStream(pdf, writable: false);
                AudiverisReading reading = await converter.ConvertAsync(input, Path.GetFileName(path), CancellationToken.None, CancellationToken.None);
                await File.WriteAllBytesAsync(Path.Combine(caseDirectory, "recognized.mxl"), reading.CompressedMusicXml);
                byte[] baseline = new AudiverisRhythmRepair(
                    new AudiverisMusicXmlNormalizer(), NullLogger<AudiverisRhythmRepair>.Instance).NormalizeAndRepair(reading, CancellationToken.None);
                await File.WriteAllBytesAsync(Path.Combine(caseDirectory, "original.mxl"), baseline);
                Score original = ReadScore(baseline, name);
                measureCount = original.Measures.Count;
                Score? reference = null;
                string referencePath = Path.ChangeExtension(path, ".musicxml");
                if (File.Exists(referencePath))
                {
                    try
                    {
                        reference = new MusicXmlScoreReader().Read(referencePath);
                        errors = AiScoreErrorComparison.Compare(reference, original, null);
                    }
                    catch (Exception exception) when (exception is NotSupportedException or InvalidDataException)
                    {
                        referenceFailure = exception.Message;
                    }
                }

                IReadOnlyList<byte[]> pages = await renderer.RenderAsync(pdf, CancellationToken.None);
                for (int i = 0; i < pages.Count; i++)
                {
                    await File.WriteAllBytesAsync(Path.Combine(caseDirectory, $"page-{i + 1}.png"), pages[i]);
                }

                ScoreReviewResult review = await client.ReviewAsync(
                    pages.Select(page => new ScoreReviewImage(page, "image/png")).ToArray(),
                    MusicXmlArchive.Open(baseline).BuildReviewXml(), key, CancellationToken.None);
                usage = review.Usage;
                await File.WriteAllTextAsync(Path.Combine(caseDirectory, "review.json"), review.Content);
                using var response = JsonDocument.Parse(review.Content);
                operationCount = response.RootElement.GetProperty("operations").GetArrayLength();
                unsupportedCount = response.RootElement.GetProperty("unsupportedChanges").GetArrayLength();
                Score improved = original;
                if (operationCount > 0 || unsupportedCount > 0)
                {
                    byte[] corrected = new MusicXmlCorrectionPatcher().Apply(baseline, name, review.Content);
                    if (operationCount > 0)
                    {
                        await File.WriteAllBytesAsync(Path.Combine(caseDirectory, "improved.mxl"), corrected);
                        improved = ReadScore(corrected, name);
                    }
                }

                status = (operationCount, unsupportedCount) switch
                {
                    (0, 0) => "no_changes",
                    (0, _) => "unsupported_only",
                    (_, 0) => "improved",
                    _ => "partially_improved",
                };
                if (reference is not null)
                {
                    errors = AiScoreErrorComparison.Compare(reference, original, improved);
                }
            }
            catch (ScoreReviewException exception)
            {
                status = $"review_failed ({exception.Failure})";
            }
            catch (ScoreCorrectionException exception)
            {
                status = $"validation_failed ({exception.Reason}): {exception.Message}";
            }
            catch (Exception exception) when (exception is InvalidDataException or NotSupportedException or TimeoutException)
            {
                status = $"import_failed: {exception.Message}";
            }

            await File.WriteAllTextAsync(Path.Combine(caseDirectory, "result.json"), JsonSerializer.Serialize(new
            {
                name, status, measureCount, operationCount, unsupportedCount, elapsedMilliseconds = elapsed.ElapsedMilliseconds,
                usage, errors, referenceFailure,
            }, new JsonSerializerOptions { WriteIndented = true }));
            output.WriteLine($"{name}: {status}; measures {measureCount}; operations {operationCount}; manual {unsupportedCount}; {elapsed.ElapsedMilliseconds} ms; cost {usage?.CostUsd} USD");
        }

        output.WriteLine($"Evaluation outputs: {directory}");
    }

    private static Score ReadScore(byte[] archive, string name)
    {
        using var stream = new MemoryStream(archive, writable: false);
        return new MusicXmlScoreReader().Read(stream, name + ".mxl");
    }

    private static string RequiredEnvironment(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Set {name} before running the live evaluation.");
}
