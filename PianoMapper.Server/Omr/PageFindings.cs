namespace PianoMapper.Server.Omr;

/// <summary>What comparing a reading with its pages showed about its bars, by their index in the score.</summary>
internal sealed class PageFindings
{
    /// <summary>How many staves each bar that was compared has; without that, nothing tells whether a note is missing.</summary>
    internal Dictionary<int, int> Staves { get; } = [];

    /// <summary>The bars that got notes back that the reading lacked.</summary>
    internal HashSet<int> Completed { get; } = [];

    /// <summary>The bars that still lack a printed note. Stretching their other notes over it would only hide that.</summary>
    internal HashSet<int> Incomplete { get; } = [];

    /// <summary>The bars in which something was read that is not printed, or an accidental was not read.</summary>
    internal HashSet<int> Doubtful { get; } = [];

    /// <summary>The bars worth checking against the page.</summary>
    internal IEnumerable<int> Suspect => Completed.Concat(Incomplete).Concat(Doubtful);
}
