namespace PianoMapper.Server.Omr;

/// <summary>One bar of a page: where it stands and the chords and rests Audiveris recognized in it.</summary>
/// <param name="Staves">The staves of its system, the upper one first.</param>
internal sealed record ProjectBar(
    double Left, double Right, IReadOnlyList<ProjectStaff> Staves, IReadOnlyList<ProjectChord> Chords);
