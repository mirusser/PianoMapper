namespace PianoMapper.Server.Omr;

/// <param name="StandardOutput">Where Audiveris writes its log.</param>
internal sealed record AudiverisProcessResult(
    int ExitCode,
    string StandardError,
    string StandardOutput = "");
