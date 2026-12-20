namespace PianoMapper.Server.Omr;

/// <summary>What Audiveris recognized on one page, and where.</summary>
/// <param name="Width">In pixels.</param>
/// <param name="Unit">The pixels Audiveris counts as one staff space when it writes positions into its MusicXML.</param>
/// <param name="StaffSpace">The distance between two staff lines, in pixels.</param>
/// <param name="Bars">In the order of the MusicXML measures of the page.</param>
/// <param name="Image">The page in black and white as a PNG file, or null.</param>
internal sealed record ProjectPage(
    int Width,
    int Height,
    int Unit,
    double StaffSpace,
    IReadOnlyList<ProjectBar> Bars,
    IReadOnlyList<ProjectSymbol> Symbols,
    byte[]? Image)
{
    internal const string HeadKind = "head";
    internal const string RestKind = "rest";
}
