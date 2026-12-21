using PianoMapper.Music;
using PianoMapper.Scores;

namespace PianoMapper.Web.Scores;

internal sealed record LocalScoreRecord(
    Guid Id, string Title, int MeasureCount, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    int DocumentVersion, string Document, int Revision)
{
    internal static LocalScoreRecord Create(Guid id, Score score, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(score.Title))
        {
            throw new InvalidDataException("A saved score needs a title.");
        }

        return new(id, score.Title, score.Measures.Count, now, now, ScoreDocumentSerializer.CurrentVersion,
            ScoreDocumentSerializer.Serialize(score), 0);
    }

    internal SavedScoreDetails ToDetails() =>
        new(Id, ScoreDocumentSerializer.Deserialize(Title, Document, DocumentVersion), CreatedAt, UpdatedAt)
        {
            Revision = Revision,
        };
}
