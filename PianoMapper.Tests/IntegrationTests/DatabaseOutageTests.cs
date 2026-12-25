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

    // A browser's developer tools ask for the map that the script names, and log an error when it is missing.
    [Fact]
    public async Task Host_BlazorScript_IsServedWithTheSourceMapItNames()
    {
        string script = await client.GetStringAsync("/_framework/blazor.webassembly.js");
        string map = script[(script.LastIndexOf("sourceMappingURL=", StringComparison.Ordinal) + "sourceMappingURL=".Length)..].Trim();

        using HttpResponseMessage response = await client.GetAsync($"/_framework/{map}");

        Assert.Equal("blazor.webassembly.js.map", map);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("{\"version\":3", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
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
