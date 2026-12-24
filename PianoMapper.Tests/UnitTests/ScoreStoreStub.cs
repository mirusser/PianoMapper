using PianoMapper.Music;
using PianoMapper.Scores;
using PianoMapper.Web.Scores;
using PianoMapper.Web.Importing;

namespace PianoMapper.Tests.UnitTests;

// The library component's storage contract in memory: it lists the given page with what was saved since, and records what
// the component saved.
internal sealed class ScoreStoreStub(SavedScorePage? listed = null) : ISavedScoreStore
{
    internal bool FailImportSave { get; set; }

    /// <summary>What a save or a delete of one score fails with; unset, it works.</summary>
    internal Exception? Failure { get; set; }

    /// <summary>Answers a find for a score nothing here saved; unset, such a find fails as for a missing score.</summary>
    internal Func<Guid, Task<SavedScoreDetails>>? Find { get; set; }

    /// <summary>Every save in order: whether it updated a saved score (otherwise it created one) and what it saved.</summary>
    internal List<(bool IsUpdate, Score Score)> Saves { get; } = [];

    internal List<(Guid Id, string Title)> Renames { get; } = [];

    /// <summary>What adding the starter scores to a new library does; unset, the library already has its scores.</summary>
    internal Func<Task<SavedScorePage>>? AddStarters { get; set; }

    private readonly Dictionary<Guid, SavedScoreDetails> stored = [];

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
        stored.TryGetValue(id, out SavedScoreDetails? saved) ? Task.FromResult(saved)
        : Find?.Invoke(id) ?? Task.FromException<SavedScoreDetails>(new InvalidDataException($"No saved score has the id {id}."));

    public Task<SavedScoreDetails> CreateAsync(Score score, byte[]? source = null, CancellationToken cancellationToken = default) =>
        SaveAsync(isUpdate: false, Guid.NewGuid(), score);

    public Task<SavedScoreDetails> SaveReceivedAsync(Score score, ReceivedScoreIdentity identity, byte[]? source,
        CancellationToken cancellationToken = default) => SaveAsync(isUpdate: false, identity.ScoreId, score);

    public Task<SavedScoreDetails> UpdateAsync(Guid id, Score score, int revision, CancellationToken cancellationToken = default) =>
        SaveAsync(isUpdate: true, id, score);

    public Task<SavedScoreSummary> RenameAsync(SavedScoreSummary summary, string title, CancellationToken cancellationToken = default)
    {
        Renames.Add((summary.Id, title));
        return Task.FromResult(summary with { Title = title });
    }

    public Task DeleteAsync(SavedScoreSummary summary, CancellationToken cancellationToken = default)
    {
        if (Failure is not null)
        {
            return Task.FromException(Failure);
        }

        if (listed is not null)
        {
            listed = new SavedScorePage([.. listed.Scores.Where(score => score.Id != summary.Id)], listed.TotalCount - 1);
        }

        return Task.CompletedTask;
    }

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

    private Task<SavedScoreDetails> SaveAsync(bool isUpdate, Guid id, Score score)
    {
        if (Failure is not null)
        {
            return Task.FromException<SavedScoreDetails>(Failure);
        }

        Saves.Add((isUpdate, score));
        return Task.FromResult(Store(id, score));
    }

    private SavedScoreDetails? Remember(Guid? id, Score? score)
    {
        if (id is not Guid scoreId || score is null)
        {
            return null;
        }
        return stored.GetValueOrDefault(scoreId) ?? Store(scoreId, score);
    }

    // The newest first, as the library lists them.
    private SavedScoreDetails Store(Guid id, Score score)
    {
        var details = new SavedScoreDetails(id, score, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
        stored[id] = details;
        SavedScoreSummary[] others = [.. (listed?.Scores ?? []).Where(summary => summary.Id != id)];
        int othersTotal = (listed?.TotalCount ?? 0) - (listed?.Scores.Count ?? 0) + others.Length;
        listed = new SavedScorePage(
            [new SavedScoreSummary(id, score.Title, score.Measures.Count, details.CreatedAt, details.UpdatedAt), .. others],
            othersTotal + 1);
        return details;
    }

    public Task DownloadAsync(SavedScoreSummary summary, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
