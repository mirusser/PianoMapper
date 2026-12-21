namespace PianoMapper.Recovery;

public sealed record BackupManifest(
    int Version,
    IReadOnlyList<BackupScore> Scores,
    IReadOnlyList<BackupSession> Sessions,
    IReadOnlyList<BackupImport> Imports,
    IReadOnlyDictionary<string, string> Preferences,
    IReadOnlyList<BackupSource> Sources)
{
    public BackupCounts? Counts { get; init; }

    internal BackupCounts CountRecords() => new(Scores.Count, Sessions.Count, Imports.Count, Preferences.Count, Sources.Count);
}
