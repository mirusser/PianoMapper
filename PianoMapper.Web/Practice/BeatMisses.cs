namespace PianoMapper.Web.Practice;

/// <summary>How many notes came before and after their beat, over every run graded on the beat.</summary>
public sealed record BeatMisses(int EarlyCount, int LateCount);
