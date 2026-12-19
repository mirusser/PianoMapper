using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PianoMapper.Music;
using PianoMapper.Server.Omr;
using Xunit.Abstractions;

namespace PianoMapper.Tests.IntegrationTests;

/// <summary>
/// The billed live evaluation of AI review on the fixture set. Each case reviews one image against one baseline and
/// counts corrected, introduced and untouched errors against the reference MusicXML (see
/// <see cref="AiScoreErrorComparison"/>). Counts are a measure, not a verdict: the notes still ask for a manual look.
/// </summary>
[Trait("Category", "LiveApi")]
public sealed class LiveAiScoreReviewEvaluationTests(ITestOutputHelper output)
{
    private static readonly TimeSpan ReviewTimeout = TimeSpan.FromSeconds(120);
    private static readonly JsonSerializerOptions ReportOptions = new() { WriteIndented = true };

    [LiveAiFact]
    public async Task Evaluate_ConfiguredFixtureSet_WritesMeasuredResultsForManualJudgment()
    {
        string key = RequiredEnvironment("AiScoreReview__ApiKey");
        string model = RequiredEnvironment("AiScoreReview__Model");
        string outputRoot = RequiredEnvironment("PIANOMAPPER_AI_EVALUATION_OUTPUT");
        string endpointText = Environment.GetEnvironmentVariable("AiScoreReview__Endpoint") ?? OpenRouterScoreReviewOptions.DefaultEndpoint;
        if (!Uri.TryCreate(endpointText, UriKind.Absolute, out Uri? endpoint) || endpoint.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(endpoint.UserInfo) || !string.IsNullOrEmpty(endpoint.Query) || !string.IsNullOrEmpty(endpoint.Fragment))
        {
            throw new InvalidOperationException("The evaluation endpoint must be an HTTPS URL without credentials, query, or fragment.");
        }

        if (!Path.IsPathFullyQualified(outputRoot))
        {
            throw new InvalidOperationException("The evaluation output path must be absolute.");
        }

        int runs = int.TryParse(Environment.GetEnvironmentVariable("PIANOMAPPER_AI_EVALUATION_RUNS"), out int configuredRuns)
            ? configuredRuns : 1;
        if (runs is < 1 or > 5)
        {
            throw new InvalidOperationException("Evaluation runs must be between 1 and 5.");
        }

        string directory = Path.Combine(outputRoot, $"ai-score-evaluation-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        string fixtureRoot = Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import");
        var cases = new[]
        {
            (Name: "clean-control", Image: "clean.png", Baseline: "clean.musicxml", Reference: "clean.musicxml"),
            (Name: "clean-audiveris", Image: "clean.png", Baseline: "clean-audiveris.mxl", Reference: "clean.musicxml"),
            (Name: "clean-blurred", Image: "clean-blurred.png", Baseline: "clean-blurred-audiveris.mxl", Reference: "clean.musicxml"),
            (Name: "synthetic-errors", Image: "clean.png", Baseline: "synthetic-errors.musicxml", Reference: "clean.musicxml"),
            (Name: "dense-audiveris", Image: "dense.png", Baseline: "dense-audiveris.mxl", Reference: "dense.musicxml"),
            (Name: "dense-blurred", Image: "dense-blurred.png", Baseline: "dense-blurred-audiveris.mxl", Reference: "dense.musicxml"),
        };
        using var recorder = new ResponseRecorder(new HttpClientHandler { AllowAutoRedirect = false });
        using var httpClient = new HttpClient(recorder) { Timeout = Timeout.InfiniteTimeSpan };
        var client = new OpenRouterScoreReviewClient(httpClient,
            new OpenRouterScoreReviewOptions(true, key, model, endpoint, ReviewTimeout),
            TimeProvider.System, NullLogger<OpenRouterScoreReviewClient>.Instance);
        var observations = new List<EvaluationObservation>();
        var notes = new StringBuilder(
            "# Manual review\n\n" +
            "Counts below compare every event's existence, rest or note, pitch, rhythm and fingering with the reference " +
            "MusicXML, matched by measure, staff and onset (same pitch first; see AiScoreErrorComparison). They do not " +
            "judge whether the changes left to the learner were described sensibly, whether the model covered the whole " +
            "page, or layout, nor marks the counts ignore (slurs, articulations). Compare each image with the baseline and " +
            "improved files before drawing a conclusion.\n\n");

        foreach (var item in cases)
        {
            for (int iteration = 1; iteration <= runs; iteration++)
            {
                string runName = $"{item.Name}-{iteration}";
                byte[] image = await File.ReadAllBytesAsync(Path.Combine(fixtureRoot, item.Image));
                byte[] source = await File.ReadAllBytesAsync(Path.Combine(fixtureRoot, item.Baseline));
                byte[] baseline = item.Baseline.EndsWith(".mxl", StringComparison.Ordinal) ? source : WrapXml(source);
                Score reference = ReadScore(await File.ReadAllBytesAsync(Path.Combine(fixtureRoot, item.Reference)), item.Reference);
                // The baseline is always an archive by now, so it is read as .mxl whatever the fixture's own extension.
                Score baselineScore = ReadScore(baseline, Path.ChangeExtension(item.Baseline, ".mxl"));
                var archive = MusicXmlArchive.Open(baseline);
                recorder.Clear();
                var clock = Stopwatch.StartNew();
                ScoreReviewResult? result = null;
                Score? improvedScore = null;
                string status;
                string? improvedFile = null;
                int? operations = null;
                IReadOnlyList<string> manualFixes = [];
                try
                {
                    result = await client.ReviewAsync([new ScoreReviewImage(image, "image/png")], archive.BuildReviewXml(), CancellationToken.None);
                    await File.WriteAllTextAsync(Path.Combine(directory, runName + ".response.json"), result.Content);
                    using var review = JsonDocument.Parse(result.Content);
                    operations = review.RootElement.GetProperty("operations").GetArrayLength();
                    var unsupportedChanges = review.RootElement.GetProperty("unsupportedChanges");
                    if (operations == 0 && unsupportedChanges.GetArrayLength() == 0)
                    {
                        status = "no_changes";
                        improvedScore = baselineScore;
                    }
                    else
                    {
                        // Like the import, the patcher checks every target, the unsupported changes' too.
                        byte[] improved = new MusicXmlCorrectionPatcher().Apply(baseline, runName, result.Content);
                        manualFixes = ScoreReviewSummary.ManualFixes(unsupportedChanges);
                        if (operations == 0)
                        {
                            status = "unsupported_only";
                            improvedScore = baselineScore;
                        }
                        else
                        {
                            improvedFile = runName + ".mxl";
                            await File.WriteAllBytesAsync(Path.Combine(directory, improvedFile), improved);
                            improvedScore = ReadScore(improved, improvedFile);
                            status = manualFixes.Count == 0 ? "improved" : "partially_improved";
                        }
                    }
                }
                catch (ScoreReviewException exception)
                {
                    status = exception.Failure.ToString();
                    await SaveRawResponseAsync(directory, runName, recorder);
                }
                catch (ScoreCorrectionException exception)
                {
                    status = $"validation_failed ({exception.Reason})";
                    await SaveRawResponseAsync(directory, runName, recorder);
                }

                clock.Stop();
                var errors = AiScoreErrorComparison.Compare(reference, baselineScore, improvedScore);
                observations.Add(new EvaluationObservation(runName, item.Image, item.Baseline, item.Reference, status,
                    operations, manualFixes, clock.ElapsedMilliseconds, result?.Usage, improvedFile, errors));
                notes.Append(CultureInfo.InvariantCulture,
                    $"## {runName}: {status}\n\n- Baseline errors: {errors.BaselineErrors}\n- Corrected: {errors.Corrected}\n" +
                    $"- Introduced: {errors.Introduced}\n- Untouched: {errors.Untouched}\n" +
                    $"- Changed but still wrong: {errors.ChangedButStillWrong}\n- Manual check of coverage and justification: pending\n\n");
                foreach (string fix in manualFixes)
                {
                    notes.Append(CultureInfo.InvariantCulture, $"  - left to the learner: {fix}\n");
                }

                foreach (string error in errors.Errors)
                {
                    notes.Append(CultureInfo.InvariantCulture, $"  - {error}\n");
                }

                notes.Append('\n');
                output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{runName}: {status}; operations {operations?.ToString(CultureInfo.InvariantCulture) ?? "-"}; " +
                    $"unsupported changes {manualFixes.Count}; " +
                    $"baseline errors {errors.BaselineErrors}, corrected {errors.Corrected}, introduced {errors.Introduced}, " +
                    $"untouched {errors.Untouched}, changed but still wrong {errors.ChangedButStillWrong}; " +
                    $"{clock.ElapsedMilliseconds} ms; model {result?.Usage.Model ?? "-"}; provider {result?.Usage.Provider ?? "-"}; " +
                    $"tokens {result?.Usage.InputTokens}/{result?.Usage.OutputTokens}; cost {result?.Usage.CostUsd} USD"));
            }
        }

        var report = new { requestedModel = model, observations };
        await File.WriteAllTextAsync(Path.Combine(directory, "results.json"), JsonSerializer.Serialize(report, ReportOptions));
        await File.WriteAllTextAsync(Path.Combine(directory, "manual-review.md"), notes.ToString());
        output.WriteLine($"Evaluation outputs: {directory}");
        output.WriteLine("Failed calls may still be billed without reported cost; check the provider's activity log.");
    }

    private static async Task SaveRawResponseAsync(string directory, string runName, ResponseRecorder recorder)
    {
        if (recorder.LastBody is { } body)
        {
            await File.WriteAllTextAsync(Path.Combine(directory, runName + ".raw-response.json"), body);
        }
    }

    private static Score ReadScore(byte[] bytes, string name)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return new MusicXmlScoreReader().Read(stream, name);
    }

    private static string RequiredEnvironment(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value
        : throw new InvalidOperationException($"Set {name} before running the live evaluation.");

    private static byte[] WrapXml(byte[] xml)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var writer = new StreamWriter(archive.CreateEntry("META-INF/container.xml").Open(), Encoding.UTF8))
            {
                writer.Write("<container><rootfiles><rootfile full-path=\"score.xml\" /></rootfiles></container>");
            }

            using var entry = archive.CreateEntry("score.xml").Open();
            entry.Write(xml);
        }

        return stream.ToArray();
    }

    private sealed record EvaluationObservation(
        string Case, string Image, string Baseline, string Reference, string Status, int? Operations,
        IReadOnlyList<string> UnsupportedChanges, long LatencyMilliseconds, ScoreReviewUsage? Usage, string? ImprovedFile,
        AiScoreErrorReport Errors);

    /// <summary>Keeps the provider's last raw answer, so a run the client rejected can still be inspected.</summary>
    private sealed class ResponseRecorder(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        internal string? LastBody { get; private set; }

        internal void Clear() => LastBody = null;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = await base.SendAsync(request, cancellationToken);
            await response.Content.LoadIntoBufferAsync(cancellationToken);
            LastBody = await response.Content.ReadAsStringAsync(cancellationToken);
            return response;
        }
    }
}
