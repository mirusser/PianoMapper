namespace PianoMapper.Server.Omr;

/// <summary>What one import may use of the server before it is stopped.</summary>
internal enum ImportLimit
{
    /// <summary>The time until the file is there: <see cref="ScoreImportOptions.UploadTimeLimit"/>.</summary>
    Upload,

    /// <summary>The time of its turn: <see cref="ScoreImportOptions.TimeLimit"/>.</summary>
    Time,

    /// <summary>The memory of one reading: <see cref="AudiverisOptions.MemoryLimitMegabytes"/>.</summary>
    Memory,
}
