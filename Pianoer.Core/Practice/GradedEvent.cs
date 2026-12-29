using Pianoer.Music;

namespace Pianoer.Practice;

public sealed record GradedEvent(
    ScoreEvent? Expected,
    PerformedNote? Performed,
    Verdict Verdict);
