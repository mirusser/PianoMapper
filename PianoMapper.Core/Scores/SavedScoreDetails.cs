using System.Text.Json.Serialization;
using PianoMapper.Music;

namespace PianoMapper.Scores;

public sealed record SavedScoreDetails(
    Guid Id,
    Score Score,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Revision { get; init; }
}
