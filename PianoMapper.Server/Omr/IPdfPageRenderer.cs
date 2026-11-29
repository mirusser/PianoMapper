namespace PianoMapper.Server.Omr;

internal interface IPdfPageRenderer
{
    Task<IReadOnlyList<byte[]>> RenderAsync(byte[] pdf, CancellationToken cancellationToken);
}
