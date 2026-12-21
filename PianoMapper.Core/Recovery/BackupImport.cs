namespace PianoMapper.Recovery;

public sealed record BackupImport(Guid Id, Guid? OriginalId, Guid? ImprovedId, bool IsPending = false);
