namespace PianoMapper.Web.Storage;

internal sealed record BackupPreview(int Additions, int Identical, int Conflicts, IReadOnlyList<string> ScoreConflicts, int Preferences);
