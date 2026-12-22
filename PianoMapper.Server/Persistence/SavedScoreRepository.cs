using Npgsql;
using NpgsqlTypes;
using PianoMapper.Music;
using PianoMapper.Scores;

namespace PianoMapper.Server.Persistence;

internal static class SavedScoreRepository
{
    private const string CreateScoreSql = """
        INSERT INTO scores (id, title, measure_count, score_document, document_version)
        VALUES (@id, @title, @measureCount, @scoreDocument, @documentVersion);
        """;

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

    private static void ValidateScore(Score score)
    {
        ArgumentNullException.ThrowIfNull(score);
        ArgumentException.ThrowIfNullOrWhiteSpace(score.Title);
        ArgumentNullException.ThrowIfNull(score.Measures);
    }
}
