namespace PianoMapper.Practice;

/// <summary>A session that counts towards a level, and whether it was good enough on its own.</summary>
public sealed record LevelRun(SightReadingSessionSummary Session, bool IsPassed);
