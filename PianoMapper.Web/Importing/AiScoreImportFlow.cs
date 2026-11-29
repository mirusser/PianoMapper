using PianoMapper.Scores;
using PianoMapper.Web.Scores;

namespace PianoMapper.Web.Importing;

/// <summary>
/// The score picker's AI image import, kept out of the component so it can be tested without a renderer: whether the
/// server offers AI review, the learner's opt-in (good for one image), which version opens, the saved original that can
/// be reopened, and a retry that reuses the import id so a repeated request never saves a second pair.
/// </summary>
internal sealed class AiScoreImportFlow(ScoreFileImporter importer, SavedScoreClient savedScores)
{
    private const string ImportFailedStatus =
        "Could not complete the AI image import. You can retry it or try the alternate recognizer.";

    private const string RetryFailedStatus = "Could not retry the AI image import. The original image can be tried again.";

    private PendingImport? retry;

    /// <summary>Whether the server reviews images with AI. False until <see cref="LoadAvailabilityAsync"/> says so.</summary>
    internal bool IsAvailable { get; private set; }

    /// <summary>The learner's opt-in for the next image. Cleared when that image is imported.</summary>
    internal bool IsRequested { get; set; }

    /// <summary>The saved original of the last import that opened its AI-improved version.</summary>
    internal Guid? OriginalScoreId { get; private set; }

    internal bool CanRetry => retry is not null;

    internal string RetryFileKind => retry is not null && !ScoreFileImporter.IsImageFile(retry.SourceName) ? "PDF" : "image";

    internal async Task LoadAvailabilityAsync(CancellationToken cancellationToken = default)
    {
        IsAvailable = await importer.IsAiReviewAvailableAsync(cancellationToken);
        IsRequested &= IsAvailable;
    }

    /// <summary>Whether this file goes through AI review: an image, with AI review offered and requested.</summary>
    internal bool Handles(string sourceName) => IsAvailable && IsRequested && ScoreFileImporter.IsRecognizedFile(sourceName);

    internal Task<AiScoreImportOutcome> ImportAsync(byte[] image, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentException.ThrowIfNullOrEmpty(sourceName);

        IsRequested = false;
        Reset();
        return RunAsync(new PendingImport(image, sourceName, Guid.NewGuid()),
            ScoreFileImporter.IsImageFile(sourceName) ? ImportFailedStatus : "Could not complete the AI PDF import. You can retry it.");
    }

    internal Task<AiScoreImportOutcome> RetryAsync() =>
        retry is { } pending
            ? RunAsync(pending, ScoreFileImporter.IsImageFile(pending.SourceName)
                ? RetryFailedStatus : "Could not retry the AI PDF import. The original PDF can be tried again.")
            : throw new InvalidOperationException("There is no failed AI import to retry.");

    internal async Task<ScoreImportSelection> OpenOriginalAsync()
    {
        Guid id = OriginalScoreId ?? throw new InvalidOperationException("No AI import has a saved original to open.");
        var original = await savedScores.FindAsync(id);
        return new ScoreImportSelection(original.Score, original.Id);
    }

    /// <summary>Forgets the last import, as when its score is unloaded.</summary>
    internal void Reset()
    {
        OriginalScoreId = null;
        retry = null;
    }

    private async Task<AiScoreImportOutcome> RunAsync(PendingImport pending, string failureStatus)
    {
        AiScoreImportResult result;
        try
        {
            using var source = new MemoryStream(pending.Image, writable: false);
            result = await importer.ReadWithAiAsync(source, pending.SourceName, pending.ImportId);
        }
        catch (Exception exception) when (ScoreImportFailure.IsExpected(exception))
        {
            retry = pending;
            return new AiScoreImportOutcome(null, failureStatus, HasFailed: true, ManualFixes: []);
        }

        // Saving could not be confirmed: retrying with the same id saves it, or returns what was saved meanwhile.
        retry = result.Status == ScoreImageAiStatus.PersistenceFailed ? pending : null;
        var selected = result.Improved ?? result.Original;
        Guid? selectedId = result.Improved is not null ? result.ImprovedId : result.OriginalId;
        OriginalScoreId = result.Improved is not null ? result.OriginalId : null;
        string status = AiScoreImportStatus.Describe(result);
        if (selected is { Warnings.Count: > 0 })
        {
            status += " " + ScoreImportStatus.Describe(selected);
        }

        return new AiScoreImportOutcome(
            selected is null ? null : new ScoreImportSelection(selected.Score, selectedId),
            status,
            HasFailed: false,
            result.ManualFixes);
    }

    private sealed record PendingImport(byte[] Image, string SourceName, Guid ImportId);
}
