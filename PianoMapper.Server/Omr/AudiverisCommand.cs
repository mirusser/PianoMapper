namespace PianoMapper.Server.Omr;

/// <param name="JavaOptions">For a Java program that takes no such options in its arguments. They win over its own.</param>
internal sealed record AudiverisCommand(
    string ExecutablePath,
    IReadOnlyList<string> Arguments,
    string? JavaOptions = null);
