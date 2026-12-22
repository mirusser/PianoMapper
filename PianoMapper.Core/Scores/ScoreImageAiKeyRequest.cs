namespace PianoMapper.Scores;

/// <summary>The body of <see cref="ScoreImageApi.AiKeyRoute"/>: the learner's OpenRouter key, sent once to be sealed.</summary>
public sealed record ScoreImageAiKeyRequest(string? Key);
