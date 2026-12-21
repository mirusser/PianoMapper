namespace PianoMapper.Recovery;

public sealed record BackupSnapshot(Guid Id, DateTimeOffset CreatedAt, int ArchiveVersion, int Size);
