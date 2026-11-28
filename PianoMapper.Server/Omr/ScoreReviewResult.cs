namespace PianoMapper.Server.Omr;

/// <param name="Content">The model's validated version 2 review JSON. Never logged.</param>
internal sealed record ScoreReviewResult(string Content, ScoreReviewUsage Usage);
