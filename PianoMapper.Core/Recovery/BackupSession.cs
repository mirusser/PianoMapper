namespace PianoMapper.Recovery;

public sealed record BackupSession(Guid SessionId, long CompletedAt, string Document);
