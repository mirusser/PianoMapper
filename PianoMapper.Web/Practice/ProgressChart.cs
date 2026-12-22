namespace PianoMapper.Web.Practice;

/// <summary>One skill over the learner's practice days.</summary>
/// <param name="GoalPercent">What passes a level; null where no level is passed on it.</param>
/// <param name="Scale">The labels of the vertical axis, top to bottom: the maximum, half of it and zero.</param>
/// <param name="EmptyText">What to say when there are no points.</param>
public sealed record ProgressChart(
    string Name,
    double? GoalPercent,
    IReadOnlyList<string> Scale,
    IReadOnlyList<ProgressChartPoint> Points,
    string EmptyText);
