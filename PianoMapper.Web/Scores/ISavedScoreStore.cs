using PianoMapper.Music;
using PianoMapper.Scores;
using PianoMapper.Web.Importing;

namespace PianoMapper.Web.Scores;

internal interface ISavedScoreStore
{
    /// <summary>Gives a library that never held a score a few to start with, from very easy to very hard.</summary>
    Task AddStarterScoresAsync(CancellationToken cancellationToken = default);
    Task<SavedScorePage> ListAsync(int page, string? title, CancellationToken cancellationToken = default);
    Task<SavedScoreDetails> FindAsync(Guid id, CancellationToken cancellationToken = default);
    Task<SavedScoreDetails> CreateAsync(Score score, byte[]? source = null, CancellationToken cancellationToken = default);
    Task<SavedScoreDetails> SaveReceivedAsync(Score score, ReceivedScoreIdentity identity, byte[]? source,
        CancellationToken cancellationToken = default);
    Task<SavedScoreDetails> UpdateAsync(Guid id, Score score, int revision, CancellationToken cancellationToken = default);
    Task<SavedScoreSummary> RenameAsync(SavedScoreSummary summary, string title, CancellationToken cancellationToken = default);
    Task DeleteAsync(SavedScoreSummary summary, CancellationToken cancellationToken = default);
    Task<SavedImportVersions> SaveImportAsync(Guid importId, AiScoreImportResult result, CancellationToken cancellationToken = default);
    Task DownloadAsync(SavedScoreSummary summary, CancellationToken cancellationToken = default);
}
