namespace PianoMapper.Server.Omr;

/// <summary>A chord or rest of a bar as Audiveris recognized it, whether or not it found a time for it.</summary>
/// <param name="Symbols">Its noteheads, or its rest.</param>
/// <param name="Beams">The beams its stem reaches, hooks included.</param>
/// <param name="Flags">How many flags its stem has.</param>
/// <param name="IsTimed">Whether it is in a voice. Audiveris leaves a chord that is not out of its MusicXML.</param>
/// <param name="HasStemUp">Where its stem points, or null without a stem.</param>
internal sealed record ProjectChord(
    string Id,
    string Staff,
    IReadOnlyList<ProjectSymbol> Symbols,
    IReadOnlyList<ProjectSymbol> Beams,
    int Flags,
    int Dots,
    bool IsTimed,
    bool? HasStemUp)
{
    internal bool IsRest => Symbols[0].Kind == ProjectPage.RestKind;
}
