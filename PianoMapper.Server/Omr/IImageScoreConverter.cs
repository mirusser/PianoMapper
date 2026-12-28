namespace PianoMapper.Server.Omr;

internal interface IImageScoreConverter
{
    /// <param name="turn">
    /// Ends when the import has no time left, or with <paramref name="cancellationToken"/>. That stops the readings that still
    /// run, but one that is finished is kept.
    /// </param>
    /// <param name="cancellationToken">Nobody waits for the score any more.</param>
    Task<AudiverisReading> ConvertAsync(
        Stream image,
        string sourceName,
        CancellationToken turn,
        CancellationToken cancellationToken);
}
