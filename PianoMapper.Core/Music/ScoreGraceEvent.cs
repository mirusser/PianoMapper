namespace PianoMapper.Music;

/// <summary>A grace note in the course of a score. It is played just before its main note, which stays on its beat.</summary>
/// <param name="MainOnsetBeats">The beat of its main note.</param>
/// <param name="StepsBeforeMain">Its place in its group: 1 for the last note or chord before the main note, 2 for the one before that.</param>
public sealed record ScoreGraceEvent(ScoreGraceNote Note, double MainOnsetBeats, int StepsBeforeMain);
