using System.Security.Cryptography;
using Npgsql;
using NpgsqlTypes;
using Pianoer.Music;
using Pianoer.Scores;

namespace Pianoer.Server.Persistence;

/// <summary>
/// The source <c>.mxl</c> kept with a saved score (stored as an artifact in <c>score_artifacts</c>) and the record of
/// each AI image import (<c>score_imports</c>), which makes a retried import return what the first request saved.
/// </summary>
internal sealed class ScoreArtifactRepository(PostgresDatabase database)
{
    /// <summary>Matches <c>score_artifacts_content_size_ck</c>.</summary>
    internal const int MaximumArtifactBytes = 10 * 1024 * 1024;

    /// <summary>Matches <c>score_imports_summary_ck</c>.</summary>
    internal const int MaximumSummaryLength = 512;

    /// <summary>Matches <c>score_imports_manual_fixes_ck</c>: at most one per unsupported change a review may report.</summary>
    internal const int MaximumManualFixes = 32;

    /// <summary>
    /// The longest manual fix kept: a place naming the longest part id and indexes, and the longest description. The
    /// database bounds only their number.
    /// </summary>
    internal const int MaximumManualFixLength = 640;

    private const string FindImportSql = """
        SELECT original_score_id, improved_score_id, request_hash, status, summary, manual_fixes
        FROM score_imports
        WHERE import_id = @importId;
        """;

    private const string CreateImportSql = """
        INSERT INTO score_imports (import_id, original_score_id, improved_score_id, request_hash, status, summary, manual_fixes)
        VALUES (@importId, @originalId, @improvedId, @hash, @status, @summary, @manualFixes)
        ON CONFLICT (import_id) DO NOTHING;
        """;

    private const string CreateArtifactSql = """
        INSERT INTO score_artifacts (score_id, content)
        VALUES (@id, @content);
        """;

    // The browser has its own copy of an import: the server's only answers a retry, from a page that is still open. Scores
    // imported before 2026-12-28 can be the learner's library from before it moved into the browser: never delete those.
    private const string DeleteOldImportsSql = """
        DELETE FROM scores
        WHERE id IN (
            SELECT unnest(ARRAY[old.original_score_id, old.improved_score_id])
            FROM score_imports old
            JOIN score_imports added ON added.import_id = @importId
            WHERE old.created_at >= '2026-12-28T00:00:00Z' AND old.created_at < added.created_at - interval '7 days');
        """;

    private const string FindArtifactSql = """
        SELECT a.content, s.title
        FROM score_artifacts a
        JOIN scores s ON s.id = a.score_id
        WHERE a.score_id = @id;
        """;

    /// <summary>
    /// Saves an import whose review improved the score: both scores, both files and the import record, or nothing.
    /// Without manual fixes it is <see cref="ScoreImageAiStatus.Improved"/>; with them, the review left changes to the
    /// learner and it is <see cref="ScoreImageAiStatus.PartiallyImproved"/>. A retry with the same import id and request
    /// returns the first record without writing.
    /// </summary>
    internal Task<ScoreImportRecord> CreateImportPairAsync(
        Guid importId, byte[] requestHash, Score original, byte[] originalArtifact, Score improved,
        byte[] improvedArtifact, string summary, IReadOnlyList<string> manualFixes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(improved);
        ValidateArtifact(improvedArtifact);
        ValidateManualFixes(manualFixes);
        var status = manualFixes.Count == 0 ? ScoreImageAiStatus.Improved : ScoreImageAiStatus.PartiallyImproved;
        return CreateImportAsync(importId, requestHash, status, original, originalArtifact,
            improved, improvedArtifact, summary, manualFixes, cancellationToken);
    }

    /// <summary>
    /// Saves an import that kept the original alone: a review with no changes, or one that was unavailable, failed,
    /// could not be validated or timed out. Only a failed review may leave manual fixes: one that found only changes
    /// it could not make.
    /// </summary>
    internal Task<ScoreImportRecord> CreateOriginalImportAsync(
        Guid importId, byte[] requestHash, Score original, byte[] originalArtifact, ScoreImageAiStatus status,
        string summary, IReadOnlyList<string> manualFixes, CancellationToken cancellationToken)
    {
        if (status is ScoreImageAiStatus.Improved or ScoreImageAiStatus.PartiallyImproved || !IsStorable(status))
        {
            throw new ArgumentOutOfRangeException(nameof(status), status, "This import outcome is not saved with the original alone.");
        }

        ValidateManualFixes(manualFixes);
        if (manualFixes.Count != 0 && status != ScoreImageAiStatus.ImprovementFailed)
        {
            throw new ArgumentException("Only a failed review keeps manual fixes with the original alone.", nameof(manualFixes));
        }

        return CreateImportAsync(importId, requestHash, status, original, originalArtifact, null, null, summary, manualFixes,
            cancellationToken);
    }

