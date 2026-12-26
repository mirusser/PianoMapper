using PianoMapper.Music;

namespace PianoMapper.Practice;

/// <summary>A key played for a grace note. Grace notes are optional, so it has no verdict and isn't counted.</summary>
public sealed record GradedGraceNote(ScoreGraceNote Note, PerformedNote Performed);
