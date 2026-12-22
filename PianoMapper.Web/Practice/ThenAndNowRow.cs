namespace PianoMapper.Web.Practice;

/// <summary>The learner's first runs against their latest ones on one skill; without two runs there is nothing to compare.</summary>
/// <param name="RunsEach">How many runs each side pools; 0 when there is nothing to compare.</param>
/// <param name="FirstPercent">Where the first runs stand from 0 to 100; null for a time, which has no such scale.</param>
public sealed record ThenAndNowRow(
    string Name,
    int RunsEach,
    string? First,
    string? Latest,
    double? FirstPercent,
    double? LatestPercent);
