using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Npgsql;
using PianoMapper.Scores;
using PianoMapper.Server.Persistence;

namespace PianoMapper.Server.Omr;

/// <summary>
/// HTTPS-only AI routes. A temporary sealed key or a remembered reference requires the matching browser
/// cookie. Every import checks the key with OpenRouter before recognition or saving.
/// </summary>
internal static class AiScoreImageEndpoints
{
    /// <summary>Nginx's "client closed request": the learner cancelled, so nothing was saved and nobody reads the answer.</summary>
    private const int ClientClosedRequestStatusCode = 499;

    private const string BindingCookie = "__Host-PianoMapper-Ai";
    private const char RememberedPrefix = 'R';

    /// <summary>A key request is a few dozen bytes; anything much larger is not one.</summary>
    private const int MaximumKeyRequestBytes = 4 * 1024;

    internal static IEndpointRouteBuilder MapAiScoreImageEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(ScoreImageApi.CapabilitiesRoute, GetCapabilities);
        var routes = endpoints.MapGroup("").AddEndpointFilter(async (context, next) =>
        {
            try
            {
                return await next(context);
            }
            catch (Exception exception) when (exception is NpgsqlException or CryptographicException)
            {
                return Refuse(context.HttpContext.Request, ScoreImageAiRefusal.StorageUnavailable);
            }
        });
        routes.MapPost(ScoreImageApi.AiKeyRoute, SealKeyAsync);
        routes.MapPost(ScoreImageApi.RestoreAiKeyRoute, RestoreAsync);
        routes.MapPost(ScoreImageApi.ForgetAiKeyRoute, ForgetAsync);
        routes.MapPost(ScoreImageApi.AiConversionRoute, ImportAsync);
        return endpoints;
    }

    private static IResult GetCapabilities(OpenRouterScoreReviewOptions options) =>
        Results.Ok(new ScoreImageCapabilities(options.IsAvailable));

    private static async Task<IResult> SealKeyAsync(HttpRequest request, OpenRouterScoreReviewOptions options,
        OpenRouterKeySealer sealer, RememberedOpenRouterKeys keys, OpenRouterScoreReviewClient reviewClient,
        CancellationToken cancellationToken)
    {
        if (CheckRequest(request, options) is { } refusal)
        {
            return Refuse(request, refusal);
        }

        var submission = await ReadKeyAsync(request, cancellationToken).ConfigureAwait(false);
        string? key = submission?.Key?.Trim();
        if (submission is null || !OpenRouterKeySealer.IsWellFormed(key))
        {
            return Refuse(request, ScoreImageAiRefusal.KeyMalformed);
        }

        try
        {
            OpenRouterKeyCheck check = await reviewClient.CheckKeyAsync(key, cancellationToken).ConfigureAwait(false);
            if (CheckKey(check) is { } keyRefusal)
            {
                return Refuse(request, keyRefusal);
            }

            string? previous = DeviceHash(request.Cookies[BindingCookie]);
            string binding = Convert.ToHexString(RandomNumberGenerator.GetBytes(OpenRouterKeySealer.BindingBytes));
            var cookie = CookieSettings();
            ScoreImageAiKey result;
            if (submission.Remember)
            {
                binding = RememberedPrefix + binding;
                string device = DeviceHash(binding)!;
                await keys.SaveAsync(device, key, previous, cancellationToken).ConfigureAwait(false);
                cookie.MaxAge = RememberedOpenRouterKeys.MaximumLifetime;
                result = new ScoreImageAiKey(device, check.LimitRemaining) { Remembered = true };
            }
            else
            {
                if (previous is not null)
                {
                    await keys.ForgetAsync(previous, cancellationToken).ConfigureAwait(false);
                }

                result = new ScoreImageAiKey(sealer.Seal(key, binding), check.LimitRemaining);
            }

            request.HttpContext.Response.Cookies.Append(BindingCookie, binding, cookie);
            return Results.Ok(result);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Results.StatusCode(ClientClosedRequestStatusCode);
        }
    }

    private static CookieOptions CookieSettings() => new()
    {
        HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/",
    };

    // Temporary cookies have no prefix and never trigger a database lookup.
    private static string? DeviceHash(string? binding) =>
        binding is { Length: 1 + OpenRouterKeySealer.BindingBytes * 2 } && binding[0] == RememberedPrefix
            ? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(binding)))
            : null;

    private static async Task<IResult> RestoreAsync(HttpRequest request, RememberedOpenRouterKeys keys,
        OpenRouterScoreReviewOptions options, OpenRouterScoreReviewClient reviewClient, CancellationToken cancellationToken)
    {
        if (!request.IsHttps || request.Headers[ScoreImageApi.AiKeyHeader] != ScoreImageApi.RestoreAiKeyHeaderValue)
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        string? device = DeviceHash(request.Cookies[BindingCookie]);
        if (device is null)
        {
            return Results.NoContent();
        }

        string? key;
        try
        {
            key = await keys.FindAsync(device, cancellationToken).ConfigureAwait(false);
            if (key is null)
            {
                return Results.NoContent();
            }
        }
        catch (CryptographicException)
        {
            // The row exists. Keep Forget and Replace available even if the original key ring is lost.
            key = null;
        }

        var check = options.IsAvailable && OpenRouterKeySealer.IsWellFormed(key)
            ? await reviewClient.CheckKeyAsync(key, cancellationToken).ConfigureAwait(false)
            : null;
        return Results.Ok(new ScoreImageAiKey(device, check?.LimitRemaining)
        {
            Remembered = true,
            CreditUnavailable = check?.Status != OpenRouterKeyStatus.Accepted,
        });
    }

    private static async Task<IResult> ForgetAsync(HttpRequest request, RememberedOpenRouterKeys keys,
        CancellationToken cancellationToken)
    {
        if (!request.IsHttps || !request.Headers.ContainsKey(ScoreImageApi.AiKeyHeader))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        // Another tab may already have replaced this browser's key.
        string? device = DeviceHash(request.Cookies[BindingCookie]);
        if (device is null || request.Headers[ScoreImageApi.AiKeyHeader] != device)
        {
            return Results.Conflict();
        }

        await keys.ForgetAsync(device, cancellationToken).ConfigureAwait(false);
        request.HttpContext.Response.Cookies.Delete(BindingCookie, CookieSettings());
        return Results.NoContent();
    }

    private static async Task<IResult> ImportAsync(HttpRequest request, OpenRouterScoreReviewOptions options,
        OpenRouterKeySealer sealer, RememberedOpenRouterKeys keys, OpenRouterScoreReviewClient reviewClient,
        AiScoreImageImportService service, ImportLine line, CancellationToken cancellationToken)
    {
        if (CheckRequest(request, options) is { } refusal)
        {
            return Refuse(request, refusal);
        }

        if (!Guid.TryParse(request.Headers[ScoreImageApi.ImportIdHeader].ToString(), out Guid importId) || importId == Guid.Empty)
        {
            return Results.Text("The import identifier is invalid.", statusCode: StatusCodes.Status400BadRequest);
        }

        string? binding = request.Cookies[BindingCookie];
        string? device = DeviceHash(binding);
        string handle = request.Headers[ScoreImageApi.AiKeyHeader].ToString();
        if (device is not null && device != handle)
        {
            return Refuse(request, ScoreImageAiRefusal.KeyNeeded);
        }

        string? apiKey = device is null
            ? sealer.Unseal(handle, binding)
            : await keys.FindAsync(device, cancellationToken).ConfigureAwait(false);
        if (!OpenRouterKeySealer.IsWellFormed(apiKey))
        {
            return Refuse(request, ScoreImageAiRefusal.KeyNeeded);
        }

        try
        {
            using var place = line.Enter(request.HttpContext);
            var upload = await place.ReceiveAsync(received => ScoreUpload.ReadAsync(request, received), cancellationToken).ConfigureAwait(false);
            OpenRouterKeyCheck check = await reviewClient.CheckKeyAsync(apiKey, cancellationToken).ConfigureAwait(false);
            if (CheckKey(check) is { } keyRefusal)
            {
                return Refuse(request, keyRefusal);
            }

            if (device is not null && !await keys.RenewAsync(device, cancellationToken).ConfigureAwait(false))
            {
                return Refuse(request, ScoreImageAiRefusal.KeyNeeded);
            }

            var result = await service.ImportAsync(upload, importId, apiKey, place, cancellationToken)
                .ConfigureAwait(false);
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
            ScoreImageAiRefusal.StorageUnavailable => (StatusCodes.Status503ServiceUnavailable, "Remembered key storage is unavailable."),
            _ => (StatusCodes.Status502BadGateway, "OpenRouter could not be reached to check the key."),
        };
        return Results.Text(message, statusCode: statusCode);
    }

    private static async Task<ScoreImageAiKeyRequest?> ReadKeyAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!request.HasJsonContentType() || request.ContentLength is > MaximumKeyRequestBytes)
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
            byte[] body = await ScoreUpload.ReadBoundedAsync(request, MaximumKeyRequestBytes, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize<ScoreImageAiKeyRequest>(body, JsonSerializerOptions.Web);
        }
        catch (Exception exception) when (exception is JsonException or BadHttpRequestException)
        {
            return null;
        }
    }
}
