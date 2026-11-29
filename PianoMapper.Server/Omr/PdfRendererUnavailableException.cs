namespace PianoMapper.Server.Omr;

internal sealed class PdfRendererUnavailableException(string message, Exception? innerException = null)
    : Exception(message, innerException);
