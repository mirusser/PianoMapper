using Npgsql;

namespace PianoMapper.Tests.IntegrationTests;

/// <summary>
/// The saved scores as the database holds them. The server only writes them (the AI import), so tests read and delete
/// the rows directly.
/// </summary>
internal static class SavedScoreRows
{
    /// <summary>The title of every saved score, in no particular order.</summary>
    internal static async Task<IReadOnlyList<string>> ListTitlesAsync(NpgsqlDataSource source)
    {
        await using var command = source.CreateCommand("SELECT title FROM scores;");
        await using var reader = await command.ExecuteReaderAsync();
        var titles = new List<string>();
        while (await reader.ReadAsync())
        {
            titles.Add(reader.GetString(0));
        }

        return titles;
    }

    /// <summary>The saved score's title, or null when there is no such score.</summary>
    internal static async Task<string?> FindTitleAsync(NpgsqlDataSource source, Guid id)
    {
        await using var command = source.CreateCommand("SELECT title FROM scores WHERE id = @id;");
        command.Parameters.AddWithValue("id", id);
        return (string?)await command.ExecuteScalarAsync();
    }

    /// <summary>Deletes the saved score, as the learner once could; true when there was one to delete.</summary>
    internal static async Task<bool> DeleteAsync(NpgsqlDataSource source, Guid id)
    {
        await using var command = source.CreateCommand("DELETE FROM scores WHERE id = @id;");
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteNonQueryAsync() == 1;
    }
}
