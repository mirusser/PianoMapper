namespace PianoMapper.Server.Omr;

internal interface IImageScoreConverter
{
    Task<AudiverisReading> ConvertAsync(
        Stream image,
        string sourceName,
        CancellationToken cancellationToken);
}
