namespace PianoMapper.Music;

/// <summary>
/// Beats of a practised or played score that follow one grid: from <paramref name="Start"/> until the next section starts, or
/// for good. The grid's anchor is beat 1 of a measure and can lie before the start, as in a pickup.
/// </summary>
public sealed record MetronomeSection(TimeSpan Start, MetronomeGrid Grid);
