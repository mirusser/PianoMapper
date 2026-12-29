using Pianoer.Music;

namespace Pianoer.Practice;

public sealed record PitchAttemptSummary(
    Pitch Pitch,
    int CorrectFirstTryCount,
    int AttemptCount);
