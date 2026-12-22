namespace PianoMapper.Scores;

/// <summary>The body of <see cref="ScoreImageApi.AiKeyRoute"/>: the learner's OpenRouter key, sent once to be sealed.</summary>
public sealed record ScoreImageAiKeyRequest(string? Key)
{
    public bool Remember { get; init; }

    public override string ToString() => nameof(ScoreImageAiKeyRequest);
}
