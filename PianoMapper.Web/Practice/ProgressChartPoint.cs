namespace PianoMapper.Web.Practice;

/// <summary>One practice day on a chart.</summary>
/// <param name="Position">Where the day lies between the first practice day (0) and the last (1).</param>
/// <param name="Height">The value as a share of the axis, from 0 to 1.</param>
/// <param name="Value">The value in words, e.g. "94%".</param>
/// <param name="Detail">The day and what the value is made of, e.g. "Sun 20 Dec · 15 of 16".</param>
public sealed record ProgressChartPoint(double Position, double Height, string Value, string Detail);
