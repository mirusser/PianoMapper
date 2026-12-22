namespace PianoMapper.Web.Practice;

/// <summary>One run of the recommended level, e.g. "7 of 8" over "8 of 8 on time · Yesterday".</summary>
public sealed record NextStepRun(bool IsPassed, string Score, string Detail);
