using System.Data;
using System.Security.Cryptography;
using Npgsql;
using PianoMapper.Recovery;

namespace PianoMapper.Server.Persistence;

internal sealed class RecoveryRepository(PostgresDatabase database)
{
    internal async Task<byte[]> ExportLegacyAsync(CancellationToken cancellationToken)
    {
        NpgsqlDataSource source = await database.GetDataSourceAsync(cancellationToken);
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var scores = new List<BackupScore>();
        var sources = new Dictionary<Guid, byte[]>();
        await using (var command = new NpgsqlCommand("""
            SELECT s.id, s.title, s.measure_count, s.created_at, s.updated_at, s.document_version,
                   s.score_document::text, a.content
            FROM scores s LEFT JOIN score_artifacts a ON a.score_id = s.id ORDER BY s.id
            """, connection, transaction))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                Guid id = reader.GetGuid(0);
                bool hasSource = !reader.IsDBNull(7);
                scores.Add(new(id, reader.GetString(1), reader.GetInt32(2), reader.GetFieldValue<DateTimeOffset>(3),
                    reader.GetFieldValue<DateTimeOffset>(4), reader.GetInt32(5), reader.GetString(6), 1, hasSource));
                if (hasSource)
                {
                    sources.Add(id, reader.GetFieldValue<byte[]>(7));
                }
            }
        }

        var sessions = new List<BackupSession>();
        await using (var command = new NpgsqlCommand("""
            SELECT session_id, completed_at, session_document::text, document_version
            FROM progress_sessions WHERE learner_id = @learner ORDER BY session_id
            """, connection, transaction))
        {
            command.Parameters.AddWithValue("learner", LearnerScope.Resolve());
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var session = PianoMapper.Practice.SightReadingSessionSerializer.TryParse(reader.GetString(2));
                if (session is null || session.SessionId != reader.GetGuid(0) || session.SchemaVersion != reader.GetInt32(3))
                {
                    throw new InvalidDataException($"Unsupported legacy session {reader.GetGuid(0)}.");
                }

                sessions.Add(new(session.SessionId, reader.GetFieldValue<DateTimeOffset>(1).ToUnixTimeMilliseconds(),
                    PianoMapper.Practice.SightReadingSessionSerializer.Serialize(session)));
            }
        }

        var imports = new List<BackupImport>();
        await using (var command = new NpgsqlCommand("""
            SELECT import_id, original_score_id, improved_score_id FROM score_imports ORDER BY import_id
            """, connection, transaction))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                imports.Add(new(reader.GetGuid(0), reader.GetGuid(1), reader.IsDBNull(2) ? null : reader.GetGuid(2)));
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return BackupArchive.Write(new(BackupArchive.CurrentVersion, scores, sessions, imports,
            new Dictionary<string, string>(), sources.Select(pair => new BackupSource(pair.Key, pair.Value.Length, Convert.ToHexStringLower(SHA256.HashData(pair.Value)))).ToArray()), sources);
    }

    internal async Task<BackupSnapshot?> CreateAsync(Guid id, byte[] payload, CancellationToken cancellationToken)
    {
        BackupManifest manifest = BackupArchive.Validate(payload);
        NpgsqlDataSource source = await database.GetDataSourceAsync(cancellationToken);
        await using var connection = await source.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var command = new NpgsqlCommand("""
            INSERT INTO backup_snapshots (id, archive_version, payload)
            VALUES (@id, @version, @payload) ON CONFLICT (id) DO NOTHING
            """, connection, transaction))
        {
            command.Parameters.AddWithValue("id", id);
            command.Parameters.AddWithValue("version", manifest.Version);
            command.Parameters.AddWithValue("payload", payload);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        BackupSnapshot? snapshot;
        await using (var command = new NpgsqlCommand("""
            SELECT id, created_at, archive_version, size
            FROM backup_snapshots WHERE id = @id AND payload = @payload
            """, connection, transaction))
        {
            command.Parameters.AddWithValue("id", id);
            command.Parameters.AddWithValue("payload", payload);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            snapshot = await reader.ReadAsync(cancellationToken) ? ReadSnapshot(reader) : null;
        }

        await transaction.CommitAsync(cancellationToken);
        return snapshot;
    }

    internal async Task<IReadOnlyList<BackupSnapshot>> ListAsync(CancellationToken cancellationToken)
    {
        NpgsqlDataSource source = await database.GetDataSourceAsync(cancellationToken);
        await using var command = source.CreateCommand("""
            SELECT id, created_at, archive_version, size
            FROM backup_snapshots ORDER BY created_at DESC, id
            """);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var snapshots = new List<BackupSnapshot>();
        while (await reader.ReadAsync(cancellationToken))
        {
            snapshots.Add(ReadSnapshot(reader));
        }
        return snapshots;
    }

    internal async Task<byte[]?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        NpgsqlDataSource source = await database.GetDataSourceAsync(cancellationToken);
        await using var command = source.CreateCommand("SELECT payload FROM backup_snapshots WHERE id = @id");
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteScalarAsync(cancellationToken) as byte[];
    }

    private static BackupSnapshot ReadSnapshot(NpgsqlDataReader reader) =>
        new(reader.GetGuid(0), reader.GetFieldValue<DateTimeOffset>(1), reader.GetInt32(2), reader.GetInt32(3));
}
