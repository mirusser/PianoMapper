using PianoMapper.Recovery;

namespace PianoMapper.Web.Storage;

internal sealed record ServerBackupStatus(BackupSnapshot? Snapshot, bool HasChanges, bool HasPending);
