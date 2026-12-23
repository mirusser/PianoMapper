using PianoMapper.Music;
using PianoMapper.Scores;
using PianoMapper.Web.Storage;
using PianoMapper.Web.Importing;

namespace PianoMapper.Web.Scores;

internal sealed class LocalScoreStore(LocalLibrary library, TimeProvider timeProvider) : ISavedScoreStore
{
    public async Task AddStarterScoresAsync(CancellationToken cancellationToken = default) =>
        await library.InvokeAsync<object?>("addStarterScores", cancellationToken);

    public async Task<SavedScorePage> ListAsync(int page, string? title, CancellationToken cancellationToken = default) =>
        await library.InvokeAsync<SavedScorePage>("listScores", cancellationToken, page, SavedScorePage.DefaultPageSize, title);

    public async Task<SavedScoreDetails> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        (await library.InvokeAsync<LocalScoreRecord>("findScore", cancellationToken, id)).ToDetails();

    public Task<SavedScoreDetails> CreateAsync(Score score, byte[]? source = null, CancellationToken cancellationToken = default) =>
        SaveAsync(Guid.NewGuid(), score, 0, source, cancellationToken);

    public async Task<SavedScoreDetails> SaveReceivedAsync(Score score, ReceivedScoreIdentity identity, byte[]? source,
        CancellationToken cancellationToken = default)
    {
        var record = LocalScoreRecord.Create(identity.ScoreId, score, timeProvider.GetUtcNow());
        return (await library.InvokeAsync<LocalScoreRecord>("saveReceivedVersion", cancellationToken,
            identity, record, source)).ToDetails();
    }

    public Task<SavedScoreDetails> UpdateAsync(Guid id, Score score, int revision, CancellationToken cancellationToken = default) =>
        SaveAsync(id, score, revision, null, cancellationToken);

    private async Task<SavedScoreDetails> SaveAsync(Guid id, Score score, int revision, byte[]? source, CancellationToken cancellationToken)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        var record = LocalScoreRecord.Create(id, score, now);
        return (await library.InvokeAsync<LocalScoreRecord>("saveScore", cancellationToken, record, revision, source)).ToDetails();
    }

    public async Task<SavedScoreSummary> RenameAsync(SavedScoreSummary summary, string title, CancellationToken cancellationToken = default) =>
        await library.InvokeAsync<SavedScoreSummary>("renameScore", cancellationToken, summary.Id, title, summary.Revision);

    public async Task DeleteAsync(SavedScoreSummary summary, CancellationToken cancellationToken = default) =>
        await library.InvokeAsync<object?>("deleteScore", cancellationToken, summary.Id, summary.Revision);

    public async Task<SavedImportVersions> SaveImportAsync(Guid importId, AiScoreImportResult result, CancellationToken cancellationToken = default)
    {
        DateTimeOffset now = timeProvider.GetUtcNow();
        LocalScoreRecord? original = result.OriginalId is Guid originalId && result.Original is { } originalResult
            ? LocalScoreRecord.Create(originalId, originalResult.Score, now) : null;
        LocalScoreRecord? improved = result.ImprovedId is Guid improvedId && result.Improved is { } improvedResult
            ? LocalScoreRecord.Create(improvedId, improvedResult.Score, now) : null;
        var saved = await library.InvokeAsync<ImportedRecords>("saveImport", cancellationToken,
            importId, original, result.OriginalSource, improved, result.ImprovedSource);
        return new(saved.Original?.ToDetails(), saved.Improved?.ToDetails());
    }

    private sealed record ImportedRecords(LocalScoreRecord? Original, LocalScoreRecord? Improved);

    public async Task DownloadAsync(SavedScoreSummary summary, CancellationToken cancellationToken = default)
    {
        byte[] source = await library.InvokeAsync<byte[]>("readSource", cancellationToken, summary.Id);
        if (source.Length == 0)
        {
            SavedScoreDetails details = await FindAsync(summary.Id, cancellationToken);
            source = new MusicXmlScoreWriter().Write(details.Score);
        }

        bool isCompressed = source.Length >= 2 && source[0] == (byte)'P' && source[1] == (byte)'K';
        string filename = ScoreDownloadName.ForTitle(summary.Title);
        await library.InvokeAsync<object?>("downloadBytes", cancellationToken,
            isCompressed ? filename : Path.ChangeExtension(filename, ".musicxml"), source,
            isCompressed ? ScoreImageApi.CompressedMusicXmlMediaType : "application/xml");
    }
}
