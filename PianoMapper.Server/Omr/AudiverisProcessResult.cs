namespace PianoMapper.Server.Omr;

/// <param name="StandardOutput">Where Audiveris writes its log.</param>
internal sealed record AudiverisProcessResult(
    int ExitCode,
    string StandardError,
    string StandardOutput = "")
{
    /// <summary>The Java program ended because it needed more memory than it may use.</summary>
    internal bool HasRunOutOfMemory => ExitCode != 0 &&
        (StandardOutput.Contains(OutOfMemory, StringComparison.Ordinal) || StandardError.Contains(OutOfMemory, StringComparison.Ordinal));

    private const string OutOfMemory = "java.lang.OutOfMemoryError";
}
