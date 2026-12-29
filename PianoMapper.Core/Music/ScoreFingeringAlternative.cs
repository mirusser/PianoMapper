namespace PianoMapper.Music;

/// <summary>One coherent feasible path and the cost trade-off that ranked it.</summary>
public sealed record ScoreFingeringAlternative(Score Score, double Cost, string Explanation)
{
    public IReadOnlyList<ScoreFingeringRoll> RolledChords { get; init; } = [];

    public string? RollAdvice => RolledChords.Count == 0 ? null :
        $"Roll from low to high with the sustain pedal at {string.Join(", ", RolledChords.Select(DescribeRoll))}.";

    private static string DescribeRoll(ScoreFingeringRoll roll) =>
        $"measure {roll.Address.MeasureIndex + 1} ({(roll.Hand == Staff.Bass ? "left" : "right")} hand, note {roll.Address.NoteIndex + 1})";
}