    internal async Task<ScoreImportRecord?> FindImportAsync(Guid importId, byte[] requestHash, CancellationToken cancellationToken)
    {
        ValidateImport(importId, requestHash, string.Empty);
        NpgsqlDataSource source = await database.GetDataSourceAsync(cancellationToken).ConfigureAwait(false);
        await using var command = source.CreateCommand(FindImportSql);
        command.Parameters.AddWithValue("importId", importId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? ReadImport(reader, requestHash) : null;
    }

    /// <summary>The saved score's source file and title, or null for an older score without one or a deleted score.</summary>
    internal async Task<SavedScoreArtifact?> FindAsync(Guid scoreId, CancellationToken cancellationToken)
    {
        NpgsqlDataSource source = await database.GetDataSourceAsync(cancellationToken).ConfigureAwait(false);
        await using var command = source.CreateCommand(FindArtifactSql);
        command.Parameters.AddWithValue("id", scoreId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
            ? new SavedScoreArtifact(reader.GetFieldValue<byte[]>(0), reader.GetString(1))
            : null;
    }

    private async Task<ScoreImportRecord> CreateImportAsync(
        Guid importId, byte[] requestHash, ScoreImageAiStatus status, Score original, byte[] originalArtifact,
        Score? improved, byte[]? improvedArtifact, string summary, IReadOnlyList<string> manualFixes,
        CancellationToken cancellationToken)
    {
        ValidateImport(importId, requestHash, summary);
        ValidateArtifact(originalArtifact);

        var proposed = new ScoreImportRecord(Guid.NewGuid(), improved is null ? null : Guid.NewGuid(), status, summary, manualFixes);
        NpgsqlDataSource source = await database.GetDataSourceAsync(cancellationToken).ConfigureAwait(false);
        await using var connection = await source.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (var insert = new NpgsqlCommand(CreateImportSql, connection, transaction))
        {
            insert.Parameters.AddWithValue("importId", importId);
            insert.Parameters.AddWithValue("originalId", proposed.OriginalId);
            insert.Parameters.AddWithValue("improvedId", NpgsqlDbType.Uuid, (object?)proposed.ImprovedId ?? DBNull.Value);
            insert.Parameters.AddWithValue("hash", requestHash);
            insert.Parameters.AddWithValue("status", status.ToString());
            insert.Parameters.AddWithValue("summary", summary);
            insert.Parameters.AddWithValue("manualFixes", NpgsqlDbType.Array | NpgsqlDbType.Text, manualFixes.ToArray());
            if (await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 0)
            {
                return await FindImportAsync(connection, transaction, importId, requestHash, cancellationToken).ConfigureAwait(false);
            }
        }

        await CreateArtifactAsync(connection, transaction, proposed.OriginalId, original, originalArtifact, cancellationToken)
            .ConfigureAwait(false);
        if (proposed.ImprovedId is Guid improvedId && improved is not null && improvedArtifact is not null)
        {
            await CreateArtifactAsync(connection, transaction, improvedId, improved, improvedArtifact, cancellationToken)
                .ConfigureAwait(false);
        }

        await using (var delete = new NpgsqlCommand(DeleteOldImportsSql, connection, transaction))
        {
            delete.Parameters.AddWithValue("importId", importId);
            await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return proposed;
    }

    private static async Task<ScoreImportRecord> FindImportAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, Guid importId, byte[] requestHash,
        CancellationToken cancellationToken)
    {
        await using var find = new NpgsqlCommand(FindImportSql, connection, transaction);
        find.Parameters.AddWithValue("importId", importId);
        await using var reader = await find.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException("The import could not be found.");
        }

        return ReadImport(reader, requestHash);
    }

    private static async Task CreateArtifactAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, Guid id, Score score, byte[] artifact,
        CancellationToken cancellationToken)
    {
        await SavedScoreRepository.CreateInTransactionAsync(connection, transaction, id, score, cancellationToken)
            .ConfigureAwait(false);
        await using var command = new NpgsqlCommand(CreateArtifactSql, connection, transaction);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("content", NpgsqlDbType.Bytea, artifact);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static ScoreImportRecord ReadImport(NpgsqlDataReader reader, byte[] requestHash)
    {
        if (!CryptographicOperations.FixedTimeEquals(requestHash, reader.GetFieldValue<byte[]>(2)))
        {
            throw new ScoreImportConflictException();
        }

        string storedStatus = reader.GetString(3);
        if (!Enum.TryParse(storedStatus, ignoreCase: false, out ScoreImageAiStatus status) ||
            !IsStorable(status) || status.ToString() != storedStatus)
        {
            throw new InvalidDataException("The stored import status is invalid.");
        }

        return new ScoreImportRecord(reader.GetGuid(0), reader.IsDBNull(1) ? null : reader.GetGuid(1), status, reader.GetString(4),
            reader.GetFieldValue<string[]>(5));
    }

    /// <summary>The outcomes <c>score_imports_status_ck</c> admits: those that saved something.</summary>
    private static bool IsStorable(ScoreImageAiStatus status) => status is ScoreImageAiStatus.Improved or
        ScoreImageAiStatus.PartiallyImproved or ScoreImageAiStatus.NoChanges or ScoreImageAiStatus.Unavailable or ScoreImageAiStatus.ImprovementFailed or
        ScoreImageAiStatus.ValidationFailed or ScoreImageAiStatus.TimedOut;

    private static void ValidateImport(Guid importId, byte[] requestHash, string summary)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(importId, Guid.Empty);
        ArgumentNullException.ThrowIfNull(requestHash);
        ArgumentOutOfRangeException.ThrowIfNotEqual(requestHash.Length, SHA256.HashSizeInBytes, nameof(requestHash));
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(summary.Length, MaximumSummaryLength, nameof(summary));
    }

    private static void ValidateManualFixes(IReadOnlyList<string> manualFixes)
    {
        ArgumentNullException.ThrowIfNull(manualFixes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(manualFixes.Count, MaximumManualFixes, nameof(manualFixes));
        foreach (string fix in manualFixes)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(fix, nameof(manualFixes));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(fix.Length, MaximumManualFixLength, nameof(manualFixes));
        }
    }

    private static void ValidateArtifact(byte[] artifact)
    {
        ArgumentNullException.ThrowIfNull(artifact);
        ArgumentOutOfRangeException.ThrowIfZero(artifact.Length, nameof(artifact));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(artifact.Length, MaximumArtifactBytes, nameof(artifact));
    }
}
