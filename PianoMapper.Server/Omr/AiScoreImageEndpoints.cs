using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using PianoMapper.Scores;
using PianoMapper.Server.Persistence;

namespace PianoMapper.Server.Omr;

/// <summary>
/// The AI image import routes. Each learner brings their own OpenRouter key: <see cref="ScoreImageApi.AiKeyRoute"/>
/// seals it, and every import sends the sealed key back. Both routes run only over HTTPS, and an import checks, before
/// recognition runs or anything is saved, that AI review is set up, that the sealed key opens and that OpenRouter accepts
/// the key; a refused import can be sent again with the same id. Neither the key nor the sealed key is ever logged or
/// returned in an import.
/// </summary>
internal static class AiScoreImageEndpoints
{
    /// <summary>Nginx's "client closed request": the learner cancelled, so nothing was saved and nobody reads the answer.</summary>
    private const int ClientClosedRequestStatusCode = 499;

    private const int MaximumSourceNameLength = 255;

    /// <summary>A key request is a few dozen bytes; anything much larger is not one.</summary>
    private const int MaximumKeyRequestBytes = 4 * 1024;

    internal static IEndpointRouteBuilder MapAiScoreImageEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(ScoreImageApi.CapabilitiesRoute, GetCapabilities);
        endpoints.MapPost(ScoreImageApi.AiKeyRoute, SealKeyAsync);
        endpoints.MapPost(ScoreImageApi.AiConversionRoute, ImportAsync);
        return endpoints;
    }

    private static IResult GetCapabilities(OpenRouterScoreReviewOptions options) =>
        Results.Ok(new ScoreImageCapabilities(options.IsAvailable));

    private static async Task<IResult> SealKeyAsync(HttpRequest request, OpenRouterScoreReviewOptions options,
        OpenRouterKeySealer sealer, OpenRouterScoreReviewClient reviewClient, CancellationToken cancellationToken)
    {
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        if (CheckRequest(request, options) is { } refusal)
        {
            return Refuse(request, refusal);
        }

        string? key = await ReadKeyAsync(request, cancellationToken).ConfigureAwait(false);
        if (!OpenRouterKeySealer.IsWellFormed(key))
        {
            return Refuse(request, ScoreImageAiRefusal.KeyMalformed);
        }

        try
        {
            OpenRouterKeyCheck check = await reviewClient.CheckKeyAsync(key, cancellationToken).ConfigureAwait(false);
            return CheckKey(check) is { } keyRefusal
                ? Refuse(request, keyRefusal)
                : Results.Ok(new ScoreImageAiKey(sealer.Seal(key), check.LimitRemaining));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Results.StatusCode(ClientClosedRequestStatusCode);
        }
    }

    private static async Task<IResult> ImportAsync(HttpRequest request, OpenRouterScoreReviewOptions options,
        OpenRouterKeySealer sealer, OpenRouterScoreReviewClient reviewClient, AiScoreImageImportService service,
        CancellationToken cancellationToken)
    {
        if (CheckRequest(request, options) is { } refusal)
        {
            return Refuse(request, refusal);
        }

        if (request.ContentLength is > ScoreImageApi.MaximumImageBytes)
        {
            return ImageTooLarge();
        }

        string? suppliedName = request.Headers[ScoreImageApi.SourceNameHeader].FirstOrDefault();
        string name = Path.GetFileName((suppliedName ?? string.Empty).Replace('\\', '/'));
        if (name.Length > MaximumSourceNameLength || string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(name)) ||
            !ScoreImageApi.RecognizedMediaTypes.TryGetValue(Path.GetExtension(name), out string? expectedType) ||
            !MediaTypeHeaderValue.TryParse(request.ContentType, out var mediaType) ||
            !string.Equals(mediaType.MediaType, expectedType, StringComparison.OrdinalIgnoreCase) ||
            !Guid.TryParse(request.Headers[ScoreImageApi.ImportIdHeader].FirstOrDefault(), out Guid importId) || importId == Guid.Empty)
        {
            return Results.Text("The image, file name, or import identifier is invalid.", statusCode: StatusCodes.Status400BadRequest);
        }

        if (sealer.Unseal(request.Headers[ScoreImageApi.AiKeyHeader].FirstOrDefault()) is not { } apiKey)
        {
            return Refuse(request, ScoreImageAiRefusal.KeyNeeded);
        }

        try
        {
            OpenRouterKeyCheck check = await reviewClient.CheckKeyAsync(apiKey, cancellationToken).ConfigureAwait(false);
            if (CheckKey(check) is { } keyRefusal)
            {
                return Refuse(request, keyRefusal);
            }

            byte[] image = await ReadImageAsync(request.Body, cancellationToken).ConfigureAwait(false);
            if (image.Length == 0)
            {
                return Results.Text("The score image is empty.", statusCode: StatusCodes.Status400BadRequest);
            }

            var result = await service.ImportAsync(image, name, expectedType, importId, apiKey, cancellationToken).ConfigureAwait(false);
            return Results.Ok(result with { LimitRemaining = check.LimitRemaining });
        }
        catch (ScoreImportConflictException)
        {
            return Results.Text("This import identifier was already used for another image.", statusCode: StatusCodes.Status409Conflict);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Results.StatusCode(ClientClosedRequestStatusCode);
        }
        catch (BodyTooLargeException)
        {
            return ImageTooLarge();
        }
        catch (AudiverisUnavailableException)
        {
            return Results.Text("Image recognition is unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (TimeoutException)
        {
            return Results.Text("Image recognition timed out.", statusCode: StatusCodes.Status504GatewayTimeout);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            return Results.Text("The score image could not be converted.", statusCode: StatusCodes.Status422UnprocessableEntity);
        }
    }

    /// <summary>What both AI routes need before they read anything: AI review set up, and HTTPS for the key.</summary>
    private static ScoreImageAiRefusal? CheckRequest(HttpRequest request, OpenRouterScoreReviewOptions options) =>
        !options.IsAvailable ? ScoreImageAiRefusal.NotSetUp
        : !request.IsHttps ? ScoreImageAiRefusal.InsecureConnection
        : null;

    private static ScoreImageAiRefusal? CheckKey(OpenRouterKeyCheck check) => check.Status switch
    {
        OpenRouterKeyStatus.Accepted => null,
        OpenRouterKeyStatus.Rejected => ScoreImageAiRefusal.KeyRejected,
        OpenRouterKeyStatus.CreditUsedUp => ScoreImageAiRefusal.CreditUsedUp,
        _ => ScoreImageAiRefusal.ProviderUnreachable,
    };

    private static IResult Refuse(HttpRequest request, ScoreImageAiRefusal refusal)
    {
        request.HttpContext.Response.Headers[ScoreImageApi.AiRefusalHeader] = refusal.ToString();
        (int statusCode, string message) = refusal switch
        {
            ScoreImageAiRefusal.NotSetUp => (StatusCodes.Status503ServiceUnavailable, "AI review is not set up on this server."),
            ScoreImageAiRefusal.InsecureConnection => (StatusCodes.Status403Forbidden, "AI review needs an HTTPS connection."),
            ScoreImageAiRefusal.KeyMalformed => (StatusCodes.Status400BadRequest, "That is not an OpenRouter key."),
            ScoreImageAiRefusal.KeyNeeded => (StatusCodes.Status401Unauthorized, "Enter your OpenRouter key."),
            ScoreImageAiRefusal.KeyRejected => (StatusCodes.Status401Unauthorized, "OpenRouter did not accept the key."),
            ScoreImageAiRefusal.CreditUsedUp => (StatusCodes.Status402PaymentRequired, "The OpenRouter key has no credit left."),
            _ => (StatusCodes.Status502BadGateway, "OpenRouter could not be reached to check the key."),
        };
        return Results.Text(message, statusCode: statusCode);
    }

    /// <summary>The key from a <see cref="ScoreImageAiKeyRequest"/> body, trimmed, or null when the body is not one.</summary>
    private static async Task<string?> ReadKeyAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.ContentLength is > MaximumKeyRequestBytes)
        {
            return null;
        }

        var limit = request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (limit is { IsReadOnly: false })
        {
            limit.MaxRequestBodySize = MaximumKeyRequestBytes;
        }

        try
        {
            byte[] body = await ReadBoundedAsync(request.Body, MaximumKeyRequestBytes, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize<ScoreImageAiKeyRequest>(body, JsonSerializerOptions.Web)?.Key?.Trim();
        }
        catch (Exception exception) when (exception is JsonException or BodyTooLargeException or BadHttpRequestException)
        {
            return null;
        }
    }

    private static IResult ImageTooLarge() =>
        Results.Text("The score image exceeds the 10 MiB limit.", statusCode: StatusCodes.Status413PayloadTooLarge);

    private static Task<byte[]> ReadImageAsync(Stream input, CancellationToken cancellationToken) =>
        ReadBoundedAsync(input, ScoreImageApi.MaximumImageBytes, cancellationToken);

    private static async Task<byte[]> ReadBoundedAsync(Stream input, int limit, CancellationToken cancellationToken)
    {
        using var output = new MemoryStream();
        byte[] buffer = new byte[Math.Min(81920, limit + 1)];
        int count;
        while ((count = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) != 0)
        {
            if (output.Length + count > limit)
            {
                throw new BodyTooLargeException();
            }

            output.Write(buffer, 0, count);
        }

        return output.ToArray();
    }

    private sealed class BodyTooLargeException : Exception;
}
