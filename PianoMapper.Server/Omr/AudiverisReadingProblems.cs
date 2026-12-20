namespace PianoMapper.Server.Omr;

/// <summary>Where an Audiveris reading contradicts itself, so it must be wrong whatever the page prints.</summary>
/// <param name="OverfullMeasures">The 1-based positions of the measures whose notes last longer than their meter.</param>
/// <param name="ShortMeasures">The 1-based positions of the measures that end early, pickups aside.</param>
/// <param name="LostMeasures">
/// The measures Audiveris read but left out of its MusicXML, by page and by their number counted from the top of that page.
/// </param>
/// <param name="StavesWithoutClef">The staves whose clef was not read, so that their pitches are guesses.</param>
internal sealed record AudiverisReadingProblems(
    IReadOnlyList<int> OverfullMeasures,
    IReadOnlyList<int> ShortMeasures,
    IReadOnlyList<(int Page, int Number)> LostMeasures,
    int StavesWithoutClef)
{
    /// <summary>
    /// The 1-based positions of the measures that <see cref="AudiverisRhythmRepair"/> repaired, or found to lack something. They
    /// are worth checking, but do not contradict themselves.
    /// </summary>
    internal IReadOnlyList<int> SuspectMeasures { get; init; } = [];

    internal PhotoCoverage? Coverage { get; init; }

    internal int Count => OverfullMeasures.Count + ShortMeasures.Count + LostMeasures.Count + StavesWithoutClef;
}
