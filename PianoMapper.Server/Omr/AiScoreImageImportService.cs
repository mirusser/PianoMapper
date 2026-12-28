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
    /// <param name="place">Its turn covers the conversion only: the server is idle while it waits for the review.</param>
    internal async Task<ScoreImageAiResult> ImportAsync(
        ScoreUpload upload, Guid importId, string apiKey, ImportPlace place, CancellationToken cancellationToken)
    {
        string sourceName = upload.Name;
        byte[] hash = HashRequest(upload.Bytes, sourceName, upload.MediaType);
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

        var (pages, log, baseline) = await place.TakeTurnAsync(async turn =>
        {
            var prepared = await upload.PrepareAsync(pdfPageRenderer, turn).ConfigureAwait(false);
            using var imageStream = new MemoryStream(prepared.Source, writable: false);
            AudiverisReading reading = await converter.ConvertAsync(imageStream, sourceName, turn, cancellationToken).ConfigureAwait(false);
            return (prepared.Pages, reading.Log, rhythmRepair.NormalizeAndRepair(reading, cancellationToken));
        }, cancellationToken).ConfigureAwait(false);
        if (isStorageUnavailable)
        {
            return Unsaved(baseline, log);
        }

        string title = Path.GetFileNameWithoutExtension(sourceName);
        using var baselineStream = new MemoryStream(baseline, writable: false);
        Score originalScore = new MusicXmlScoreReader().Read(baselineStream, title + ".mxl");
        ReviewOutcome review = await ReviewAsync(pages, baseline, title, apiKey, cancellationToken).ConfigureAwait(false);
        try
        {
            ScoreImportRecord saved = review.Improved is { } improved
                ? await artifacts.CreateImportPairAsync(importId, hash, originalScore, baseline, improved.Score, improved.Archive,
                    review.Summary, review.ManualFixes, cancellationToken).ConfigureAwait(false)
                : await artifacts.CreateOriginalImportAsync(importId, hash, originalScore, baseline, review.Status,
                    review.Summary, review.ManualFixes, cancellationToken).ConfigureAwait(false);
            return await ReadSavedAsync(saved, log, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsStorageFailure(exception))
        {
            logger.LogError(exception, "Could not save the AI score import ({Status}); the original was returned unsaved", review.Status);
            return Unsaved(baseline, log);
        }
    }

    private async Task<ReviewOutcome> ReviewAsync(
        IReadOnlyList<ScoreReviewImage> images, byte[] baseline, string title, string apiKey, CancellationToken cancellationToken)
    {
        try
        {
            var archive = MusicXmlArchive.Open(baseline);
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
        catch (ScoreReviewException exception) when (exception.Failure == ScoreReviewFailure.Refused)
        {
            throw new ScoreUploadRejectedException();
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
                ScoreReviewFailure.UnsupportedInput => new ReviewOutcome(ScoreImageAiStatus.ImprovementFailed,
                    "The score is too large for AI review. The original was saved.", null, []),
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
    /// in-memory use and is logged as an error. Deliberately broader than an outage: a statement the database refuses
    /// (a constraint or a trigger) must not lose the converted original either.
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
