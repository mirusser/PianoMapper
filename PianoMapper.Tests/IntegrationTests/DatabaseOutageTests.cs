using System.Net;
using System.Net.Sockets;

namespace PianoMapper.Tests.IntegrationTests;

/// <summary>
/// The server with its database down still boots and serves everything that needs no database. What the AI import does
/// without its database is covered with the import itself.
/// </summary>
[Trait("Category", "Integration")]
public sealed class DatabaseOutageTests : IAsyncLifetime
{
    private const string Password = "outage-test-secret-password";

    private readonly int port = GetFreePort();
    private PianoMapperServerFactory factory = null!;
    private HttpClient client = null!;

    public Task InitializeAsync()
    {
        factory = new PianoMapperServerFactory(
            $"Host=127.0.0.1;Port={port};Database=pianomapper;Username=pianomapper;Password={Password};Timeout=3");
        client = factory.CreateClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        client.Dispose();
        await factory.DisposeAsync();
    }

    [Fact]
    public async Task Host_DatabaseUnreachable_StillStartsAndServesRoutesThatNeedNoDatabase()
    {
        // The score-image route answers its own validation error before touching Audiveris or the database.
        using HttpResponseMessage response = await client.PostAsync(
            "/api/score-images/convert",
            new ByteArrayContent([1, 2, 3]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Host_DatabaseUnreachable_StillServesTheApp()
    {
        using HttpResponseMessage response = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("_framework/blazor.webassembly.js", await response.Content.ReadAsStringAsync());
    }

    private static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
        finally
        {
            listener.Stop();
        }
    }
}
