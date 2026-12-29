namespace Pianoer.Recovery;

public sealed record BackupSession(Guid SessionId, long CompletedAt, string Document);
