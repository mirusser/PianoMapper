namespace PianoMapper.Scores;

/// <summary>
/// Why an AI route refused a request before converting or saving anything, sent by name in
/// <see cref="ScoreImageApi.AiRefusalHeader"/>. The same import id can be sent again once the cause is fixed.
/// </summary>
public enum ScoreImageAiRefusal
{
    /// <summary>The server does not offer AI review (off, or no model chosen). HTTP 503.</summary>
    NotSetUp,

    /// <summary>The request did not come over HTTPS, so it may not carry a key. HTTP 403.</summary>
    InsecureConnection,

    /// <summary>The text sent to <see cref="ScoreImageApi.AiKeyRoute"/> is not an OpenRouter key. HTTP 400.</summary>
    KeyMalformed,

    /// <summary>No sealed key came with the import, or this server cannot open the one that did. HTTP 401.</summary>
    KeyNeeded,

    /// <summary>OpenRouter did not accept the key. HTTP 401.</summary>
    KeyRejected,

    /// <summary>Nothing is left of the key's credit. HTTP 402.</summary>
    CreditUsedUp,

    /// <summary>OpenRouter could not be asked about the key. HTTP 502.</summary>
    ProviderUnreachable,

    /// <summary>Remembered key storage could not be accessed. HTTP 503.</summary>
    StorageUnavailable,
}
