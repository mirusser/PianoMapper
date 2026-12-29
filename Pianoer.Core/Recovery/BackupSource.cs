namespace Pianoer.Recovery;

public sealed record BackupSource(Guid Id, int Size, string Sha256);
