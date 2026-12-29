using System.Text.Json.Serialization;
using Pianoer.Music;

namespace Pianoer.Scores;

public sealed record SavedScoreDetails(
    Guid Id,
    Score Score,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Revision { get; init; }
}
