namespace PianoMapper.Server.Omr;

/// <param name="Timeout">For one reading. An import can need several.</param>
/// <param name="MemoryLimitMegabytes">
/// How much memory Java may use for the data of one reading, or null for what Audiveris is installed with. A PDF of up to
/// five pages has two readings at once, and each process takes up to 300 MB more than this.
/// </param>
internal sealed record AudiverisOptions(
    string ExecutablePath,
    TimeSpan Timeout,
    int? MemoryLimitMegabytes = null)
{
    /// <summary>What Audiveris takes at its start. With less, it doesn't start.</summary>
    internal const int MinimumMemoryLimitMegabytes = 512;
}
