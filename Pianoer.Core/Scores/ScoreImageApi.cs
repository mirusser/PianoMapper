using System.Collections.Frozen;

namespace Pianoer.Scores;

/// <summary>
/// The parts of the score-image import contract that the hosted server and the browser client both name: routes,
/// request and response headers, the upload limit, accepted recognition types, the media type of a returned score, and
/// the title suffix of an AI-improved version.
/// </summary>
public static class ScoreImageApi
{
    /// <summary>
    /// Relative, like the standard conversion route, so the app still works when it is deployed under a sub-path.
    /// </summary>
    public const string AlternateConversionRoute = "api/score-images/convert-alternate";

    public const string AiConversionRoute = "api/score-images/convert-with-ai";

    /// <summary>
    /// Takes the learner's OpenRouter key (<see cref="ScoreImageAiKeyRequest"/>), confirms it with OpenRouter and answers
    /// with a browser-bound reference (<see cref="ScoreImageAiKey"/>). HTTPS only.
    /// </summary>
    public const string AiKeyRoute = "api/score-images/ai-key";

    public const string RestoreAiKeyRoute = AiKeyRoute + "/restore";
    public const string ForgetAiKeyRoute = AiKeyRoute + "/forget";
    public const string RestoreAiKeyHeaderValue = "restore";

    /// <summary>
    /// Answers <see cref="ScoreImageCapabilities"/>; holds no secrets. Only copies of the app cached before the learner
    /// brought their own key still ask it.
    /// </summary>
    public const string CapabilitiesRoute = "api/score-images/capabilities";

    /// <summary>The sealed key that <see cref="AiKeyRoute"/> returned, never the key itself. Required by <see cref="AiConversionRoute"/>.</summary>
    public const string AiKeyHeader = "X-PianoMapper-Ai-Key";

    /// <summary>
    /// Set when an AI route refuses a request before converting anything: the <see cref="ScoreImageAiRefusal"/> member's
    /// name.
    /// </summary>
    public const string AiRefusalHeader = "X-PianoMapper-Ai-Refusal";

    /// <summary>The file failed screening and must not be offered for retry.</summary>
    public const string UploadRejectedHeader = "X-PianoMapper-Upload-Rejected";

    /// <summary>
    /// The import reached one of the server's limits on time and memory. The same file would reach it again, in the alternate
    /// recognizer too. The answer's text says what to do instead.
    /// </summary>
    public const string ImportStoppedHeader = "X-PianoMapper-Import-Stopped";

    public const string ImportIdHeader = "X-PianoMapper-Import-Id";

    /// <summary>The file's name, percent-encoded as UTF-8: a header cannot hold every letter of a name.</summary>
    public const string SourceNameHeader = "X-PianoMapper-Source-Name";

    /// <summary>
    /// ASCII-only import warnings for the converted score, joined with <see cref="ImportWarningSeparator"/>.
    /// </summary>
    public const string ImportWarningsHeader = "X-PianoMapper-Import-Warnings";

    public const char ImportWarningSeparator = '|';

    /// <summary>
    /// The app sends it with every conversion, to say that it can read a <see cref="DelayedAnswer"/>.
    /// </summary>
    public const string AllowDelayedAnswerHeader = "X-PianoMapper-Allow-Delayed-Answer";

    /// <summary>
    /// The line for the recognizers. GET <c>/{ticket}</c> answers an <see cref="ImportLinePosition"/> and tells the server
    /// that the visitor is still there; POST <c>/{ticket}/leave</c> cancels the import.
    /// </summary>
    public const string ImportLineRoute = "api/score-images/line";

    /// <summary>A GUID the app makes up for each conversion, to ask for its place in the line with.</summary>
    public const string ImportTicketHeader = "X-PianoMapper-Import-Ticket";

    /// <summary>
    /// A GUID the app makes up once and keeps in the browser. It tells apart people who share an internet address, and
    /// identifies nobody.
    /// </summary>
    public const string BrowserIdHeader = "X-PianoMapper-Browser-Id";

    /// <summary>The visitor's internet address, from the proxy in front of the server. Only believed with the secret.</summary>
    public const string VisitorAddressHeader = "X-PianoMapper-Visitor-Address";

    /// <summary>What the proxy proves with that a request came through it.</summary>
    public const string ProxySecretHeader = "X-PianoMapper-Proxy-Secret";

    /// <summary>The largest score image or score file a learner may upload: 10 MiB.</summary>
    public const int MaximumImageBytes = 10 * 1024 * 1024;

    public const string PdfMediaType = "application/pdf";

    /// <summary>The media type of a compressed MusicXML (<c>.mxl</c>) score returned by the server.</summary>
    public const string CompressedMusicXmlMediaType = "application/vnd.recordare.musicxml";

    /// <summary>Appended to the library and MusicXML titles of the AI-improved version of an imported image.</summary>
    public const string ImprovedTitleSuffix = " - AI-improved";

    /// <summary>The image types recognition accepts (JPEG and PNG), keyed by file extension, ignoring case.</summary>
    public static FrozenDictionary<string, string> ImageMediaTypes { get; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".jpeg"] = "image/jpeg",
            [".jpg"] = "image/jpeg",
            [".png"] = "image/png",
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>The file types accepted by the standard recognizer, keyed by extension.</summary>
    public static FrozenDictionary<string, string> RecognizedMediaTypes { get; } =
        ImageMediaTypes.Append(new KeyValuePair<string, string>(".pdf", PdfMediaType))
            .ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
}
