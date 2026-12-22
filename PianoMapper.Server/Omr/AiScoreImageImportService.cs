using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Npgsql;
using PianoMapper.Music;
using PianoMapper.Scores;
using PianoMapper.Server.Persistence;

namespace PianoMapper.Server.Omr;

/// <summary>
/// One AI image import: convert, review, apply validated corrections, and save the original alone or with its
/// AI-improved version. A review may leave changes it cannot make to the learner: its valid operations still apply,
/// and those changes are kept as manual fixes. Every failure keeps the original; review outcomes are logged by the
/// review client, rejected corrections and storage failures here, never with the image, the score or the model output.
/// </summary>
internal sealed class AiScoreImageImportService(
    IImageScoreConverter converter,
    AudiverisRhythmRepair rhythmRepair,
    IPdfPageRenderer pdfPageRenderer,
    OpenRouterScoreReviewClient reviewClient,
    MusicXmlCorrectionPatcher patcher,
    ScoreArtifactRepository artifacts,
    ILogger<AiScoreImageImportService> logger)
{
    /// <param name="apiKey">The learner's OpenRouter key, already confirmed with OpenRouter; it pays for the review.</param>
    internal async Task<ScoreImageAiResult> ImportAsync(
        byte[] image, string sourceName, string contentType, Guid importId, string apiKey, CancellationToken cancellationToken)
    {
        byte[] hash = HashRequest(image, sourceName, contentType);
        bool isStorageUnavailable = false;
        try
        {
            var existing = await artifacts.FindImportAsync(importId, hash, cancellationToken).ConfigureAwait(false);
            if (existing is not null)
            {
                // The log of that import is gone, so only the measures that do not add up can still be named.
                return await ReadSavedAsync(existing, string.Empty, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (IsStorageFailure(exception))
        {
            logger.LogError(exception, "Could not look up the AI score import; the original will be returned unsaved");
            isStorageUnavailable = true;
        }

        using var imageStream = new MemoryStream(image, writable: false);
        AudiverisReading reading = await converter.ConvertAsync(imageStream, sourceName, cancellationToken).ConfigureAwait(false);
        byte[] baseline = rhythmRepair.NormalizeAndRepair(reading, cancellationToken);
        if (isStorageUnavailable)
        {
            return Unsaved(baseline, reading.Log);
        }

        string title = Path.GetFileNameWithoutExtension(sourceName);
        using var baselineStream = new MemoryStream(baseline, writable: false);
        Score originalScore = new MusicXmlScoreReader().Read(baselineStream, title + ".mxl");
        ReviewOutcome review = await ReviewAsync(image, contentType, baseline, title, apiKey, cancellationToken).ConfigureAwait(false);
        try
        {
            ScoreImportRecord saved = review.Improved is { } improved
                ? await artifacts.CreateImportPairAsync(importId, hash, originalScore, baseline, improved.Score, improved.Archive,
                    review.Summary, review.ManualFixes, cancellationToken).ConfigureAwait(false)
                : await artifacts.CreateOriginalImportAsync(importId, hash, originalScore, baseline, review.Status,
                    review.Summary, review.ManualFixes, cancellationToken).ConfigureAwait(false);
            return await ReadSavedAsync(saved, reading.Log, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsStorageFailure(exception))
        {
            logger.LogError(exception, "Could not save the AI score import ({Status}); the original was returned unsaved", review.Status);
            return Unsaved(baseline, reading.Log);
        }
    }

    private async Task<ReviewOutcome> ReviewAsync(
        byte[] image, string contentType, byte[] baseline, string title, string apiKey, CancellationToken cancellationToken)
    {
        try
        {
            var archive = MusicXmlArchive.Open(baseline);
            IReadOnlyList<ScoreReviewImage> images;
            if (contentType == ScoreImageApi.PdfMediaType)
            {
                try
                {
                    var pages = await pdfPageRenderer.RenderAsync(image, cancellationToken).ConfigureAwait(false);
                    images = pages.Select(page => new ScoreReviewImage(page, "image/png")).ToArray();
                }
                catch (PdfRendererUnavailableException exception)
                {
                    logger.LogWarning("PDF rendering is unavailable ({ExceptionType}); the original was kept", exception.GetType().Name);
                    return new ReviewOutcome(ScoreImageAiStatus.Unavailable, "AI improvement is unavailable. The original was saved.", null, []);
                }
                catch (Exception exception) when (exception is PdfRendererException or TimeoutException or IOException)
                {
                    logger.LogWarning("PDF rendering failed ({ExceptionType}); the original was kept", exception.GetType().Name);
                    return new ReviewOutcome(ScoreImageAiStatus.ImprovementFailed, "AI improvement failed. The original was saved.", null, []);
                }
            }
            else
            {
                images = [new ScoreReviewImage(image, contentType)];
            }
            ScoreReviewResult review = await reviewClient.ReviewAsync(images, archive.BuildReviewXml(), apiKey, cancellationToken)
                .ConfigureAwait(false);
            using var json = JsonDocument.Parse(review.Content);
            var operations = json.RootElement.GetProperty("operations");
            var unsupportedChanges = json.RootElement.GetProperty("unsupportedChanges");
            string summary = ScoreReviewSummary.Create(operations);
            if (operations.GetArrayLength() == 0 && unsupportedChanges.GetArrayLength() == 0)
            {
                // Nothing to change: an identical second copy would only look like an improvement.
                return new ReviewOutcome(ScoreImageAiStatus.NoChanges, summary, null, []);
            }

            // The patcher checks every target, the unsupported changes' too, before anything is kept or listed.
            byte[] improved = patcher.Apply(baseline, title, review.Content);
            IReadOnlyList<string> manualFixes = ScoreReviewSummary.ManualFixes(unsupportedChanges);
            if (operations.GetArrayLength() == 0)
            {
                // Only changes the review cannot make: nothing improves, so the original is saved alone with the list.
                return new ReviewOutcome(ScoreImageAiStatus.ImprovementFailed,
                    "The AI review found only changes it cannot make. The original was saved.", null, manualFixes);
            }

            using var improvedStream = new MemoryStream(improved, writable: false);
            Score improvedScore = new MusicXmlScoreReader().Read(improvedStream, title + ScoreImageApi.ImprovedTitleSuffix + ".mxl");
            var status = manualFixes.Count == 0 ? ScoreImageAiStatus.Improved : ScoreImageAiStatus.PartiallyImproved;
            return new ReviewOutcome(status, summary, new ImprovedVersion(improvedScore, improved), manualFixes);
        }
        catch (ScoreReviewException exception)
        {
            return exception.Failure switch
            {
                ScoreReviewFailure.Unavailable => new ReviewOutcome(ScoreImageAiStatus.Unavailable,
                    "AI improvement is unavailable. The original was saved.", null, []),
                ScoreReviewFailure.Timeout => new ReviewOutcome(ScoreImageAiStatus.TimedOut,
                    "AI review timed out. The original was saved.", null, []),
                ScoreReviewFailure.CreditUsedUp => new ReviewOutcome(ScoreImageAiStatus.ImprovementFailed,
                    "Your OpenRouter credit ran out during the AI review. The original was saved.", null, []),
                _ => new ReviewOutcome(ScoreImageAiStatus.ImprovementFailed,
                    "AI improvement failed. The original was saved.", null, []),
            };
        }
        catch (ScoreCorrectionException exception)
        {
            logger.LogWarning("AI score corrections were rejected ({Reason}); the original was kept", exception.Reason);
            return ValidationFailed();
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            logger.LogWarning("The score could not be prepared for AI review or read back ({ExceptionType}); the original was kept",
                exception.GetType().Name);
            return ValidationFailed();
        }
    }

    private async Task<ScoreImageAiResult> ReadSavedAsync(
        ScoreImportRecord saved, string log, CancellationToken cancellationToken)
    {
        byte[]? original = (await artifacts.FindAsync(saved.OriginalId, cancellationToken).ConfigureAwait(false))?.Content;
        byte[]? improved = saved.ImprovedId is Guid id
            ? (await artifacts.FindAsync(id, cancellationToken).ConfigureAwait(false))?.Content
            : null;
        bool wasDeleted = original is null || (saved.ImprovedId is not null && improved is null);
        return new ScoreImageAiResult(wasDeleted ? ScoreImageAiStatus.PreviouslyDeleted : saved.Status,
            original, improved, original is null ? null : saved.OriginalId,
            improved is null ? null : saved.ImprovedId,
            wasDeleted ? "A previously saved score version was deleted." : saved.Summary,
            wasDeleted ? [] : saved.ManualFixes)
        {
            ImportWarnings = DescribeProblems(improved ?? original, log),
        };
    }

    private static ReviewOutcome ValidationFailed() => new(ScoreImageAiStatus.ValidationFailed,
        "AI corrections could not be validated. The original was saved.", null, []);

    private static ScoreImageAiResult Unsaved(byte[] original, string log) => new(
        ScoreImageAiStatus.PersistenceFailed, original, null, null, null,
        "The original is available in this session, but saving could not be confirmed.", [])
    {
        ImportWarnings = DescribeProblems(original, log),
    };

    /// <param name="opened">The version the learner gets to see, if any is left.</param>
    private static IReadOnlyList<string> DescribeProblems(byte[]? opened, string log) =>
        opened is null ? [] : ImportWarnings.Describe(AudiverisReadingCheck.Find(opened, log));

    /// <summary>
    /// The storage-failure policy: any database error while looking up or saving the import returns the original for
    /// in-memory use and is logged as an error. Deliberately broader than
    /// <see cref="PersistenceFailure.IsDatabaseUnavailable"/>: a statement the database refuses (a constraint or a
    /// trigger) must not lose the converted original either, even though it is not an outage.
    /// </summary>
    private static bool IsStorageFailure(Exception exception) => exception is NpgsqlException or TimeoutException;

    private static byte[] HashRequest(byte[] image, string sourceName, string contentType)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(sourceName));
        hash.AppendData([0]);
        hash.AppendData(Encoding.UTF8.GetBytes(contentType));
        hash.AppendData([0]);
        hash.AppendData(image);
        return hash.GetHashAndReset();
    }

    private sealed record ImprovedVersion(Score Score, byte[] Archive);

    /// <param name="Improved">
    /// Present exactly when <paramref name="Status"/> is <see cref="ScoreImageAiStatus.Improved"/> or
    /// <see cref="ScoreImageAiStatus.PartiallyImproved"/>.
    /// </param>
    /// <param name="ManualFixes">The review's unsupported changes, for the learner; empty unless the review was valid.</param>
    private sealed record ReviewOutcome(
        ScoreImageAiStatus Status, string Summary, ImprovedVersion? Improved, IReadOnlyList<string> ManualFixes);
}
