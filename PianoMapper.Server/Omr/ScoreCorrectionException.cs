namespace PianoMapper.Server.Omr;

/// <summary>A review the patcher refused, with the <see cref="Reason"/> for logs and tests. No improved version exists.</summary>
internal sealed class ScoreCorrectionException(ScoreCorrectionRejection reason, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    internal ScoreCorrectionRejection Reason { get; } = reason;
}
