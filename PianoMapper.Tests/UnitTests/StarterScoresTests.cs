using System.Text.Json;
using PianoMapper.Music;
using PianoMapper.Scores;

namespace PianoMapper.Tests.UnitTests;

/// <summary>
/// Checks PianoMapper.Web/wwwroot/scores/starter-scores.json, which local-library.js copies into a new library: every score
/// in it must open like one the app saved itself.
/// </summary>
public sealed class StarterScoresTests
{
    private static readonly JsonSerializerOptions jsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task StarterScores_Opened_RunFromVeryEasyToVeryHard()
    {
        StarterScore[] starters = await ReadAsync();

        Assert.Equal(
            [
                ("Ode to Joy (very easy)", 8, 39),
                ("Beyer Op. 101 No. 38 (very easy)", 16, 88),
                ("Burgmüller Arabesque (medium)", 33, 285),
                ("Czerny Op. 299 No. 1 (hard)", 22, 392),
                ("Chopin Revolutionary Étude (very hard)", 84, 2105),
            ],
            starters.Select(starter => (starter.Title, starter.MeasureCount,
                starter.Open().Measures.Sum(measure => measure.Notes.Count))));
        Assert.All(starters, starter => Assert.Equal(starter.MeasureCount, starter.Open().Measures.Count));
    }

    [Fact]
    public async Task StarterScores_ListedNewestFirst_KeepTheEasiestOnTop()
    {
        StarterScore[] starters = await ReadAsync();

        Assert.Equal(starters, starters.OrderByDescending(starter => starter.UpdatedAt));
        Assert.Equal(starters.Length, starters.DistinctBy(starter => starter.UpdatedAt).Count());
        Assert.Equal(starters.Length, starters.DistinctBy(starter => starter.Id).Count());
    }

    [Fact]
    public async Task StarterScores_Arabesque_RepeatsBothSectionsWithTheirEndings()
    {
        Score score = (await ReadAsync())[2].Open();

        IReadOnlyList<int> played = ScorePerformance.Create(score, score, 0, score.Measures.Count - 1).WrittenMeasures;

        Assert.Equal(
            [.. Enumerable.Range(1, 10), .. Enumerable.Range(3, 7), 11,
                .. Enumerable.Range(12, 16), .. Enumerable.Range(12, 15), .. Enumerable.Range(28, 6)],
            played.Select(measure => measure + 1));
    }

    /// <summary>What stands under the title above the staff. A work number the title has already is not stored once more.</summary>
    [Fact]
    public async Task StarterScores_Opened_HaveTheirWorkNumbersAndTheKeysTheyEndIn()
    {
        Assert.Equal(
            [
                (null, "C major"),
                (null, null),
                ("Op. 100 No. 2", "A minor"),
                (null, "C major"),
                ("Op. 10 No. 12", "C minor"),
            ],
            (await ReadAsync()).Select(starter => starter.Open()).Select(score => (score.WorkNumber, ScoreKey.FindName(score))));
    }

    private static async Task<StarterScore[]> ReadAsync()
    {
        await using FileStream file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "starter-scores.json"));
        return (await JsonSerializer.DeserializeAsync<StarterScore[]>(file, jsonOptions))!;
    }

    private sealed record StarterScore(
        Guid Id, string Title, int MeasureCount, DateTimeOffset UpdatedAt, int DocumentVersion, JsonElement Document)
    {
        internal Score Open() => ScoreDocumentSerializer.Deserialize(Title, Document.GetRawText(), DocumentVersion);
    }
}
