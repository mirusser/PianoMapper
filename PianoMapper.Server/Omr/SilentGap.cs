namespace PianoMapper.Server.Omr;

/// <summary>A part of a bar in which a staff has neither a note nor a rest, so something printed there was missed.</summary>
/// <param name="Start">When it starts in the bar, in divisions.</param>
/// <param name="End">When the staff sounds again or the bar ends.</param>
internal readonly record struct SilentGap(int Staff, int Start, int End);
