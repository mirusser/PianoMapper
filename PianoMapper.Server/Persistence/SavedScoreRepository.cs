using Npgsql;
using NpgsqlTypes;
using PianoMapper.Music;
using PianoMapper.Scores;

namespace PianoMapper.Server.Persistence;

internal sealed class SavedScoreRepository(PostgresDatabase database)
{
    private const string ListScoresSql = """
        SELECT s.id, s.title, s.measure_count, s.created_at, s.updated_at,
               EXISTS (SELECT 1 FROM score_artifacts a WHERE a.score_id = s.id)
        FROM scores s
        WHERE @title IS NULL OR s.title ILIKE '%' || @title || '%'
        ORDER BY s.updated_at DESC, s.id
        LIMIT @pageSize
        OFFSET @offset;
        """;

    private const string CountScoresSql = """
        SELECT COUNT(*)
        FROM scores
        WHERE @title IS NULL OR title ILIKE '%' || @title || '%';
        """;

    private const string FindScoreSql = """
        SELECT id, title, score_document::text, document_version, created_at, updated_at
        FROM scores
        WHERE id = @id;
        """;

    private const string CreateScoreSql = """
        INSERT INTO scores (id, title, measure_count, score_document, document_version)
        VALUES (@id, @title, @measureCount, @scoreDocument, @documentVersion)
        RETURNING created_at, updated_at;
        """;

    private const string UpdateScoreSql = """
        UPDATE scores
        SET title = @title,
            measure_count = @measureCount,
            score_document = @scoreDocument,
            document_version = @documentVersion,
            updated_at = now()
        WHERE id = @id
        RETURNING created_at, updated_at;
        """;

    // A rename is not a save of the music, so the score keeps its updated_at and its place in the list.
    private const string RenameScoreSql = """
        UPDATE scores
        SET title = @title
        WHERE id = @id;
        """;

    private const string DeleteScoreSql = """
        DELETE FROM scores
        WHERE id = @id;
        """;

    internal async Task<SavedScorePage> ListAsync(
        int page,
        int pageSize,
        string? title,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);

        string? normalizedTitle = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
        NpgsqlDataSource dataSource = await database.GetDataSourceAsync(cancellationToken).ConfigureAwait(false);
        var scores = new List<SavedScoreSummary>();
        await using var command = dataSource.CreateCommand(ListScoresSql);
        AddListParameters(command, page, pageSize, normalizedTitle);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            scores.Add(new SavedScoreSummary(
                reader.GetGuid(0),
                reader.GetString(1),
                reader.GetInt32(2),
                reader.GetFieldValue<DateTimeOffset>(3),
                reader.GetFieldValue<DateTimeOffset>(4))
            {
                HasSource = reader.GetBoolean(5),
            });
        }

        await using var countCommand = dataSource.CreateCommand(CountScoresSql);
        AddTitleParameter(countCommand, normalizedTitle);
        long totalCount = (long)(await countCommand.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) ?? 0L);
        return new SavedScorePage(scores, checked((int)totalCount));
    }

    internal async Task<SavedScoreDetails?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        NpgsqlDataSource dataSource = await database.GetDataSourceAsync(cancellationToken).ConfigureAwait(false);
        await using var command = dataSource.CreateCommand(FindScoreSql);
        command.Parameters.AddWithValue("id", id);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        string title = reader.GetString(1);
        var score = ScoreDocumentSerializer.Deserialize(title, reader.GetString(2), reader.GetInt32(3));
        return new SavedScoreDetails(
            reader.GetGuid(0),
            score,
            reader.GetFieldValue<DateTimeOffset>(4),
            reader.GetFieldValue<DateTimeOffset>(5));
    }

    internal async Task<SavedScoreDetails> CreateAsync(Score score, CancellationToken cancellationToken)
    {
        ValidateScore(score);

        Guid id = Guid.NewGuid();
        NpgsqlDataSource dataSource = await database.GetDataSourceAsync(cancellationToken).ConfigureAwait(false);
        await using var command = dataSource.CreateCommand(CreateScoreSql);
        AddScoreParameters(command, id, score);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        return new SavedScoreDetails(
            id,
            score,
            reader.GetFieldValue<DateTimeOffset>(0),
            reader.GetFieldValue<DateTimeOffset>(1));
    }

    internal async Task<SavedScoreDetails?> UpdateAsync(
        Guid id,
        Score score,
        CancellationToken cancellationToken)
    {
        ValidateScore(score);

        NpgsqlDataSource dataSource = await database.GetDataSourceAsync(cancellationToken).ConfigureAwait(false);
        await using var command = dataSource.CreateCommand(UpdateScoreSql);
        AddScoreParameters(command, id, score);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        return new SavedScoreDetails(
            id,
            score,
            reader.GetFieldValue<DateTimeOffset>(0),
            reader.GetFieldValue<DateTimeOffset>(1));
    }

    internal async Task<bool> RenameAsync(Guid id, string title, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        NpgsqlDataSource dataSource = await database.GetDataSourceAsync(cancellationToken).ConfigureAwait(false);
        await using var command = dataSource.CreateCommand(RenameScoreSql);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("title", NpgsqlDbType.Text, title);
        int renamedRows = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        return renamedRows == 1;
    }

    internal async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        NpgsqlDataSource dataSource = await database.GetDataSourceAsync(cancellationToken).ConfigureAwait(false);
        await using var command = dataSource.CreateCommand(DeleteScoreSql);
        command.Parameters.AddWithValue("id", id);
        int deletedRows = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        return deletedRows == 1;
    }

    /// <summary>
    /// Inserts a score inside the caller's transaction, for a write that must succeed or fail together with it (the
    /// AI import's pair of versions and their files).
    /// </summary>
    internal static async Task CreateInTransactionAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid id,
        Score score,
        CancellationToken cancellationToken)
    {
        ValidateScore(score);

        await using var command = new NpgsqlCommand(CreateScoreSql, connection, transaction);
        AddScoreParameters(command, id, score);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static void AddScoreParameters(NpgsqlCommand command, Guid id, Score score)
    {
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("title", NpgsqlDbType.Text, score.Title);
        command.Parameters.AddWithValue("measureCount", score.Measures.Count);
        command.Parameters.AddWithValue(
            "scoreDocument",
            NpgsqlDbType.Jsonb,
            ScoreDocumentSerializer.Serialize(score));
        command.Parameters.AddWithValue("documentVersion", ScoreDocumentSerializer.CurrentVersion);
    }

    private static void AddListParameters(NpgsqlCommand command, int page, int pageSize, string? title)
    {
        AddTitleParameter(command, title);
        command.Parameters.AddWithValue("pageSize", pageSize);
        long offset = ((long)page - 1) * pageSize;
        command.Parameters.AddWithValue("offset", offset);
    }

    private static void AddTitleParameter(NpgsqlCommand command, string? title) =>
        command.Parameters.AddWithValue("title", NpgsqlDbType.Text, (object?)title ?? DBNull.Value);

    private static void ValidateScore(Score score)
    {
        ArgumentNullException.ThrowIfNull(score);
        ArgumentException.ThrowIfNullOrWhiteSpace(score.Title);
        ArgumentNullException.ThrowIfNull(score.Measures);
    }
}
