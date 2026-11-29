namespace PianoMapper.Server.Omr;

internal sealed record PdfRendererOptions(string? JavaExecutable, string? ClassPath, TimeSpan Timeout);
