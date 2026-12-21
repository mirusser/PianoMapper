using PianoMapper.Music;
using PianoMapper.Scores;
using PianoMapper.Web.Scores;
using PianoMapper.Web.Importing;

namespace PianoMapper.Tests.UnitTests;

// Adapts the existing HTTP fixtures to the library component's storage contract.
internal sealed class ScoreStoreStub(SavedScoreClient client) : ISavedScoreStore
{
    internal bool FailImportSave { get; set; }
    private readonly Dictionary<Guid, SavedScoreDetails> imports = [];
    public Task<SavedScorePage> ListAsync(int page, string? title, CancellationToken cancellationToken = default) =>
        client.ListAsync(page, title, cancellationToken);

    public Task<SavedScoreDetails> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        imports.TryGetValue(id, out SavedScoreDetails? saved) ? Task.FromResult(saved) : client.FindAsync(id, cancellationToken);

    public Task<SavedScoreDetails> CreateAsync(Score score, byte[]? source = null, CancellationToken cancellationToken = default) =>
        client.CreateAsync(score, cancellationToken);

    public Task<SavedScoreDetails> SaveReceivedAsync(Score score, ReceivedScoreIdentity identity, byte[]? source,
        CancellationToken cancellationToken = default) => client.CreateAsync(score, cancellationToken);

    public Task<SavedScoreDetails> UpdateAsync(Guid id, Score score, int revision, CancellationToken cancellationToken = default) =>
        client.UpdateAsync(id, score, cancellationToken);

    public async Task<SavedScoreSummary> RenameAsync(SavedScoreSummary summary, string title, CancellationToken cancellationToken = default)
    {
        await client.RenameAsync(summary.Id, title, cancellationToken);
        return summary with { Title = title };
    }

    public Task DeleteAsync(SavedScoreSummary summary, CancellationToken cancellationToken = default) =>
        client.DeleteAsync(summary.Id, cancellationToken);

    public Task<SavedImportVersions> SaveImportAsync(Guid importId, AiScoreImportResult result, CancellationToken cancellationToken = default)
    {
        if (FailImportSave)
        {
            throw new InvalidDataException("Local transaction failed.");
        }
        SavedScoreDetails? original = Remember(result.OriginalId, result.Original?.Score);
        SavedScoreDetails? improved = Remember(result.ImprovedId, result.Improved?.Score);
        return Task.FromResult(new SavedImportVersions(original, improved));
    }

    private SavedScoreDetails? Remember(Guid? id, Score? score)
    {
        if (id is not Guid scoreId || score is null)
        {
            return null;
        }
        imports.TryAdd(scoreId, new SavedScoreDetails(scoreId, score, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch));
        return imports[scoreId];
    }

    public Task DownloadAsync(SavedScoreSummary summary, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
