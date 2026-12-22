using PianoMapper.Scores;

namespace PianoMapper.Server.Omr;

internal static class ScoreImageEndpoints
{
    internal const string ConcurrencyPolicy = "score-images";

    internal static void MapScoreImageEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var logger = endpoints.ServiceProvider.GetRequiredService<ILogger<ScoreUpload>>();
        var routes = endpoints.MapGroup("").AddEndpointFilter((context, next) => GuardAsync(context, next, logger))
            .RequireRateLimiting(ConcurrencyPolicy);
        routes.MapAiScoreImageEndpoints();
        routes.MapPost("api/score-images/convert", ConvertAsync);
        routes.MapPost(ScoreImageApi.AlternateConversionRoute, ConvertAlternateAsync);
    }

    private static async ValueTask<object?> GuardAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next, ILogger logger)
    {
        HttpRequest request = context.HttpContext.Request;
        var address = context.HttpContext.Connection.RemoteIpAddress;
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        if (HttpMethods.IsPost(request.Method) &&
            (!request.IsHttps && address is not null && !System.Net.IPAddress.IsLoopback(address) ||
             request.Headers.TryGetValue("Sec-Fetch-Site", out var site) && site != "same-origin" ||
             request.Headers.TryGetValue("Origin", out var origin) &&
             !string.Equals(origin, $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase)))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            return await next(context);
        }
        catch (BadHttpRequestException exception)
        {
            return exception.StatusCode == StatusCodes.Status413PayloadTooLarge
                ? Results.Text("The score image exceeds the 10 MiB limit.", statusCode: StatusCodes.Status413PayloadTooLarge)
                : Results.Text("Check the score file name and format.", statusCode: StatusCodes.Status400BadRequest);
        }
        catch (ScoreUploadRejectedException exception)
        {
            context.HttpContext.Response.Headers[ScoreImageApi.UploadRejectedHeader] = "true";
            return Results.Text(exception.Message, statusCode: StatusCodes.Status422UnprocessableEntity);
        }
        catch (PdfRendererUnavailableException)
        {
            return Results.Text("PDF page screening is unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (OemerUnavailableException)
        {
            return Results.Text("The alternate recognizer is unavailable. Check Omr:OemerExecutable.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (AudiverisUnavailableException)
        {
            return Results.Text("Image recognition is unavailable.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (TimeoutException)
        {
            return Results.Text("Image recognition timed out.", statusCode: StatusCodes.Status504GatewayTimeout);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException or PdfRendererException)
        {
            return Results.Text("Could not read the score. Use a clear page of sheet music.", statusCode: StatusCodes.Status422UnprocessableEntity);
        }
        catch (OperationCanceledException) when (context.HttpContext.RequestAborted.IsCancellationRequested)
        {
            return Results.StatusCode(StatusCodes.Status499ClientClosedRequest);
        }
        catch (Exception exception)
        {
            // Developer exception pages include request headers. Keep this boundary opaque even in development.
            logger.LogError("Score request failed ({ExceptionType})", exception.GetType().Name);
            return Results.StatusCode(StatusCodes.Status500InternalServerError);
        }
    }

    private static async Task<IResult> ConvertAsync(HttpRequest request, HttpResponse response, IPdfPageRenderer renderer,
        IImageScoreConverter converter, AudiverisRhythmRepair rhythmRepair, CancellationToken cancellationToken)
    {
        var upload = await ScoreUpload.ReadAsync(request, cancellationToken);
        var prepared = await upload.PrepareAsync(renderer, cancellationToken);
        using var source = new MemoryStream(prepared.Source, writable: false);
        AudiverisReading reading = await converter.ConvertAsync(source, upload.Name, cancellationToken);
        byte[] musicXml = rhythmRepair.NormalizeAndRepair(reading, cancellationToken);
        var warnings = ImportWarnings.Describe(AudiverisReadingCheck.Find(musicXml, reading.Log));
        if (warnings.Count > 0)
        {
            response.Headers[ScoreImageApi.ImportWarningsHeader] = string.Join(ScoreImageApi.ImportWarningSeparator, warnings);
        }

        return Results.File(musicXml, ScoreImageApi.CompressedMusicXmlMediaType, Path.ChangeExtension(upload.Name, ".mxl"));
    }

    private static async Task<IResult> ConvertAlternateAsync(HttpRequest request, HttpResponse response, IPdfPageRenderer renderer,
        OemerImageScoreConverter converter, OemerMusicXmlPostProcessor postProcessor, CancellationToken cancellationToken)
    {
        var upload = await ScoreUpload.ReadAsync(request, cancellationToken);
        if (upload.MediaType == ScoreImageApi.PdfMediaType)
        {
            throw new NotSupportedException("The alternate recognizer only reads images.");
        }

        var prepared = await upload.PrepareAsync(renderer, cancellationToken);
        using var source = new MemoryStream(prepared.Source, writable: false);
        byte[] musicXml = await converter.ConvertAsync(source, upload.Name, cancellationToken);
        OemerPostProcessResult recognized = postProcessor.Process(musicXml);
        if (recognized.SuspectMeasures.Count > 0)
        {
            response.Headers[ScoreImageApi.ImportWarningsHeader] = ImportWarnings.DescribeSuspectMeasures(recognized.SuspectMeasures);
        }

        return Results.File(recognized.CompressedMusicXml, ScoreImageApi.CompressedMusicXmlMediaType, Path.ChangeExtension(upload.Name, ".mxl"));
    }
}
