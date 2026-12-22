using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using PianoMapper.Scores;

namespace PianoMapper.Tests.IntegrationTests;

public sealed partial class AiScoreImageEndpointsTests
{
    private const string RestoreRoute = ScoreImageApi.AiKeyRoute + "/restore";
    private const string ForgetRoute = ScoreImageApi.AiKeyRoute + "/forget";

    [Fact]
    public async Task Remember_Restart_RestoresCreditAndImportsUntilForgotten()
    {
        using var ring = new TestKeyDirectory();
        string connectionString = await postgres.CreateDatabaseAsync();
        string cookie;
        string handle;
        await using (var factory = new PianoMapperServerFactory(connectionString, ring.Path))
        using (var host = CreateHost(factory, new FixtureConverter(), new FakeModel("changed")))
        using (var client = CreateClient(host))
        {
            using var saved = await client.PostAsJsonAsync(ScoreImageApi.AiKeyRoute, new { key = Key, remember = true });
            saved.EnsureSuccessStatusCode();
            string header = Assert.Single(saved.Headers.GetValues("Set-Cookie"));
            Assert.Contains("max-age=31536000", header, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("httponly", header, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("secure", header, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("samesite=strict", header, StringComparison.OrdinalIgnoreCase);
            Assert.StartsWith("__Host-", header);
            Assert.DoesNotContain(Key, header);
            cookie = header.Split(';')[0];
            string value = cookie.Split('=')[1];
            string body = await saved.Content.ReadAsStringAsync();
            Assert.DoesNotContain(Key, body);
            Assert.DoesNotContain(value, body);
            handle = (await saved.Content.ReadFromJsonAsync<ScoreImageAiKey>())!.SealedKey;
            await using var command = (await DataSourceAsync(host)).CreateCommand("SELECT row_to_json(k)::text FROM remembered_openrouter_keys k");
            string stored = Assert.IsType<string>(await command.ExecuteScalarAsync());
            Assert.DoesNotContain(Key, stored);
            Assert.DoesNotContain(value, stored);
            AssertNoContentLogged(factory, "secret");
            AssertNoContentLogged(factory, value);
        }

        var model = new FakeModel("changed") { LimitRemaining = 2.75m };
        await using var restarted = new PianoMapperServerFactory(connectionString, ring.Path);
        using var second = CreateHost(restarted, new FixtureConverter(), model);
        using var browser = CreateClient(second);
        using var absent = await KeyActionAsync(browser, RestoreRoute);
        Assert.Equal(HttpStatusCode.NoContent, absent.StatusCode);
        Assert.Empty(model.KeyChecks);
        using var restored = await KeyActionAsync(browser, RestoreRoute, cookie);
        Assert.Equal("no-store", restored.Headers.CacheControl?.ToString());
        var key = await restored.Content.ReadFromJsonAsync<ScoreImageAiKey>();
        Assert.Equal(handle, key!.SealedKey);
        Assert.Equal(2.75m, key.LimitRemaining);
        Assert.DoesNotContain(Key, await restored.Content.ReadAsStringAsync());
        using var import = await ImportRememberedAsync(browser, cookie, handle);
        Assert.Equal(HttpStatusCode.OK, import.StatusCode);
        Assert.Equal([Key], model.ReviewKeys);

        using var forget = await KeyActionAsync(browser, ForgetRoute, cookie, handle);
        Assert.Equal(HttpStatusCode.NoContent, forget.StatusCode);
        Assert.Contains("expires=", Assert.Single(forget.Headers.GetValues("Set-Cookie")), StringComparison.OrdinalIgnoreCase);
        await using var count = (await DataSourceAsync(second)).CreateCommand("SELECT COUNT(*) FROM remembered_openrouter_keys");
        Assert.Equal(0L, await count.ExecuteScalarAsync());
        using var replay = await ImportRememberedAsync(browser, cookie, handle);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Single(model.ReviewKeys);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Replace_ValidatedKey_RevokesThePreviousBrowserCredential(bool remember)
    {
        using var ring = new TestKeyDirectory();
        var model = new FakeModel("changed");
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync(), ring.Path);
        using var host = CreateHost(factory, new FixtureConverter(), model);
        using var client = CreateClient(host);
        var (cookie, handle) = await RememberAsync(client);
        using var replacement = await client.PostAsJsonAsync(ScoreImageApi.AiKeyRoute, new { key = Key + "2", remember });
        replacement.EnsureSuccessStatusCode();
        using var other = CreateClient(host);
        using var replay = await ImportRememberedAsync(other, cookie, handle);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        using var stale = await KeyActionAsync(client, ForgetRoute, handle: handle);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var restore = await KeyActionAsync(client, RestoreRoute);
        Assert.Equal(remember ? HttpStatusCode.OK : HttpStatusCode.NoContent, restore.StatusCode);
        Assert.Empty(model.ReviewKeys);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Remember_IdleAndAbsoluteExpiry_OnlyAnImportExtendsAccess(bool active)
    {
        using var ring = new TestKeyDirectory();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var model = new FakeModel("changed");
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync(), ring.Path);
        using var host = CreateHost(factory, new FixtureConverter(), model,
            configure: services => services.AddSingleton<TimeProvider>(clock));
        using var browser = CreateClient(host);
        var (_, handle) = await RememberAsync(browser);
        for (int i = 0; i < (active ? 5 : 1); i++)
        {
            clock.Advance(TimeSpan.FromDays(72));
            using var restored = await KeyActionAsync(browser, RestoreRoute);
            Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
            if (active)
            {
                using var import = await ImportRememberedAsync(browser, null, handle);
                Assert.Equal(HttpStatusCode.OK, import.StatusCode);
            }
        }

        clock.Advance(TimeSpan.FromDays(active ? 5 : 18));
        int checks = model.KeyChecks.Count;
        using var expired = await ImportRememberedAsync(browser, null, handle);
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
        using var missing = await KeyActionAsync(browser, RestoreRoute);
        Assert.Equal(HttpStatusCode.NoContent, missing.StatusCode);
        Assert.Equal(checks, model.KeyChecks.Count);
    }

    [Fact]
    public async Task Remember_StorageOffline_FailsWithoutIssuingCookieOrBlockingTemporaryUse()
    {
        using var ring = new TestKeyDirectory();
        await using var factory = new PianoMapperServerFactory("Host=127.0.0.1;Port=1;Database=unused;Timeout=1", ring.Path);
        using var host = CreateHost(factory, new FixtureConverter(), new FakeModel("changed"));
        using var browser = CreateClient(host);
        using var failure = await browser.PostAsJsonAsync(ScoreImageApi.AiKeyRoute, new { key = Key, remember = true });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failure.StatusCode);
        Assert.False(failure.Headers.Contains("Set-Cookie"));
        using var temporary = await browser.PostAsJsonAsync(ScoreImageApi.AiKeyRoute, new { key = Key });
        temporary.EnsureSuccessStatusCode();
        Assert.DoesNotContain("max-age", Assert.Single(temporary.Headers.GetValues("Set-Cookie")), StringComparison.OrdinalIgnoreCase);
        using var restore = await KeyActionAsync(browser, RestoreRoute);
        Assert.Equal(HttpStatusCode.NoContent, restore.StatusCode);
    }

    [Theory]
    [InlineData(RestoreRoute)]
    [InlineData(ForgetRoute)]
    public async Task KeyAction_InsecureCrossOriginOrMissingHeader_RefusedBeforeStorage(string route)
    {
        await using var factory = new PianoMapperServerFactory("Host=127.0.0.1;Port=1;Database=unused;Timeout=1");
        using var client = CreateClient(factory);
        using var insecure = await KeyActionAsync(client, "http://localhost/" + route);
        Assert.Equal(HttpStatusCode.Forbidden, insecure.StatusCode);
        using var missing = await client.PostAsync(route, null);
        Assert.Equal(HttpStatusCode.Forbidden, missing.StatusCode);
        client.DefaultRequestHeaders.Add("Origin", "https://other.example");
        using var crossOrigin = await KeyActionAsync(client, route);
        Assert.Equal(HttpStatusCode.Forbidden, crossOrigin.StatusCode);
    }

    [Fact]
    public async Task Remember_ReviewDisabled_CanStillForgetWithoutContactingOpenRouter()
    {
        using var ring = new TestKeyDirectory();
        var model = new FakeModel("changed");
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync(), ring.Path);
        using var host = CreateHost(factory, new FixtureConverter(), model);
        using var client = CreateClient(host);
        var (cookie, handle) = await RememberAsync(client);

        using var disabled = CreateHost(factory, new FixtureConverter(), model, Options(isEnabled: false));
        using var browser = CreateClient(disabled);
        using var restored = await KeyActionAsync(browser, RestoreRoute, cookie);
        Assert.True((await restored.Content.ReadFromJsonAsync<ScoreImageAiKey>())!.CreditUnavailable);
        using var removed = await KeyActionAsync(browser, ForgetRoute, cookie, handle);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        using var replay = await ImportRememberedAsync(client, null, handle);
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Equal([Key], model.KeyChecks);
    }

    [Fact]
    public async Task Remember_CorruptCiphertext_NeverReachesOpenRouterAndCanBeDeleted()
    {
        using var ring = new TestKeyDirectory();
        var model = new FakeModel("changed");
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync(), ring.Path);
        using var host = CreateHost(factory, new FixtureConverter(), model);
        using var client = CreateClient(host);
        var (_, handle) = await RememberAsync(client);
        await using var command = (await DataSourceAsync(host)).CreateCommand(
            "UPDATE remembered_openrouter_keys SET protected_key = 'damaged';");
        await command.ExecuteNonQueryAsync();

        using var import = await ImportRememberedAsync(client, null, handle);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, import.StatusCode);
        AssertRefusal(import, ScoreImageAiRefusal.StorageUnavailable);
        // A reload must still let the user delete the damaged row without submitting the key again.
        using var restored = await KeyActionAsync(client, RestoreRoute);
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        var reference = await restored.Content.ReadFromJsonAsync<ScoreImageAiKey>();
        Assert.True(reference!.CreditUnavailable);
        Assert.Equal(handle, reference.SealedKey);
        Assert.Equal([Key], model.KeyChecks);
        using var removed = await KeyActionAsync(client, ForgetRoute, handle: reference.SealedKey);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
    }

    [Fact]
    public async Task Remember_WrongBrowserOrRejectedReplacement_PreservesOnlyOriginalAccess()
    {
        using var ring = new TestKeyDirectory();
        var model = new FakeModel("changed");
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync(), ring.Path);
        using var host = CreateHost(factory, new FixtureConverter(), model);
        using var client = CreateClient(host);
        using var other = CreateClient(host);
        var (_, handle) = await RememberAsync(client);
        var (_, otherHandle) = await RememberAsync(other);
        using var mixed = await ImportRememberedAsync(client, null, otherHandle);
        Assert.Equal(HttpStatusCode.Unauthorized, mixed.StatusCode);
        using var forged = await KeyActionAsync(other, ForgetRoute, handle: handle);
        Assert.Equal(HttpStatusCode.Conflict, forged.StatusCode);
        model.KeyStatus = HttpStatusCode.Unauthorized;
        using var rejected = await client.PostAsJsonAsync(ScoreImageApi.AiKeyRoute, new { key = Key + "2", remember = true });
        Assert.Equal(HttpStatusCode.Unauthorized, rejected.StatusCode);
        Assert.False(rejected.Headers.Contains("Set-Cookie"));
        model.KeyStatus = HttpStatusCode.OK;
        using var restored = await KeyActionAsync(client, RestoreRoute);
        Assert.Equal(handle, (await restored.Content.ReadFromJsonAsync<ScoreImageAiKey>())!.SealedKey);
        Assert.Equal([Key, Key, Key + "2", Key], model.KeyChecks);
    }

    [Fact]
    public async Task Remember_UnavailableKeyDirectory_FailsClosedAndRetriesAfterRepair()
    {
        using var ring = new TestKeyDirectory();
        await File.WriteAllTextAsync(ring.Path, "unavailable");
        await using var factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync(), ring.Path);
        using var host = CreateHost(factory, new FixtureConverter(), new FakeModel("changed"));
        using var browser = CreateClient(host);
        using var unavailable = await browser.PostAsJsonAsync(ScoreImageApi.AiKeyRoute, new { key = Key, remember = true });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
        Assert.False(unavailable.Headers.Contains("Set-Cookie"));
        File.Delete(ring.Path);

        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(ring.Path);
            File.SetUnixFileMode(ring.Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead);
            using var exposed = await browser.PostAsJsonAsync(ScoreImageApi.AiKeyRoute, new { key = Key, remember = true });
            Assert.Equal(HttpStatusCode.ServiceUnavailable, exposed.StatusCode);
            Assert.Empty(Directory.GetFiles(ring.Path));
            Directory.Delete(ring.Path);
        }

        await RememberAsync(browser);
        Assert.NotEmpty(Directory.GetFiles(ring.Path));
    }

    private static async Task<(string Cookie, string Handle)> RememberAsync(HttpClient client)
    {
        using var saved = await client.PostAsJsonAsync(ScoreImageApi.AiKeyRoute, new { key = Key, remember = true });
        saved.EnsureSuccessStatusCode();
        string header = Assert.Single(saved.Headers.GetValues("Set-Cookie"));
        return (header.Split(';')[0], (await saved.Content.ReadFromJsonAsync<ScoreImageAiKey>())!.SealedKey);
    }

    private static async Task<HttpResponseMessage> KeyActionAsync(HttpClient client, string path,
        string? cookie = null, string handle = "restore")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add(ScoreImageApi.AiKeyHeader, handle);
        if (cookie is not null) request.Headers.Add("Cookie", cookie);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> ImportRememberedAsync(HttpClient client, string? cookie, string handle)
    {
        using var request = CreateRequest(Guid.NewGuid(), Upload);
        request.Headers.Remove("Cookie");
        if (cookie is not null) request.Headers.Add("Cookie", cookie);
        request.Headers.Remove(ScoreImageApi.AiKeyHeader);
        request.Headers.Add(ScoreImageApi.AiKeyHeader, handle);
        return await client.SendAsync(request);
    }

    private sealed class TestKeyDirectory : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("piano-key-tests-");
        internal string Path => System.IO.Path.Combine(directory.FullName, "keys");
        public void Dispose() => directory.Delete(recursive: true);
    }
}
