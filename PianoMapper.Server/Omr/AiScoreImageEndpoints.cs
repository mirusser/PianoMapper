using System.Net.Http.Headers;
using PianoMapper.Scores;
using PianoMapper.Server.Persistence;

namespace PianoMapper.Server.Omr;

internal static class AiScoreImageEndpoints
{
    /// <summary>Nginx's "client closed request": the learner cancelled, so nothing was saved and nobody reads the answer.</summary>
    private const int ClientClosedRequestStatusCode = 499;

    private const int MaximumSourceNameLength = 255;

    internal static IEndpointRouteBuilder MapAiScoreImageEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(ScoreImageApi.CapabilitiesRoute, GetCapabilities);
        endpoints.MapPost(ScoreImageApi.AiConversionRoute, ImportAsync);
        return endpoints;
    }

    private static IResult GetCapabilities(OpenRouterScoreReviewOptions options) =>
        Results.Ok(new ScoreImageCapabilities(options.IsAvailable));

    private static async Task<IResult> ImportAsync(HttpRequest request, AiScoreImageImportService service, CancellationToken cancellationToken)
    {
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

        try
        {
            byte[] image = await ReadImageAsync(request.Body, cancellationToken).ConfigureAwait(false);
            if (image.Length == 0)
            {
                return Results.Text("The score image is empty.", statusCode: StatusCodes.Status400BadRequest);
            }

            var result = await service.ImportAsync(image, name, expectedType, importId, cancellationToken).ConfigureAwait(false);
            return Results.Ok(result);
        }
        catch (ScoreImportConflictException)
        {
            return Results.Text("This import identifier was already used for another image.", statusCode: StatusCodes.Status409Conflict);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Results.StatusCode(ClientClosedRequestStatusCode);
        }
        catch (ImageTooLargeException)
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

    private static IResult ImageTooLarge() =>
        Results.Text("The score image exceeds the 10 MiB limit.", statusCode: StatusCodes.Status413PayloadTooLarge);

    private static async Task<byte[]> ReadImageAsync(Stream input, CancellationToken cancellationToken)
    {
        using var output = new MemoryStream();
        byte[] buffer = new byte[81920];
        int count;
        while ((count = await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) != 0)
        {
            if (output.Length + count > ScoreImageApi.MaximumImageBytes)
            {
                throw new ImageTooLargeException();
            }

            output.Write(buffer, 0, count);
        }

        return output.ToArray();
    }

    private sealed class ImageTooLargeException : Exception;
}
