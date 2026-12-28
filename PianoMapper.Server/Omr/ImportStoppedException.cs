namespace PianoMapper.Server.Omr;

/// <summary>An import that reached one of the server's limits.</summary>
internal sealed class ImportStoppedException(ImportLimit limit, Exception? innerException = null)
    : Exception($"The import reached its limit ({limit}).", innerException)
{
    internal ImportLimit Limit { get; } = limit;
}
