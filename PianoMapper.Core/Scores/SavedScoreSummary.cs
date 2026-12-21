using System.Text.Json.Serialization;
namespace PianoMapper.Scores;

public sealed record SavedScoreSummary(
    Guid Id,
    string Title,
    int MeasureCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public bool HasSource { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Revision { get; init; }
}
