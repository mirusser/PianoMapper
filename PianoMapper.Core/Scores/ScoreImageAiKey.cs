namespace PianoMapper.Scores;

/// <summary>
/// The browser sends <paramref name="SealedKey"/> back in <see cref="ScoreImageApi.AiKeyHeader"/>.
/// It holds a sealed temporary key or a remembered device reference. Both require the matching cookie.
/// </summary>
/// <param name="LimitRemaining">What is left of the key's credit limit in US dollars, or null when it has no limit.</param>
public sealed record ScoreImageAiKey(string SealedKey, decimal? LimitRemaining)
{
    public bool Remembered { get; init; }

    public bool CreditUnavailable { get; init; }

    public override string ToString() => nameof(ScoreImageAiKey);
}
