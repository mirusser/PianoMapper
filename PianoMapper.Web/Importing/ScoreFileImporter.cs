using System.Collections.Frozen;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Components.WebAssembly.Http;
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
        ImportTicket? ticket = null,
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

        return await ReadImageAsync(source, mediaType, sourceName, ConversionEndpoint, ticket, cancellationToken);
    }

    /// <summary>
    /// Sends a JPEG or PNG to the server's alternate recognizer. The user asks for this after the standard recognizer
    /// failed, so it is never a silent fallback, and the result always carries <see cref="AlternateRecognizerWarning"/>.
    /// </summary>
    internal async Task<MusicXmlReadResult> ReadWithAlternateRecognizerAsync(
        Stream source,
        string sourceName,
        ImportTicket? ticket = null,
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
            ticket,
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
    /// Sends a key once over HTTPS. Only explicit opt-in permits the server to retain it.
    /// </summary>
    /// <exception cref="AiImportRefusedException">The key was not sent, or the server or OpenRouter refused it.</exception>
    internal async Task<ScoreImageAiKey> SealAiKeyAsync(string key, bool remember = false, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        EnsureHttps();
        using var request = new HttpRequestMessage(HttpMethod.Post, ScoreImageApi.AiKeyRoute)
        {
            Content = new StringContent(JsonSerializer.Serialize(new ScoreImageAiKeyRequest(key.Trim()) { Remember = remember }, JsonSerializerOptions.Web),
                Encoding.UTF8, "application/json"),
        };
        using var response = await SendAsync(request, cancellationToken);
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
        return sealedKey is { SealedKey.Length: > 0 } && sealedKey.Remembered == remember
            ? sealedKey
            : throw new InvalidDataException("The server could not confirm the requested key lifetime.");
    }

    internal async Task<ScoreImageAiKey?> RestoreAiKeyAsync(CancellationToken cancellationToken = default)
    {
        EnsureHttps();
        using var request = new HttpRequestMessage(HttpMethod.Post, ScoreImageApi.RestoreAiKeyRoute);
        request.Headers.Add(ScoreImageApi.AiKeyHeader, ScoreImageApi.RestoreAiKeyHeaderValue);
        using var response = await SendAsync(request, cancellationToken);
        if (response.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed)
        {
            return null;
        }

        ThrowIfRefused(response);
        response.EnsureSuccessStatusCode();
        var key = await response.Content.ReadFromJsonAsync<ScoreImageAiKey>(cancellationToken);
        return key is { Remembered: true, SealedKey.Length: > 0 } ? key : null;
    }

    internal async Task ForgetAiKeyAsync(string handle, CancellationToken cancellationToken = default)
    {
        EnsureHttps();
        using var request = new HttpRequestMessage(HttpMethod.Post, ScoreImageApi.ForgetAiKeyRoute);
        request.Headers.Add(ScoreImageApi.AiKeyHeader, handle);
        using var response = await SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.NoContent)
        {
            throw new InvalidDataException("Could not confirm removal of the remembered key.");
        }
    }

    /// <param name="sealedKey">The learner's key as <see cref="SealAiKeyAsync"/> returned it. Never sent over plain HTTP.</param>
    /// <exception cref="AiImportRefusedException">The server refused the import before converting it, or it was not sent.</exception>
    internal async Task<AiScoreImportResult> ReadWithAiAsync(
        Stream source, string sourceName, Guid importId, string sealedKey, ImportTicket? ticket = null, CancellationToken cancellationToken = default)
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
        AddConversionHeaders(request, ticket);
        EnsureHttps();
        request.Headers.TryAddWithoutValidation(ScoreImageApi.AiKeyHeader, sealedKey);
        using var response = await SendAsync(request, cancellationToken);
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

    /// <summary>
    /// How many imports have their turn before this one, or null when it isn't waiting. Asking also shows the server that
    /// this page is still there.
    /// </summary>
    internal async Task<int?> FindPlaceInLineAsync(ImportTicket ticket, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{ScoreImageApi.ImportLineRoute}/{ticket.Id}");
        using var response = await SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ImportLinePosition>(cancellationToken))?.Ahead;
    }

    /// <summary>Where an import's place is given back.</summary>
    internal static string GetLeaveRoute(ImportTicket ticket) => $"{ScoreImageApi.ImportLineRoute}/{ticket.Id}/leave";

    internal async Task LeaveLineAsync(ImportTicket ticket, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, GetLeaveRoute(ticket));
        using var response = await SendAsync(request, cancellationToken);
    }

    internal bool HasSecureServer => httpClient.BaseAddress?.Scheme == Uri.UriSchemeHttps;

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!HasSecureServer && httpClient.BaseAddress?.IsLoopback != true)
        {
            throw new InvalidDataException("Open PianoMapper over HTTPS to import images and PDFs.");
        }

        request.SetBrowserRequestMode(BrowserRequestMode.SameOrigin);
        // Firefox sends Origin: null on these POSTs under the page's no-referrer policy.
        // Send only the origin, without the page path or query, so the server can verify it.
        request.SetBrowserRequestOption("referrerPolicy", "strict-origin");
        request.SetBrowserRequestOption("redirect", "error");
        request.SetBrowserRequestCache(BrowserRequestCache.NoStore);
        var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (response.Content.Headers.ContentType?.MediaType == DelayedAnswer.MediaType)
        {
            response = await ReadDelayedAsync(response, cancellationToken);
        }

        if (IsHostErrorPage(response) || response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout)
        {
            using (response)
            {
                throw new ImportUnavailableException(await DescribeUnavailableAsync(response, cancellationToken));
            }
        }

        if (!response.IsSuccessStatusCode && response.Headers.Contains(ScoreImageApi.ImportStoppedHeader))
        {
            using (response)
            {
                throw new ImportStoppedException((await response.Content.ReadAsStringAsync(cancellationToken)).Trim());
            }
        }

        if (!response.IsSuccessStatusCode && response.Headers.Contains(ScoreImageApi.UploadRejectedHeader))
        {
            response.Dispose();
            throw new ScoreUploadRejectedException();
        }

        return response;
    }

    private static async Task<HttpResponseMessage> ReadDelayedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using (response)
        {
            DelayedAnswer? answer;
            try
            {
                answer = await response.Content.ReadFromJsonAsync<DelayedAnswer>(cancellationToken);
            }
            catch (JsonException exception)
            {
                throw new HttpRequestException("The server stopped before it answered.", exception);
            }

            var result = new HttpResponseMessage((HttpStatusCode)answer!.StatusCode) { Content = new ByteArrayContent(answer.Body) };
            foreach (var (name, values) in answer.Headers)
            {
                if (!result.Headers.TryAddWithoutValidation(name, values))
                {
                    result.Content.Headers.TryAddWithoutValidation(name, values);
                }
            }

            return result;
        }
    }

    /// <summary>A key may only travel over HTTPS, so the app refuses to send one to a plain HTTP server.</summary>
    private void EnsureHttps()
    {
        if (!HasSecureServer)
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
        ImportTicket? ticket,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StreamContent(source),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        request.Headers.TryAddWithoutValidation(ScoreImageApi.SourceNameHeader, Path.GetFileName(sourceName));
        AddConversionHeaders(request, ticket);

        using var response = await SendAsync(request, cancellationToken);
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

    /// <summary>
    /// PianoMapper.Server explains a failure in plain text. A web page or an XML document comes from the CDN or static
    /// host in front of it, while the server is switched off or missing.
    /// </summary>
    private static bool IsHostErrorPage(HttpResponseMessage response) =>
        !response.IsSuccessStatusCode &&
        response.Content.Headers.ContentType?.MediaType is "text/html" or "application/xml";

    private static async Task<string> DescribeUnavailableAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        string answer = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim();
        bool isRefusal = response.StatusCode == HttpStatusCode.TooManyRequests;
        if (IsHostErrorPage(response))
        {
            // CloudFront sends 403 for other reasons too, but writes this only for its firewall.
            return isRefusal || answer.Contains("Request blocked", StringComparison.OrdinalIgnoreCase)
                ? ImportUnavailableException.Blocked
                : ImportUnavailableException.SwitchedOff;
        }

        return answer.Length > 0 ? answer : ImportUnavailableException.Busy;
    }

    private static void AddConversionHeaders(HttpRequestMessage request, ImportTicket? ticket)
    {
        request.Headers.Add(ScoreImageApi.AllowDelayedAnswerHeader, "true");
        if (ticket is not null)
        {
            request.Headers.Add(ScoreImageApi.ImportTicketHeader, ticket.Id.ToString());
            request.Headers.Add(ScoreImageApi.BrowserIdHeader, ticket.Browser.ToString());
        }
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
