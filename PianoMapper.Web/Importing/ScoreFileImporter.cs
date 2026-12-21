using System.Collections.Frozen;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using PianoMapper.Music;
using PianoMapper.Scores;

namespace PianoMapper.Web.Importing;

internal sealed class ScoreFileImporter(HttpClient httpClient)
{
    private const string ConversionEndpoint = "api/score-images/convert";

    /// <summary>
    /// Added to every alternate-recognizer import: it is slower and less precise than Audiveris, so whatever it read
    /// should be checked against the image even when it reports no measures of its own.
    /// </summary>
    internal const string AlternateRecognizerWarning = "alternate recognizer (less precise)";

    private static readonly FrozenSet<string> MusicXmlExtensions = new[]
    {
        ".mxl",
        ".musicxml",
        ".xml",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    internal async Task<MusicXmlReadResult> ReadAsync(
        Stream source,
        string sourceName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrEmpty(sourceName);

        string extension = Path.GetExtension(sourceName);
        if (MusicXmlExtensions.Contains(extension))
        {
            return new MusicXmlScoreReader().ReadWithWarnings(source, sourceName);
        }

        if (!ScoreImageApi.RecognizedMediaTypes.TryGetValue(extension, out string? mediaType))
        {
            throw new NotSupportedException($"Unsupported score file extension '{extension}'.");
        }

        return await ReadImageAsync(source, mediaType, sourceName, ConversionEndpoint, cancellationToken);
    }

    /// <summary>
    /// Sends a JPEG or PNG to the server's alternate recognizer. The user asks for this after the standard recognizer
    /// failed, so it is never a silent fallback, and the result always carries <see cref="AlternateRecognizerWarning"/>.
    /// </summary>
    internal async Task<MusicXmlReadResult> ReadWithAlternateRecognizerAsync(
        Stream source,
        string sourceName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrEmpty(sourceName);

        string extension = Path.GetExtension(sourceName);
        if (!ScoreImageApi.ImageMediaTypes.TryGetValue(extension, out string? mediaType))
        {
            throw new NotSupportedException($"The alternate recognizer reads JPEG and PNG images only, not '{extension}'.");
        }

        MusicXmlReadResult result = await ReadImageAsync(
            source,
            mediaType,
            sourceName,
            ScoreImageApi.AlternateConversionRoute,
            cancellationToken);
        return result with
        {
            Warnings = [new MusicXmlImportWarning(AlternateRecognizerWarning, 1), .. result.Warnings],
        };
    }

    internal static bool IsImageFile(string sourceName) =>
        ScoreImageApi.ImageMediaTypes.ContainsKey(Path.GetExtension(sourceName));

    internal static bool IsRecognizedFile(string sourceName) =>
        ScoreImageApi.RecognizedMediaTypes.ContainsKey(Path.GetExtension(sourceName));

    /// <summary>
    /// Whether the server offers AI review of image imports. False when it does not, and when there is no server to ask
    /// (the standalone PWA) or it cannot be reached.
    /// </summary>
    internal async Task<bool> IsAiReviewAvailableAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var capabilities = await httpClient.GetFromJsonAsync<ScoreImageCapabilities>(
                ScoreImageApi.CapabilitiesRoute,
                cancellationToken);
            return capabilities?.IsAiReviewAvailable == true;
        }
        catch (Exception exception) when (ScoreImportFailure.IsExpected(exception))
        {
            return false;
        }
    }

    internal async Task<AiScoreImportResult> ReadWithAiAsync(
        Stream source, string sourceName, Guid importId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrEmpty(sourceName);
        if (!ScoreImageApi.RecognizedMediaTypes.TryGetValue(Path.GetExtension(sourceName), out string? mediaType))
        {
            throw new NotSupportedException("AI improvement is available for JPEG, PNG and PDF files only.");
        }

        if (importId == Guid.Empty)
        {
            throw new ArgumentException("An import identifier is required.", nameof(importId));
        }
        using var request = new HttpRequestMessage(HttpMethod.Post, ScoreImageApi.AiConversionRoute)
        {
            Content = new StreamContent(source),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        request.Headers.TryAddWithoutValidation(ScoreImageApi.SourceNameHeader, Path.GetFileName(sourceName));
        request.Headers.TryAddWithoutValidation(ScoreImageApi.ImportIdHeader, importId.ToString());
        using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidDataException($"AI image import failed (HTTP {(int)response.StatusCode}).");
        }

        var result = await response.Content.ReadFromJsonAsync<ScoreImageAiResult>(cancellationToken) ??
            throw new InvalidDataException("The AI image import response was empty.");
        bool hasOriginal = result.Original is { Length: > 0 };
        bool hasImproved = result.Improved is { Length: > 0 };
        int fixes = result.ManualFixes?.Count ?? -1;
        bool hasConsistentFixes = result.ManualFixes is not null && result.ManualFixes.All(fix => !string.IsNullOrWhiteSpace(fix)) &&
            result.Status switch
            {
                ScoreImageAiStatus.PartiallyImproved => fixes > 0,
                ScoreImageAiStatus.ImprovementFailed => true,
                _ => fixes == 0,
            };
        bool isValid = hasConsistentFixes && result.Status switch
        {
            ScoreImageAiStatus.Improved or ScoreImageAiStatus.PartiallyImproved =>
                hasOriginal && hasImproved && result.OriginalId.HasValue && result.ImprovedId.HasValue,
            ScoreImageAiStatus.NoChanges or ScoreImageAiStatus.Unavailable or ScoreImageAiStatus.ImprovementFailed or
                ScoreImageAiStatus.ValidationFailed or ScoreImageAiStatus.TimedOut =>
                hasOriginal && result.OriginalId.HasValue && !hasImproved && result.ImprovedId is null,
            ScoreImageAiStatus.PersistenceFailed =>
                hasOriginal && result.OriginalId is null && !hasImproved && result.ImprovedId is null,
            ScoreImageAiStatus.PreviouslyDeleted =>
                hasOriginal == result.OriginalId.HasValue && hasImproved == result.ImprovedId.HasValue &&
                (!hasOriginal || !hasImproved),
            _ => false,
        };
        if (!isValid || string.IsNullOrWhiteSpace(result.Summary) || result.OriginalId == Guid.Empty ||
            result.ImprovedId == Guid.Empty || (result.OriginalId.HasValue && result.OriginalId == result.ImprovedId))
        {
            throw new InvalidDataException("The AI image import response was inconsistent.");
        }

        MusicXmlReadResult? original = hasOriginal ? Parse(result.Original!, Path.ChangeExtension(sourceName, ".mxl")) : null;
        string improvedName = Path.GetFileNameWithoutExtension(sourceName) + ScoreImageApi.ImprovedTitleSuffix + ".mxl";
        MusicXmlReadResult? improved = hasImproved ? Parse(result.Improved!, improvedName) : null;
        // The server checked the version that opens: the improved one if there is one.
        if (improved is not null)
        {
            improved = AddServerWarnings(improved, result.ImportWarnings);
        }
        else if (original is not null)
        {
            original = AddServerWarnings(original, result.ImportWarnings);
        }

        return new AiScoreImportResult(result.Status, original, improved, result.OriginalId, result.ImprovedId, result.Summary,
            result.ManualFixes!) { OriginalSource = result.Original, ImprovedSource = result.Improved };
    }

    private static MusicXmlReadResult Parse(byte[] bytes, string sourceName)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return new MusicXmlScoreReader().ReadWithWarnings(stream, sourceName);
    }

    private async Task<MusicXmlReadResult> ReadImageAsync(
        Stream source,
        string mediaType,
        string sourceName,
        string endpoint,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StreamContent(source),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        request.Headers.TryAddWithoutValidation(ScoreImageApi.SourceNameHeader, Path.GetFileName(sourceName));

        using var response = await httpClient.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            string message = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim();
            throw new InvalidDataException(string.IsNullOrEmpty(message)
                ? $"Image recognition failed with HTTP status {(int)response.StatusCode}."
                : message);
        }

        byte[] musicXmlBytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        using var musicXml = new MemoryStream(musicXmlBytes, writable: false);
        string convertedName = Path.ChangeExtension(sourceName, ".mxl");
        MusicXmlReadResult result = new MusicXmlScoreReader().ReadWithWarnings(musicXml, convertedName);
        return AddServerWarnings(result, ReadServerWarnings(response)) with { SourceBytes = musicXmlBytes };
    }

    private static MusicXmlReadResult AddServerWarnings(MusicXmlReadResult result, IEnumerable<string> warnings) =>
        result with { Warnings = [.. warnings.Select(warning => new MusicXmlImportWarning(warning, 1)), .. result.Warnings] };

    private static IEnumerable<string> ReadServerWarnings(HttpResponseMessage response) =>
        response.Headers.TryGetValues(ScoreImageApi.ImportWarningsHeader, out var values)
            ? values.SelectMany(value => value.Split(
                ScoreImageApi.ImportWarningSeparator,
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            : [];
}
