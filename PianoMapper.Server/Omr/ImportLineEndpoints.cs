using System.Security.Cryptography;
using System.Text;
using PianoMapper.Scores;

namespace PianoMapper.Server.Omr;

/// <summary>How a conversion request joins the <see cref="ImportLine"/>, and what its page can do while it waits.</summary>
internal static class ImportLineEndpoints
{
    internal static void MapImportLineEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(ScoreImageApi.ImportLineRoute + "/{ticket:guid}",
            (Guid ticket, ImportLine line) => Results.Ok(new ImportLinePosition(line.CountAhead(ticket))));
        endpoints.MapPost(ScoreImageApi.ImportLineRoute + "/{ticket:guid}/leave", (Guid ticket, ImportLine line) =>
        {
            line.Leave(ticket);
            return Results.NoContent();
        });
    }

    /// <summary>
    /// False for a request that went around the proxy, where it could name any <see cref="ScoreImageApi.VisitorAddressHeader"/>
    /// and no firewall counts it.
    /// </summary>
    internal static bool MayCall(this ScoreImportOptions options, HttpRequest request) =>
        options.ProxySecret is null || CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(options.ProxySecret),
            Encoding.UTF8.GetBytes(request.Headers[ScoreImageApi.ProxySecretHeader].ToString()));

    /// <inheritdoc cref="ImportLine.Enter(ImportVisitor, bool, Action)"/>
    internal static ImportPlace Enter(this ImportLine line, HttpContext context)
    {
        var options = context.RequestServices.GetRequiredService<ScoreImportOptions>();
        return line.Enter(
            ImportVisitor.Read(context, isProxied: options.ProxySecret is not null), ScoreUpload.IsPdf(context.Request), context.Abort);
    }

    /// <summary>
    /// Says why the import may not join. It first reads the file to its end, because a browser that is still sending one
    /// reports a broken connection instead of the answer.
    /// </summary>
    internal static async Task<IResult> RefuseAsync(HttpRequest request, ImportRefusedException exception)
    {
        await request.Body.CopyToAsync(Stream.Null, request.HttpContext.RequestAborted);
        return Results.Text(exception.Message, statusCode: StatusCodes.Status429TooManyRequests);
    }
}
