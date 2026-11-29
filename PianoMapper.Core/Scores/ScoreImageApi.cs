using System.Collections.Frozen;

namespace PianoMapper.Scores;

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

    /// <summary>Answers <see cref="ScoreImageCapabilities"/>; holds no secrets.</summary>
    public const string CapabilitiesRoute = "api/score-images/capabilities";

    public const string ImportIdHeader = "X-PianoMapper-Import-Id";

    public const string SourceNameHeader = "X-PianoMapper-Source-Name";

    /// <summary>
    /// ASCII-only import warnings for the converted score, joined with <see cref="ImportWarningSeparator"/>.
    /// </summary>
    public const string ImportWarningsHeader = "X-PianoMapper-Import-Warnings";

    public const char ImportWarningSeparator = '|';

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
