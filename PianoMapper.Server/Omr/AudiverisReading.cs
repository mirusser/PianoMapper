namespace PianoMapper.Server.Omr;

/// <summary>One recognition of a score as Audiveris wrote it, not yet normalized.</summary>
/// <param name="CompressedMusicXml">The score as a compressed MusicXML (<c>.mxl</c>) archive.</param>
/// <param name="Log">What Audiveris logged, which names the bars and clefs missing from the score.</param>
internal sealed record AudiverisReading(byte[] CompressedMusicXml, string Log)
{
    /// <summary>The project file Audiveris wrote with it, which holds what it recognized and where, or null.</summary>
    internal byte[]? Project { get; init; }

    /// <summary>The PDF it was read from, or null for an image.</summary>
    internal byte[]? Pdf { get; init; }

    /// <summary>The other readings of the same pages, the best first.</summary>
    internal IReadOnlyList<AudiverisReading> OtherReadings { get; init; } = [];
}
