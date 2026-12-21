using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http.Features;
using PianoMapper.Recovery;

namespace PianoMapper.Server.Persistence;

internal static class RecoveryEndpoints
{
    internal static void MapRecoveryEndpoints(this IEndpointRouteBuilder endpoints, IConfiguration configuration)
    {
        string? token = configuration["Recovery:AccessToken"];
        byte[]? tokenHash = string.IsNullOrWhiteSpace(token) ? null : SHA256.HashData(Encoding.UTF8.GetBytes(token));
        int maximumBytes = configuration.GetValue("Recovery:MaximumBytes", BackupArchive.MaximumBytes);
        if (maximumBytes <= 0 || maximumBytes > BackupArchive.MaximumBytes)
        {
            throw new InvalidOperationException("Recovery:MaximumBytes must be between 1 and 134217728.");
        }

        var group = endpoints.MapGroup("/api/recovery")
            .AddEndpointFilter(async (context, next) =>
            {
                if (tokenHash is null)
                {
                    return Results.NotFound();
                }

                var request = context.HttpContext.Request;
                string authorization = request.Headers.Authorization.ToString();
                if (!request.IsHttps || !authorization.StartsWith("Bearer ", StringComparison.Ordinal) ||
                    !CryptographicOperations.FixedTimeEquals(tokenHash, SHA256.HashData(Encoding.UTF8.GetBytes(authorization[7..]))))
                {
                    return Results.Unauthorized();
                }
                context.HttpContext.Response.Headers.CacheControl = "no-store";
                return await next(context);
            })
            .AddEndpointFilter<PersistenceErrorFilter>();

        group.MapGet("/legacy", async (RecoveryRepository repository, CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.File(await repository.ExportLegacyAsync(cancellationToken), "application/octet-stream");
            }
            catch (InvalidDataException exception)
            {
                return Results.UnprocessableEntity(exception.Message);
            }
        });
        group.MapGet("/snapshots", async (RecoveryRepository repository, CancellationToken cancellationToken) =>
            Results.Ok(await repository.ListAsync(cancellationToken)));
        group.MapGet("/snapshots/{id:guid}", async (Guid id, RecoveryRepository repository, CancellationToken cancellationToken) =>
        {
            byte[]? payload = await repository.FindAsync(id, cancellationToken);
            return payload is null ? Results.NotFound() : Results.File(payload, "application/octet-stream");
        });
        group.MapPut("/snapshots/{id:guid}", async (Guid id, HttpRequest request, RecoveryRepository repository,
            CancellationToken cancellationToken) =>
        {
            if (id == Guid.Empty)
            {
                return Results.BadRequest("A snapshot identifier is required.");
            }

            var feature = request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (feature is { IsReadOnly: false })
            {
                feature.MaxRequestBodySize = maximumBytes;
            }

            if (request.ContentLength > maximumBytes)
            {
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            }

            using var buffer = new MemoryStream();
            byte[] chunk = new byte[81920];
            int read;
            while ((read = await request.Body.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > maximumBytes)
                {
                    return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                }
                await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
            }

            try
            {
                BackupSnapshot? snapshot = await repository.CreateAsync(id, buffer.ToArray(), cancellationToken);
                return snapshot is null ? Results.Conflict("Snapshot ID already has different content.") : Results.Ok(snapshot);
            }
            catch (InvalidDataException exception)
            {
                return Results.BadRequest(exception.Message);
            }
        });
    }
}
