using System.Net;
using System.Security.Cryptography;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using PianoMapper.Music;
using PianoMapper.Scores;
using PianoMapper.Server.Persistence;
using PianoMapper.Web.Scores;

namespace PianoMapper.Tests.IntegrationTests;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class SavedScoreEndpointsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private PianoMapperServerFactory factory = null!;
    private HttpClient client = null!;

    public async Task InitializeAsync()
    {
        factory = new PianoMapperServerFactory(await postgres.CreateDatabaseAsync());
        client = factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        client.Dispose();
        await factory.DisposeAsync();
    }

    [Fact]
    public async Task SavedScores_ThroughTheRealClient_CreateFindListUpdateAndDelete()
    {
        var scores = new SavedScoreClient(client);

        SavedScoreDetails created = await scores.CreateAsync(SavedScoreSamples.Create("Prelude", 2));
        SavedScoreDetails found = await scores.FindAsync(created.Id);
        SavedScorePage listed = await scores.ListAsync(1, "prel");
        SavedScoreDetails updated = await scores.UpdateAsync(created.Id, SavedScoreSamples.Create("Prelude in C", 3));
        await scores.DeleteAsync(created.Id);

        Assert.Equal("Prelude", found.Score.Title);
        Assert.Equal(2, found.Score.Measures.Count);
        Assert.Equal(created.Id, Assert.Single(listed.Scores).Id);
        Assert.Equal("Prelude in C", updated.Score.Title);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(SavedScoreApiRoutes.ById(created.Id))).StatusCode);
    }

    [Fact]
    public async Task PostScore_BlankTitle_Returns400AsAProblem()
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            SavedScoreApiRoutes.Collection,
            SavedScoreSamples.Create("   "));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal(400, problem?.Status);
    }

    [Fact]
    public async Task PutScore_BlankTitle_Returns400AndLeavesTheScoreAlone()
    {
        var scores = new SavedScoreClient(client);
        SavedScoreDetails created = await scores.CreateAsync(SavedScoreSamples.Create("Original"));

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            SavedScoreApiRoutes.ById(created.Id),
            SavedScoreSamples.Create(""));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Original", (await scores.FindAsync(created.Id)).Score.Title);
    }

    [Fact]
    public async Task GetScore_UnknownId_Returns404()
    {
        using HttpResponseMessage response = await client.GetAsync(SavedScoreApiRoutes.ById(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetScores_InvalidPage_Returns400()
    {
        using HttpResponseMessage response = await client.GetAsync(SavedScoreApiRoutes.List(0, 10, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task GetSource_SavedPair_ReturnsExactFilesAndOldScoresReturnNotFound()
    {
        byte[] original = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory,
            "Fixtures", "ai-score-import", "clean-audiveris.mxl"));
        byte[] improved = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory,
            "Fixtures", "ai-score-import", "dense-audiveris.mxl"));
        var repository = factory.Services.GetRequiredService<ScoreArtifactRepository>();
        var pair = await repository.CreateImportPairAsync(Guid.NewGuid(), SHA256.HashData([1]), SavedScoreSamples.Create("Example"),
            original, SavedScoreSamples.Create("Example - AI-improved"), improved, "Summary", [], CancellationToken.None);
        var old = await new SavedScoreClient(client).CreateAsync(SavedScoreSamples.Create("Old"));

        using var first = await client.GetAsync(SavedScoreApiRoutes.Source(pair.OriginalId));
        using var second = await client.GetAsync(SavedScoreApiRoutes.Source(pair.ImprovedId!.Value));
        using var missing = await client.GetAsync(SavedScoreApiRoutes.Source(old.Id));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(ScoreImageApi.CompressedMusicXmlMediaType, first.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Example.mxl", first.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.Equal("Example - AI-improved.mxl", second.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.Equal(original, await first.Content.ReadAsByteArrayAsync());
        Assert.Equal(improved, await second.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task GetExport_SavedScore_ReturnsItsMusicXmlNamedAfterItsTitle()
    {
        Score score = SavedScoreSamples.Create("Prelude", 3);
        SavedScoreDetails created = await new SavedScoreClient(client).CreateAsync(score);

        using HttpResponseMessage response = await client.GetAsync(SavedScoreApiRoutes.Export(created.Id));
        await using Stream content = await response.Content.ReadAsStreamAsync();
        Score exported = new MusicXmlScoreReader().Read(content, "Prelude.mxl");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(ScoreImageApi.CompressedMusicXmlMediaType, response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Prelude.mxl", response.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.Equal(
            score.Measures.SelectMany(measure => measure.Notes).Select(note => note.Pitch),
            exported.Measures.SelectMany(measure => measure.Notes).Select(note => note.Pitch));
        Assert.Equal(score.Tempo, exported.Tempo);
    }

    [Fact]
    public async Task GetExport_UnknownId_Returns404()
    {
        using HttpResponseMessage response = await client.GetAsync(SavedScoreApiRoutes.Export(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PutTitle_SavedScore_RenamesItAndKeepsItsMusicAndSaveTime()
    {
        var scores = new SavedScoreClient(client);
        SavedScoreDetails created = await scores.CreateAsync(SavedScoreSamples.Create("Prelude", 2));

        await scores.RenameAsync(created.Id, "Prelude in C");
        SavedScoreDetails found = await scores.FindAsync(created.Id);
        SavedScoreSummary listed = Assert.Single((await scores.ListAsync(1, null)).Scores);

        Assert.Equal("Prelude in C", found.Score.Title);
        Assert.Equal(2, found.Score.Measures.Count);
        Assert.Equal("Prelude in C", listed.Title);
        Assert.Equal(created.UpdatedAt, found.UpdatedAt);
    }

    [Fact]
    public async Task PutTitle_BlankTitle_Returns400AndKeepsTheTitle()
    {
        var scores = new SavedScoreClient(client);
        SavedScoreDetails created = await scores.CreateAsync(SavedScoreSamples.Create("Original"));

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            SavedScoreApiRoutes.Title(created.Id),
            new SavedScoreTitle("  "));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Original", (await scores.FindAsync(created.Id)).Score.Title);
    }

    [Fact]
    public async Task PutTitle_UnknownId_Returns404()
    {
        using HttpResponseMessage response = await client.PutAsJsonAsync(
            SavedScoreApiRoutes.Title(Guid.NewGuid()),
            new SavedScoreTitle("Anything"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetSource_RenamedScore_DownloadsUnderItsNewTitle()
    {
        byte[] file = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory,
            "Fixtures", "ai-score-import", "clean-audiveris.mxl"));
        var repository = factory.Services.GetRequiredService<ScoreArtifactRepository>();
        var pair = await repository.CreateImportPairAsync(Guid.NewGuid(), SHA256.HashData([1]), SavedScoreSamples.Create("Example"),
            file, SavedScoreSamples.Create("Example - AI-improved"), file, "Summary", [], CancellationToken.None);

        await new SavedScoreClient(client).RenameAsync(pair.OriginalId, "Minuet");
        using var response = await client.GetAsync(SavedScoreApiRoutes.Source(pair.OriginalId));

        Assert.Equal("Minuet.mxl", response.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.Equal(file, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task GetSource_LongOrUnsafeTitle_ProducesSafeDistinctDownloadNames()
    {
        string title = new string('x', 210) + "/bad\nname";
        byte[] file = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory,
            "Fixtures", "ai-score-import", "clean-audiveris.mxl"));
        var repository = factory.Services.GetRequiredService<ScoreArtifactRepository>();
        var pair = await repository.CreateImportPairAsync(Guid.NewGuid(), SHA256.HashData([1]), SavedScoreSamples.Create(title),
            file, SavedScoreSamples.Create(title + " - AI-improved"), file, "Summary", [], CancellationToken.None);

        using var original = await client.GetAsync(SavedScoreApiRoutes.Source(pair.OriginalId));
        using var improved = await client.GetAsync(SavedScoreApiRoutes.Source(pair.ImprovedId!.Value));
        string originalName = original.Content.Headers.ContentDisposition!.FileNameStar!;
        string improvedName = improved.Content.Headers.ContentDisposition!.FileNameStar!;

        Assert.True(originalName.Length <= 204);
        Assert.True(improvedName.Length <= 204);
        Assert.DoesNotContain('/', originalName);
        Assert.DoesNotContain('\n', originalName);
        Assert.EndsWith(" - AI-improved.mxl", improvedName, StringComparison.Ordinal);
        Assert.NotEqual(originalName, improvedName);
    }
}
