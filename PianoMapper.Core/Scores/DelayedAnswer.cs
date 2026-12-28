namespace PianoMapper.Scores;

/// <summary>
/// The server's real answer to a conversion that took so long that the response had to start without it. Spaces come
/// before the JSON while the conversion runs, so a proxy that drops silent connections, as CloudFront does after two
/// minutes, keeps this one.
/// </summary>
public sealed record DelayedAnswer(int StatusCode, Dictionary<string, string[]> Headers, byte[] Body)
{
    public const string MediaType = "application/vnd.pianomapper.delayed-answer+json";
}
