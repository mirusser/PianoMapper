using System.Collections.Frozen;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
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
    /// Sends the learner's OpenRouter key to the server once, which checks it with OpenRouter and answers it sealed; only
    /// the sealed key is kept. Never sent over plain HTTP.
    /// </summary>
    /// <exception cref="AiImportRefusedException">The key was not sent, or the server or OpenRouter refused it.</exception>
    internal async Task<ScoreImageAiKey> SealAiKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        EnsureHttps();
        using var content = new StringContent(
            JsonSerializer.Serialize(new ScoreImageAiKeyRequest(key.Trim()), JsonSerializerOptions.Web), Encoding.UTF8, "application/json");
        using var response = await httpClient.PostAsync(ScoreImageApi.AiKeyRoute, content, cancellationToken);
        ThrowIfRefused(response);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed)
        {
            throw new AiImportRefusedException(ScoreImageAiRefusal.NotSetUp);
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidDataException($"Saving the OpenRouter key failed (HTTP {(int)response.StatusCode}).");
        }

        var sealedKey = await response.Content.ReadFromJsonAsync<ScoreImageAiKey>(cancellationToken);
        return sealedKey is { SealedKey.Length: > 0 }
            ? sealedKey
            : throw new InvalidDataException("The server did not return a sealed key.");
    }

    /// <param name="sealedKey">The learner's key as <see cref="SealAiKeyAsync"/> returned it. Never sent over plain HTTP.</param>
    /// <exception cref="AiImportRefusedException">The server refused the import before converting it, or it was not sent.</exception>
    internal async Task<AiScoreImportResult> ReadWithAiAsync(
        Stream source, string sourceName, Guid importId, string sealedKey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrEmpty(sourceName);
        ArgumentException.ThrowIfNullOrEmpty(sealedKey);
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
        EnsureHttps();
        request.Headers.TryAddWithoutValidation(ScoreImageApi.AiKeyHeader, sealedKey);
        using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        ThrowIfRefused(response);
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
            result.ManualFixes!)
        {
            OriginalSource = result.Original,
            ImprovedSource = result.Improved,
            LimitRemaining = result.LimitRemaining,
        };
    }

    /// <summary>A key may only travel over HTTPS, so the app refuses to send one to a plain HTTP server.</summary>
    private void EnsureHttps()
    {
        if (httpClient.BaseAddress?.Scheme != Uri.UriSchemeHttps)
        {
            throw new AiImportRefusedException(ScoreImageAiRefusal.InsecureConnection);
        }
    }

    private static void ThrowIfRefused(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode &&
            response.Headers.TryGetValues(ScoreImageApi.AiRefusalHeader, out var values) &&
            Enum.TryParse(values.FirstOrDefault(), out ScoreImageAiRefusal refusal) &&
            Enum.IsDefined(refusal))
        {
            throw new AiImportRefusedException(refusal);
        }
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
