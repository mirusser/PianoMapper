namespace PianoMapper.Server.Omr;

/// <summary>What comparing a reading with its pages showed about its bars, by their index in the score.</summary>
internal sealed class PageFindings
{
    /// <summary>How many staves each bar that was compared has; without that, nothing tells whether a note is missing.</summary>
    internal Dictionary<int, int> Staves { get; } = [];

    /// <summary>Bars compared with scan ink, where there are no independent PDF symbols.</summary>
    internal HashSet<int> Scanned { get; } = [];

    /// <summary>Recognized heads with low visual confidence, by staff and pitch, that another aligned reading may correct.</summary>
    internal Dictionary<int, IReadOnlyList<(int Staff, int Key, int Alter)>> UncertainPitches { get; } = [];

    /// <summary>The bars repaired using evidence from the page.</summary>
    internal HashSet<int> Completed { get; } = [];

    /// <summary>The bars that still lack a printed note. Stretching their other notes over it would only hide that.</summary>
    internal HashSet<int> Incomplete { get; } = [];

    /// <summary>The bars in which something was read that is not printed, or an accidental was not read.</summary>
    internal HashSet<int> Doubtful { get; } = [];

    /// <summary>The bars worth checking against the page.</summary>
    internal IEnumerable<int> Suspect => Completed.Concat(Incomplete).Concat(Doubtful);
}
