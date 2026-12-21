namespace PianoMapper.Recovery;

public sealed record BackupScore(
    Guid Id, string Title, int MeasureCount, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    int DocumentVersion, string Document, int Revision, bool HasSource);
