using System.Net;
using PianoMapper.Scores;

namespace PianoMapper.Tests.IntegrationTests;

/// <summary>
/// The server behind CloudFront, which ends HTTPS and calls the server by another name. The routes for the OpenRouter key
/// must still see the address and the scheme the browser used. The settings are those of deploy/aws/server/Dockerfile.
/// </summary>
public sealed class ForwardedHeadersTests
{
    private const string UnreachableDatabase =
        "Host=127.0.0.1;Port=1;Database=pianomapper;Username=pianomapper;Password=unused;Timeout=1";

    [Theory]
    [InlineData(true, "https", HttpStatusCode.NoContent)]
    [InlineData(true, "http", HttpStatusCode.Forbidden)]
    // `make` has no proxy in front of it, so it must not believe these headers.
    [InlineData(false, "https", HttpStatusCode.Forbidden)]
    public async Task RestoreAiKey_ThroughCloudFront_NeedsHttpsInTheBrowser(bool isBehindProxy, string browserScheme, HttpStatusCode expected)
    {
        await using var factory = new PianoMapperServerFactory(UnreachableDatabase);
        await using var server = factory.WithWebHostBuilder(builder =>
        {
            if (isBehindProxy)
            {
                builder.UseSetting("FORWARDEDHEADERS_ENABLED", "true");
                builder.UseSetting("ForwardedHeaders:ForwardedHeaders", "XForwardedHost, XForwardedProto");
                builder.UseSetting("ForwardedHeaders:ForwardedProtoHeaderName", "CloudFront-Forwarded-Proto");
            }
        });
        using var client = server.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/" + ScoreImageApi.RestoreAiKeyRoute);
        request.Headers.Add(ScoreImageApi.AiKeyHeader, ScoreImageApi.RestoreAiKeyHeaderValue);
        request.Headers.Add("CloudFront-Forwarded-Proto", browserScheme);
        request.Headers.Add("X-Forwarded-Host", "piano.example.com");
        request.Headers.Add("Origin", $"{browserScheme}://piano.example.com");

        using var response = await client.SendAsync(request);

        Assert.Equal(expected, response.StatusCode);
    }
}
