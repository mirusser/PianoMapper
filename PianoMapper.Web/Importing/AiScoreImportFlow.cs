using Microsoft.JSInterop;
using PianoMapper.Scores;
using PianoMapper.Web.Scores;

namespace PianoMapper.Web.Importing;

/// <summary>
/// The score picker's AI image import, kept out of the component so it can be tested without a renderer: whether the
/// server offers AI review, the learner's opt-in (good for one image), which version opens, the saved original that can
/// be reopened, and a retry that reuses the import id so a repeated request never saves a second pair.
/// </summary>
internal sealed class AiScoreImportFlow(ScoreFileImporter importer, ISavedScoreStore savedScores)
{
    private const string ImportFailedStatus =
        "Could not complete the AI image import. You can retry it or try the alternate recognizer.";

    private const string RetryFailedStatus = "Could not retry the AI image import. The original image can be tried again.";

    private PendingImport? retry;
    private AiScoreImportResult? received;

    internal bool HasReceivedResult => received is not null;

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
        return new ScoreImportSelection(original.Score, original.Id, original.Revision);
    }

    /// <summary>Forgets the last import, as when its score is unloaded.</summary>
    internal void Reset()
    {
        OriginalScoreId = null;
        retry = null;
        received = null;
    }

    private async Task<AiScoreImportOutcome> RunAsync(PendingImport pending, string failureStatus)
    {
        AiScoreImportResult result;
        try
        {
            if (received is { } cached)
            {
                result = cached;
            }
            else
            {
                using var source = new MemoryStream(pending.Image, writable: false);
                result = await importer.ReadWithAiAsync(source, pending.SourceName, pending.ImportId);
            }
        }
        catch (Exception exception) when (ScoreImportFailure.IsExpected(exception))
        {
            retry = pending;
            return new AiScoreImportOutcome(null, failureStatus, HasFailed: true, ManualFixes: []);
        }

        retry = result.Status == ScoreImageAiStatus.PersistenceFailed ? pending : null;
        received = null;
        var selected = result.Improved ?? result.Original;
        string warnings = selected is { Warnings.Count: > 0 } ? " " + ScoreImportStatus.Describe(selected) : string.Empty;
        ScoreImportSelection? selection = null;
        OriginalScoreId = null;
        if (result.Status == ScoreImageAiStatus.PersistenceFailed)
        {
            if (result.Original is { } original)
            {
                selection = new(original.Score, null, Source: result.OriginalSource,
                    ReceivedIdentity: new(pending.ImportId, pending.ImportId, false));
            }
        }
        else
        {
            try
            {
                SavedImportVersions saved = await savedScores.SaveImportAsync(pending.ImportId, result);
                var preferred = saved.Improved ?? saved.Original;
                OriginalScoreId = saved.Improved is not null ? saved.Original?.Id : null;
                if (preferred is not null)
                {
                    selection = new(preferred.Score, preferred.Id, preferred.Revision);
                }
                else
                {
                    return new(null, "Previously saved versions were deleted from this device.", false, result.ManualFixes);
                }
            }
            catch (Exception exception) when (exception is JSException or InvalidDataException)
            {
                received = result;
                retry = pending with { Image = [] };
                return new(
                    selected is null ? null : new ScoreImportSelection(selected.Score, null,
                        Source: result.Improved is not null ? result.ImprovedSource : result.OriginalSource,
                        ReceivedIdentity: new(pending.ImportId,
                            result.ImprovedId ?? result.OriginalId ?? pending.ImportId, result.Improved is not null)),
                    "The recognized score is available for this visit. Local saving failed. Retry local save to keep the returned versions." + warnings,
                    false, result.ManualFixes);
            }
        }

        return new AiScoreImportOutcome(
            selection,
            AiScoreImportStatus.Describe(result) + warnings,
            HasFailed: false,
            result.ManualFixes);
    }

    private sealed record PendingImport(byte[] Image, string SourceName, Guid ImportId);
}
