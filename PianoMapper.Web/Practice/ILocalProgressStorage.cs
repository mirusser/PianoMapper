using PianoMapper.Practice;

namespace PianoMapper.Web.Practice;

internal interface ILocalProgressStorage
{
    ValueTask<ProgressCacheRead> ReadAsync(CancellationToken cancellationToken = default);
    ValueTask<bool> AppendAsync(SightReadingSessionSummary session, CancellationToken cancellationToken = default);
    ValueTask<bool> ClearAsync(CancellationToken cancellationToken = default);
}
