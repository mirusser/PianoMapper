using PianoMapper.Music;
using PianoMapper.Scores;
using PianoMapper.Web.Scores;
using PianoMapper.Web.Importing;

namespace PianoMapper.Tests.UnitTests;

// The library component's storage contract in memory: it lists the given page and records what the component saved.
internal sealed class ScoreStoreStub(SavedScorePage? listed = null) : ISavedScoreStore
{
    internal bool FailImportSave { get; set; }

    /// <summary>Answers a find for a score no import saved; unset, such a find fails as for a missing score.</summary>
    internal Func<Guid, Task<SavedScoreDetails>>? Find { get; set; }

    /// <summary>Every save in order: whether it updated a saved score (otherwise it created one) and what it saved.</summary>
    internal List<(bool IsUpdate, Score Score)> Saves { get; } = [];

    internal List<(Guid Id, string Title)> Renames { get; } = [];

    /// <summary>What adding the starter scores to a new library does; unset, the library already has its scores.</summary>
    internal Func<Task<SavedScorePage>>? AddStarters { get; set; }

    private readonly Dictionary<Guid, SavedScoreDetails> imports = [];

    public async Task AddStarterScoresAsync(CancellationToken cancellationToken = default)
    {
        if (AddStarters is not null)
        {
            listed = await AddStarters();
        }
    }

    public Task<SavedScorePage> ListAsync(int page, string? title, CancellationToken cancellationToken = default) =>
        Task.FromResult(listed ?? new SavedScorePage([], 0));

    public Task<SavedScoreDetails> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        imports.TryGetValue(id, out SavedScoreDetails? saved) ? Task.FromResult(saved)
        : Find?.Invoke(id) ?? Task.FromException<SavedScoreDetails>(new InvalidDataException($"No saved score has the id {id}."));

    public Task<SavedScoreDetails> CreateAsync(Score score, byte[]? source = null, CancellationToken cancellationToken = default) =>
        SaveAsync(isUpdate: false, score);

    public Task<SavedScoreDetails> SaveReceivedAsync(Score score, ReceivedScoreIdentity identity, byte[]? source,
        CancellationToken cancellationToken = default) => SaveAsync(isUpdate: false, score);

    public Task<SavedScoreDetails> UpdateAsync(Guid id, Score score, int revision, CancellationToken cancellationToken = default) =>
        SaveAsync(isUpdate: true, score);

    public Task<SavedScoreSummary> RenameAsync(SavedScoreSummary summary, string title, CancellationToken cancellationToken = default)
    {
        Renames.Add((summary.Id, title));
        return Task.FromResult(summary with { Title = title });
    }

    public Task DeleteAsync(SavedScoreSummary summary, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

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

    private Task<SavedScoreDetails> SaveAsync(bool isUpdate, Score score)
    {
        Saves.Add((isUpdate, score));
        return Task.FromResult(new SavedScoreDetails(Guid.NewGuid(), score, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch));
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
