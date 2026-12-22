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

    /// <summary>OpenRouter answered HTTP 402: the learner's key or account has no credit left.</summary>
    CreditUsedUp,
}
