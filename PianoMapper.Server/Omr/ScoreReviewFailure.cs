namespace PianoMapper.Server.Omr;

internal enum ScoreReviewFailure
{
    Unavailable,
    InvalidConfiguration,
    UnsupportedInput,
    Timeout,
    ProviderError,
    ResponseTooLarge,
    Incomplete,
    Refused,
    Malformed,
}
