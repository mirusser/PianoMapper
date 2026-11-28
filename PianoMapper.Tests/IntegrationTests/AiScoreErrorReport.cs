namespace PianoMapper.Tests.IntegrationTests;

/// <summary>The counts <see cref="AiScoreErrorComparison"/> found, and one line per error that is or was wrong.</summary>
internal sealed record AiScoreErrorReport(
    int BaselineErrors,
    int Corrected,
    int Introduced,
    int Untouched,
    int ChangedButStillWrong,
    IReadOnlyList<string> Errors);
