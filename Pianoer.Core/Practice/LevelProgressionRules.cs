namespace Pianoer.Practice;

/// <summary>
/// Every threshold of the ladder in one place: how a level is passed and how the tempo moves. The defaults are the
/// beginner values; none of them locks anything, they only decide what is recommended.
/// </summary>
/// <param name="RequiredSessions">A level is passed, for good, once this many of its sessions in a row pass.</param>
/// <param name="MinimumPitchFirstTryPercent">A session passes with at least this share of prompts right with the first key.</param>
/// <param name="MinimumTimingCleanPercent">A timed session also needs this share of prompts on time (and held right).</param>
/// <param name="TempoStepPulses">How far the recommended tempo moves per step.</param>
/// <param name="StruggleBelowPercent">A session below this share of clean prompts counts as a struggle.</param>
/// <param name="StruggleSessionCount">This many struggling sessions in a row step the tempo down.</param>
public sealed record LevelProgressionRules(
    int RequiredSessions = 3,
    double MinimumPitchFirstTryPercent = 90,
    double MinimumTimingCleanPercent = 80,
    int TempoStepPulses = 5,
    double StruggleBelowPercent = 60,
    int StruggleSessionCount = 2)
{
    private const double PercentTolerance = 1e-9;

    public static LevelProgressionRules Default { get; } = new();

    /// <summary>Whether a run is good enough to count toward a level.</summary>
    /// <param name="timingCleanPercent">Null when the run was not graded on timing.</param>
    public bool ArePassedBy(double pitchFirstTryPercent, double? timingCleanPercent) =>
        pitchFirstTryPercent >= MinimumPitchFirstTryPercent - PercentTolerance &&
        (timingCleanPercent is not { } timing || timing >= MinimumTimingCleanPercent - PercentTolerance);
}
