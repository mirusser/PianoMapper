namespace PianoMapper.Scores;

/// <summary>
/// What the hosted server's image import offers, so the client only shows choices that can work.
/// <paramref name="IsAiReviewAvailable"/> is true when AI review is enabled and has a key and a model.
/// </summary>
public sealed record ScoreImageCapabilities(bool IsAiReviewAvailable);
