namespace PianoMapper.Server.Omr;

/// <summary>Tells the characters of a PDF apart, whatever the font calls them.</summary>
/// <param name="Height">Of its ink, in points.</param>
/// <param name="Proportion">Its width by its height.</param>
/// <param name="Baseline">How far up its ink the baseline runs, by its height.</param>
/// <param name="Start">How far into its ink the writing position is, by its width.</param>
internal readonly record struct PdfCharacterKey(
    string Font, string Value, double Size, double Height, double Proportion, double Baseline, double Start)
{
    private const double OutlineTolerance = 0.03;

    /// <summary>Whether it looks like the other one, only drawn at another size, as a clef change looks like a clef.</summary>
    internal bool HasOutlineOf(PdfCharacterKey other) =>
        GetOutlineDistance(other) < OutlineTolerance;

    internal double GetOutlineDistance(PdfCharacterKey other) => Math.Max(
        Math.Abs((Proportion / other.Proportion) - 1),
        Math.Max(Math.Abs(Baseline - other.Baseline), Math.Abs(Start - other.Start)));
}
