namespace PianoMapper.Server.Omr;

/// <summary>PDFs or images: one import of a lane runs at a time, and the others of that lane wait for it.</summary>
internal sealed class ImportLane
{
    /// <summary>How many imports have had their turn.</summary>
    internal long TurnCount { get; set; }
}
