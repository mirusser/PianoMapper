using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using PianoMapper.Scores;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Recovery;
using PianoMapper.Server.Persistence;
using PianoMapper.Web.Scores;

namespace PianoMapper.Tests.IntegrationTests;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class RecoveryEndpointsTests(PostgresFixture postgres)
{
    private const string Token = "disposable-owner-token";
    private const string LegacyRoute = "/api/recovery/legacy";
    private const string SnapshotRoute = "/api/recovery/snapshots";

    [Fact]
    public async Task LegacyExport_RequiresOwnerAndIncludesEverySessionWithoutMutatingScores()
    {
        await using var baseFactory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        using var disabled = baseFactory.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await disabled.GetAsync(LegacyRoute)).StatusCode);

        await using var factory = baseFactory.WithWebHostBuilder(builder => builder.UseSetting("Recovery:AccessToken", Token));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(LegacyRoute)).StatusCode);

        var scores = new SavedScoreClient(client);
        var saved = await scores.CreateAsync(SavedScoreSamples.Create("Earlier score"));
        await scores.RenameAsync(saved.Id, "Renamed score");
        for (int index = 0; index < 12; index++)
        {
            await scores.CreateAsync(SavedScoreSamples.Create("Duplicate title"));
        }

        byte[] sourceFile = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", "clean-audiveris.mxl"));
        var artifacts = factory.Services.GetRequiredService<ScoreArtifactRepository>();
        Guid importId = Guid.NewGuid();
        var pair = await artifacts.CreateImportPairAsync(importId, SHA256.HashData([1]), SavedScoreSamples.Create("Original"),
            sourceFile, SavedScoreSamples.Create("Improved"), sourceFile, "review", [], CancellationToken.None);
        await scores.UpdateAsync(pair.OriginalId, SavedScoreSamples.Create("Edited original", 2));
        await scores.DeleteAsync(pair.ImprovedId!.Value);
        var sessions = Enumerable.Range(0, 125).Select(index =>
            new SightReadingSessionSummary(SightReadingSessionSummary.CurrentSchemaVersion, Guid.NewGuid(),
                DateTimeOffset.UnixEpoch.AddMinutes(index), "FiveNote", Staff.Treble,
                NoteReadingMode.PitchAndOrder, 8, TimeSpan.FromSeconds(20), 6, 2, [])).ToArray();
        using var response = await client.PostAsync(ProgressApiRoutes.Sessions,
            new StringContent(SightReadingSessionSerializer.SerializeAll(sessions), System.Text.Encoding.UTF8, "application/json"));
        response.EnsureSuccessStatusCode();

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        byte[] archive = await client.GetByteArrayAsync(LegacyRoute);
        BackupManifest manifest = BackupArchive.Validate(archive);
        Assert.Equal(14, manifest.Scores.Count);
        Assert.Equal("Renamed score", Assert.Single(manifest.Scores, score => score.Id == saved.Id).Title);
        Assert.Equal("Edited original", Assert.Single(manifest.Scores, score => score.Id == pair.OriginalId).Title);
        Assert.Equal(pair.ImprovedId, Assert.Single(manifest.Imports).ImprovedId);
        Assert.Equal(pair.OriginalId, Assert.Single(manifest.Sources).Id);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(sourceFile)), manifest.Sources[0].Sha256);
        Assert.Equal(125, manifest.Sessions.Count);
        Assert.Equal("Renamed score", (await scores.FindAsync(saved.Id)).Score.Title);
        Task<byte[]> exporting = client.GetByteArrayAsync(LegacyRoute);
        Task renaming = scores.RenameAsync(saved.Id, "Concurrent rename");
        await Task.WhenAll(exporting, renaming);
        var concurrent = BackupArchive.Validate(await exporting);
        Assert.Contains(Assert.Single(concurrent.Scores, score => score.Id == saved.Id).Title,
            new[] { "Renamed score", "Concurrent rename" });
        Assert.Equal(14, concurrent.Scores.Count);
        Assert.Equal(125, concurrent.Sessions.Count);

    }

    [Fact]
    public async Task Snapshots_SameIdAndBytesAreIdempotentDifferentBytesConflict()
    {
        await using var baseFactory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        await using var factory = baseFactory.WithWebHostBuilder(builder => builder.UseSetting("Recovery:AccessToken", Token));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        byte[] bytes = BackupArchive.Write(new(1, [], [], [], new Dictionary<string, string>(), []),
            new Dictionary<Guid, byte[]>());
        string route = SnapshotRoute + "/" + Guid.NewGuid();

        var attempts = await Task.WhenAll(client.PutAsync(route, new ByteArrayContent(bytes)), client.PutAsync(route, new ByteArrayContent(bytes)));
        Assert.All(attempts, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Single((await client.GetFromJsonAsync<BackupSnapshot[]>(SnapshotRoute))!);
        Assert.Equal(bytes, await client.GetByteArrayAsync(route));

        byte[] different = BackupArchive.Write(new(1, [], [], [], new Dictionary<string, string> { ["sound"] = "synth" }, []),
            new Dictionary<Guid, byte[]>());
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsync(route, new ByteArrayContent(different))).StatusCode);
        Assert.Equal(bytes, await client.GetByteArrayAsync(route));
    }
    [Fact]
    public async Task Snapshot_ArchiveLargerThanImageLimit_UsesSeparateConfiguredLimit()
    {
        await using var baseFactory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        await using var factory = baseFactory.WithWebHostBuilder(builder => builder.UseSetting("Recovery:AccessToken", Token));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        var scores = new List<BackupScore>();
        var sources = new Dictionary<Guid, byte[]>();
        for (int index = 0; index < 2; index++)
        {
            Guid id = Guid.NewGuid();
            var score = SavedScoreSamples.Create("Large source");
            scores.Add(new(id, score.Title, score.Measures.Count, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch,
                ScoreDocumentSerializer.CurrentVersion, ScoreDocumentSerializer.Serialize(score), 1, true));
            sources.Add(id, new byte[6 * 1024 * 1024]);
        }

        byte[] payload = BackupArchive.Write(new(1, scores, [], [], new Dictionary<string, string>(),
            sources.Select(pair => new BackupSource(pair.Key, pair.Value.Length, Convert.ToHexStringLower(SHA256.HashData(pair.Value)))).ToArray()), sources);
        Assert.True(payload.Length > ScoreImageApi.MaximumImageBytes);
        string route = SnapshotRoute + "/" + Guid.NewGuid();
        using var response = await client.PutAsync(route, new ByteArrayContent(payload));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(payload, await client.GetByteArrayAsync(route));

        await using var limitedFactory = baseFactory.WithWebHostBuilder(builder => builder
            .UseSetting("Recovery:AccessToken", Token).UseSetting("Recovery:MaximumBytes", "10485760"));
        using var limited = limitedFactory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        limited.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await limited.PutAsync(route, new ByteArrayContent(payload))).StatusCode);
        Assert.Equal(payload, await limited.GetByteArrayAsync(route));
    }
}
