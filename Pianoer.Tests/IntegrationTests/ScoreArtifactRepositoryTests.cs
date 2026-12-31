using System.Security.Cryptography;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Pianoer.Scores;
using Pianoer.Server.Persistence;

namespace Pianoer.Tests.IntegrationTests;

[Collection(PostgresCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ScoreArtifactRepositoryTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly byte[] RequestHash = SHA256.HashData([1, 2, 3]);

    private PostgresDatabase database = null!;
    private ScoreArtifactRepository artifacts = null!;

    public async Task InitializeAsync()
    {
        string connectionString = await postgres.CreateDatabaseAsync();
        database = new PostgresDatabase(connectionString, NullLogger<PostgresDatabase>.Instance);
        artifacts = new ScoreArtifactRepository(database);
    }

    public async Task DisposeAsync() => await database.DisposeAsync();

    [Fact]
    public async Task CreateImportPairAsync_RetryWithSameImport_RoundTripsBothArtifactsOnce()
    {
        Guid importId = Guid.NewGuid();
        byte[] original = Artifact("clean-audiveris.mxl");
        byte[] improved = Artifact("dense-audiveris.mxl");

        var pair = await CreatePairAsync(importId, original, improved);
        var repeated = await CreatePairAsync(importId, original, improved);

        Assert.Equivalent(pair, repeated, strict: true);
        Assert.Equal(ScoreImageAiStatus.Improved, pair.Status);
        Assert.NotNull(pair.ImprovedId);
        Assert.NotEqual(pair.OriginalId, pair.ImprovedId);
        Assert.Equal(original, (await artifacts.FindAsync(pair.OriginalId, CancellationToken.None))?.Content);
        Assert.Equal(improved, (await artifacts.FindAsync(pair.ImprovedId.Value, CancellationToken.None))?.Content);
        Assert.Equal("Example", await FindTitleAsync(pair.OriginalId));
        Assert.Equal("Example - AI-improved", await FindTitleAsync(pair.ImprovedId.Value));
        Assert.Equal(2, (await ListTitlesAsync()).Count);
        Assert.Equal(1, await CountImportsAsync());
    }

    [Fact]
    public async Task CreateImportPairAsync_SecondArtifactInsertFails_RollsBackBothScoresAndTheImport()
    {
        NpgsqlDataSource source = await database.GetDataSourceAsync(CancellationToken.None);
        await using var command = source.CreateCommand("""
            CREATE FUNCTION reject_improved_artifact() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF (SELECT title FROM scores WHERE id = NEW.score_id) LIKE '%AI-improved' THEN
                    RAISE EXCEPTION 'test failure';
                END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER reject_improved BEFORE INSERT ON score_artifacts
            FOR EACH ROW EXECUTE FUNCTION reject_improved_artifact();
            """);
        await command.ExecuteNonQueryAsync();

        await Assert.ThrowsAsync<PostgresException>(() =>
            CreatePairAsync(Guid.NewGuid(), Artifact("clean-audiveris.mxl"), Artifact("dense-audiveris.mxl")));

        Assert.Empty(await ListTitlesAsync());
        Assert.Equal(0, await CountImportsAsync());
    }

    [Fact]
    public async Task CreateImportPairAsync_RetryAfterOneVersionWasDeleted_DoesNotRecreateItOrDeleteTheOther()
    {
        Guid importId = Guid.NewGuid();
        byte[] originalFile = Artifact("clean-audiveris.mxl");
        byte[] improvedFile = Artifact("dense-audiveris.mxl");
        var pair = await CreatePairAsync(importId, originalFile, improvedFile);

        Assert.True(await SavedScoreRows.DeleteAsync(await database.GetDataSourceAsync(CancellationToken.None), pair.OriginalId));
        var retry = await CreatePairAsync(importId, originalFile, improvedFile);

        Assert.Equivalent(pair, retry, strict: true);
        Assert.Null(await FindTitleAsync(pair.OriginalId));
        Assert.Null(await artifacts.FindAsync(pair.OriginalId, CancellationToken.None));
        Assert.Equal(improvedFile, (await artifacts.FindAsync(pair.ImprovedId!.Value, CancellationToken.None))?.Content);
        Assert.NotNull(await FindTitleAsync(pair.ImprovedId.Value));
    }

    [Fact]
    public async Task CreateImportPairAsync_ReusedImportIdWithDifferentRequest_RejectsRequest()
    {
        Guid importId = Guid.NewGuid();
        byte[] file = Artifact("clean-audiveris.mxl");
        await CreatePairAsync(importId, file, file);

        await Assert.ThrowsAsync<ScoreImportConflictException>(() => artifacts.CreateImportPairAsync(
            importId, SHA256.HashData([9]), SavedScoreSamples.Create("Different"), file,
            SavedScoreSamples.Create("Different - AI-improved"), file, "Summary", [], CancellationToken.None));
        await Assert.ThrowsAsync<ScoreImportConflictException>(() =>
            artifacts.FindImportAsync(importId, SHA256.HashData([9]), CancellationToken.None));
        Assert.Equal(2, (await ListTitlesAsync()).Count);
    }

    [Fact]
    public async Task CreateImportPairAsync_ConcurrentRetries_CreateOnlyOnePair()
    {
        Guid importId = Guid.NewGuid();
        byte[] file = Artifact("clean-audiveris.mxl");

        var pairs = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => CreatePairAsync(importId, file, file)));

        Assert.All(pairs, pair => Assert.Equivalent(pairs[0], pair, strict: true));
        Assert.Equal(2, (await ListTitlesAsync()).Count);
        Assert.Equal(1, await CountImportsAsync());
    }

    [Fact]
    public async Task CreateImportPairAsync_EmptyOrOversizedArtifact_RejectsWithoutWriting()
    {
        byte[] file = Artifact("clean-audiveris.mxl");

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => CreatePairAsync(Guid.NewGuid(), [], file));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            CreatePairAsync(Guid.NewGuid(), file, new byte[ScoreArtifactRepository.MaximumArtifactBytes + 1]));
        Assert.Empty(await ListTitlesAsync());
        Assert.Equal(0, await CountImportsAsync());
    }

    [Fact]
    public async Task CreateImportPairAsync_DifferentImportsWithSameTitles_CreateIndependentPairs()
    {
        byte[] file = Artifact("clean-audiveris.mxl");

        var first = await CreatePairAsync(Guid.NewGuid(), file, file);
        var second = await CreatePairAsync(Guid.NewGuid(), file, file);

        Assert.NotEqual(first, second);
        Assert.Equal(4, (await ListTitlesAsync()).Count);
    }

    [Theory]
    [InlineData(ScoreImageAiStatus.NoChanges)]
    [InlineData(ScoreImageAiStatus.Unavailable)]
    [InlineData(ScoreImageAiStatus.ImprovementFailed)]
    [InlineData(ScoreImageAiStatus.ValidationFailed)]
    [InlineData(ScoreImageAiStatus.TimedOut)]
    public async Task CreateOriginalImportAsync_OriginalOnlyOutcome_SavesOriginalAndRetryReturnsSameRecord(ScoreImageAiStatus status)
    {
        Guid importId = Guid.NewGuid();
        byte[] file = Artifact("clean-audiveris.mxl");
        var score = SavedScoreSamples.Create("Example");

        var first = await artifacts.CreateOriginalImportAsync(importId, RequestHash, score, file, status, "Review failed.", [], CancellationToken.None);
        var found = await artifacts.FindImportAsync(importId, RequestHash, CancellationToken.None);
        var retry = await artifacts.CreateOriginalImportAsync(importId, RequestHash, score, file, status, "Review failed.", [], CancellationToken.None);

        Assert.Equivalent(first, found, strict: true);
        Assert.Equivalent(first, retry, strict: true);
        Assert.Null(first.ImprovedId);
        Assert.Equal(status, found?.Status);
        Assert.Equal(file, (await artifacts.FindAsync(first.OriginalId, CancellationToken.None))?.Content);
        Assert.Single(await ListTitlesAsync());
    }

    [Theory]
    [InlineData(ScoreImageAiStatus.Improved)]
    [InlineData(ScoreImageAiStatus.PersistenceFailed)]
    [InlineData(ScoreImageAiStatus.PreviouslyDeleted)]
    public async Task CreateOriginalImportAsync_OutcomeThatIsNotOriginalOnly_RejectsWithoutWriting(ScoreImageAiStatus status)
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => artifacts.CreateOriginalImportAsync(
            Guid.NewGuid(), RequestHash, SavedScoreSamples.Create("Example"), Artifact("clean-audiveris.mxl"), status,
            "Summary", [], CancellationToken.None));

        Assert.Equal(0, await CountImportsAsync());
    }

    [Fact]
    public async Task CreateImportPairAsync_WithManualFixes_SavesAPartialImprovementAndRoundTripsTheFixes()
    {
        Guid importId = Guid.NewGuid();
        byte[] file = Artifact("clean-blurred-audiveris.mxl");
        string[] fixes = ["Part P1, measure 3, event 6: Remove the staccato.", "Part P1, measure 4: Remove the slurs."];

        var pair = await artifacts.CreateImportPairAsync(importId, RequestHash, SavedScoreSamples.Create("Example"), file,
            SavedScoreSamples.Create("Example - AI-improved"), file, "Applied two changes.", fixes, CancellationToken.None);
        var found = await artifacts.FindImportAsync(importId, RequestHash, CancellationToken.None);

        Assert.Equal(ScoreImageAiStatus.PartiallyImproved, pair.Status);
        Assert.NotNull(pair.ImprovedId);
        Assert.Equivalent(pair, found, strict: true);
        Assert.Equal(fixes, found?.ManualFixes);
    }

    [Fact]
    public async Task CreateOriginalImportAsync_ImprovementFailedWithManualFixes_RoundTripsTheFixes()
    {
        Guid importId = Guid.NewGuid();

        await artifacts.CreateOriginalImportAsync(importId, RequestHash, SavedScoreSamples.Create("Example"),
            Artifact("clean-audiveris.mxl"), ScoreImageAiStatus.ImprovementFailed, "No changes applied.",
            ["Part P1, measure 1: Remove the false triplet."], CancellationToken.None);
        var found = await artifacts.FindImportAsync(importId, RequestHash, CancellationToken.None);

        Assert.Equal(ScoreImageAiStatus.ImprovementFailed, found?.Status);
        Assert.Equal(["Part P1, measure 1: Remove the false triplet."], found?.ManualFixes);
    }

    [Theory]
    [InlineData(ScoreImageAiStatus.NoChanges)]
    [InlineData(ScoreImageAiStatus.ValidationFailed)]
    [InlineData(ScoreImageAiStatus.TimedOut)]
    public async Task CreateOriginalImportAsync_ManualFixesWithAnotherOutcome_RejectsWithoutWriting(ScoreImageAiStatus status)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => artifacts.CreateOriginalImportAsync(Guid.NewGuid(), RequestHash,
            SavedScoreSamples.Create("Example"), Artifact("clean-audiveris.mxl"), status, "Summary", ["Fix this."],
            CancellationToken.None));

        Assert.Equal(0, await CountImportsAsync());
    }

    [Theory]
    [InlineData(ScoreArtifactRepository.MaximumManualFixes + 1, 10)]
    [InlineData(1, ScoreArtifactRepository.MaximumManualFixLength + 1)]
    [InlineData(1, 0)]
    public async Task CreateImportPairAsync_TooManyLongOrBlankManualFixes_RejectsWithoutWriting(int count, int length)
    {
        byte[] file = Artifact("clean-audiveris.mxl");
        string[] fixes = [.. Enumerable.Repeat(length == 0 ? " " : new string('f', length), count)];

        await Assert.ThrowsAnyAsync<ArgumentException>(() => artifacts.CreateImportPairAsync(Guid.NewGuid(), RequestHash,
            SavedScoreSamples.Create("Example"), file, SavedScoreSamples.Create("Example - AI-improved"), file, "Summary",
            fixes, CancellationToken.None));

        Assert.Equal(0, await CountImportsAsync());
    }

    [Theory]
    [InlineData("'success'", "NULL", "'{}'")]
    [InlineData("'improvement_failed'", "NULL", "'{}'")]
    [InlineData("'Improved'", "NULL", "'{}'")]
    [InlineData("'NoChanges'", "gen_random_uuid()", "'{}'")]
    [InlineData("'PartiallyImproved'", "NULL", "'{\"Fix it.\"}'")]
    [InlineData("'PartiallyImproved'", "gen_random_uuid()", "'{}'")]
    [InlineData("'Improved'", "gen_random_uuid()", "'{\"Fix it.\"}'")]
    [InlineData("'NoChanges'", "NULL", "'{\"Fix it.\"}'")]
    [InlineData("'ImprovementFailed'", "NULL", "array_fill('Fix it.'::text, ARRAY[33])")]
    [InlineData("'ImprovementFailed'", "NULL", "ARRAY[NULL::text]")]
    public async Task ScoreImports_StatusOutsideTheStoredOutcomesOrPairRule_IsRefusedByTheDatabase(
        string status, string improvedId, string manualFixes)
    {
        NpgsqlDataSource source = await database.GetDataSourceAsync(CancellationToken.None);
        await using var command = source.CreateCommand($"""
            INSERT INTO score_imports (import_id, original_score_id, improved_score_id, request_hash, status, summary, manual_fixes)
            VALUES (gen_random_uuid(), gen_random_uuid(), {improvedId}, sha256('x'), {status}, '', {manualFixes});
            """);

        var exception = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());

        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
    }

    [Fact]
    public async Task ScoreImports_NewRecord_HasACreationTime()
    {
        await artifacts.CreateOriginalImportAsync(Guid.NewGuid(), RequestHash, SavedScoreSamples.Create("Example"),
            Artifact("clean-audiveris.mxl"), ScoreImageAiStatus.NoChanges, "No changes proposed.", [], CancellationToken.None);

        NpgsqlDataSource source = await database.GetDataSourceAsync(CancellationToken.None);
        await using var command = source.CreateCommand("SELECT created_at > now() - interval '1 minute' FROM score_imports;");
        Assert.True((bool)(await command.ExecuteScalarAsync())!);
    }

    /// <summary>
    /// The saved imports only serve retries. A database from before scores moved into the browser still holds the learner's
    /// library, and some of its scores were imported.
    /// </summary>
    [Fact]
    public async Task CreateImportPairAsync_OldImports_DeletesTheirScoresAndNothingElse()
    {
        byte[] file = Artifact("clean-audiveris.mxl");
        await SetImportTimeAsync("2026-12-27 23:59:59+00");
        var library = await CreatePairAsync(Guid.NewGuid(), file, file);
        await SetImportTimeAsync("2027-01-24 23:59:59+00");
        Guid expiredId = Guid.NewGuid();
        var expired = await CreatePairAsync(expiredId, file, file);
        await SetImportTimeAsync("2027-01-25 00:00:01+00");
        var recent = await CreatePairAsync(Guid.NewGuid(), file, file);
        Guid notImported = await SaveWithoutImportAsync("Old");

        await SetImportTimeAsync("2027-02-01 00:00:00+00");
        var added = await CreatePairAsync(Guid.NewGuid(), file, file);

        Assert.Null(await artifacts.FindAsync(expired.OriginalId, CancellationToken.None));
        Assert.Null(await FindTitleAsync(expired.OriginalId));
        Assert.Null(await FindTitleAsync(expired.ImprovedId!.Value));
        foreach (ScoreImportRecord kept in new[] { recent, library, added })
        {
            Assert.NotNull(await artifacts.FindAsync(kept.OriginalId, CancellationToken.None));
            Assert.NotNull(await artifacts.FindAsync(kept.ImprovedId!.Value, CancellationToken.None));
        }

        Assert.Equal("Old", await FindTitleAsync(notImported));
        // The record stays, so a late retry does not bring the scores back.
        Assert.Equivalent(expired, await artifacts.FindImportAsync(expiredId, RequestHash, CancellationToken.None), strict: true);
    }

    [Fact]
    public async Task FindAsync_OldOrUnknownScore_ReturnsNoArtifact()
    {
        // A score saved without a file, as every score was before AI import.
        Guid old = await SaveWithoutImportAsync("Old");

        Assert.Equal("Old", await FindTitleAsync(old));
        Assert.Null(await artifacts.FindAsync(old, CancellationToken.None));
        Assert.Null(await artifacts.FindAsync(Guid.NewGuid(), CancellationToken.None));
    }

    private Task<ScoreImportRecord> CreatePairAsync(Guid importId, byte[] original, byte[] improved) =>
        artifacts.CreateImportPairAsync(importId, RequestHash, SavedScoreSamples.Create("Example"), original,
            SavedScoreSamples.Create("Example - AI-improved"), improved, "Corrected one fingering.", [], CancellationToken.None);

    private async Task<Guid> SaveWithoutImportAsync(string title)
    {
        Guid id = Guid.NewGuid();
        NpgsqlDataSource source = await database.GetDataSourceAsync(CancellationToken.None);
        await using NpgsqlConnection connection = await source.OpenConnectionAsync();
        await using NpgsqlTransaction transaction = await connection.BeginTransactionAsync();
        await SavedScoreRepository.CreateInTransactionAsync(
            connection, transaction, id, SavedScoreSamples.Create(title), CancellationToken.None);
        await transaction.CommitAsync();
        return id;
    }

    // Imports take their time from the column's default, the database's clock.
    private async Task SetImportTimeAsync(string time)
    {
        NpgsqlDataSource source = await database.GetDataSourceAsync(CancellationToken.None);
        await using var command = source.CreateCommand($"ALTER TABLE score_imports ALTER COLUMN created_at SET DEFAULT '{time}';");
        await command.ExecuteNonQueryAsync();
    }

    private async Task<IReadOnlyList<string>> ListTitlesAsync() =>
        await SavedScoreRows.ListTitlesAsync(await database.GetDataSourceAsync(CancellationToken.None));

    private async Task<string?> FindTitleAsync(Guid id) =>
        await SavedScoreRows.FindTitleAsync(await database.GetDataSourceAsync(CancellationToken.None), id);

    private async Task<long> CountImportsAsync()
    {
        NpgsqlDataSource source = await database.GetDataSourceAsync(CancellationToken.None);
        await using var command = source.CreateCommand("SELECT count(*) FROM score_imports;");
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static byte[] Artifact(string name) => File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", name));
}
