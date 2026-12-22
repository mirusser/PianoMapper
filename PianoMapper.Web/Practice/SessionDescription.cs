namespace PianoMapper.Web.Practice;

/// <summary>What a run or a level is, e.g. "Five notes · Treble", and how it is played, e.g. "Pitch only".</summary>
internal sealed record SessionDescription(string Name, string Details);
