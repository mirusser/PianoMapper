namespace PianoMapper.Server.Omr;

internal sealed class ScoreReviewException(ScoreReviewFailure failure, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    internal ScoreReviewFailure Failure { get; } = failure;
}
