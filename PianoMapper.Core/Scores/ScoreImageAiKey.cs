namespace PianoMapper.Scores;

/// <summary>
/// The answer of <see cref="ScoreImageApi.AiKeyRoute"/>. <paramref name="SealedKey"/> is opaque: only the server that
/// sealed it can read the key inside, and the browser sends it back in <see cref="ScoreImageApi.AiKeyHeader"/>.
/// </summary>
/// <param name="LimitRemaining">What is left of the key's credit limit in US dollars, or null when it has no limit.</param>
public sealed record ScoreImageAiKey(string SealedKey, decimal? LimitRemaining);
