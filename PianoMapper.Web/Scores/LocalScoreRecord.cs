using PianoMapper.Music;
using PianoMapper.Scores;

namespace PianoMapper.Web.Scores;

internal sealed record LocalScoreRecord(
    Guid Id, string Title, int MeasureCount, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    int DocumentVersion, string Document, int Revision)
{
    // The original starter documents were copied into IndexedDB without the written-staff flag.
    // Identify those library entries by their stable IDs, including ones the learner has renamed.
    private static readonly Guid czernyStarterId = new("88abd631-363e-4bde-9fda-e6b5a2a96228");
    private static readonly Guid chopinStarterId = new("c46c2f5a-6fbb-491e-9f30-8d3dfece46ec");
    private static readonly HashSet<Guid> starterScoreIds =
    [
        new("37751cd2-ed5d-483e-a67b-52ced93fcddc"),
        new("75afe7cd-60de-4efc-91da-6bfb76f116c2"),
        new("6b935a4c-eb7f-452e-b175-80b061e5cebb"),
        czernyStarterId,
        chopinStarterId,
    ];

    internal static LocalScoreRecord Create(Guid id, Score score, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(score.Title))
        {
            throw new InvalidDataException("A saved score needs a title.");
        }

        return new(id, score.Title, score.Measures.Count, now, now, ScoreDocumentSerializer.CurrentVersion,
            ScoreDocumentSerializer.Serialize(score), 0);
    }

    internal SavedScoreDetails ToDetails()
    {
        Score score = ScoreDocumentSerializer.Deserialize(Title, Document, DocumentVersion);
        if (starterScoreIds.Contains(Id))
        {
            score = score with { KeepsWrittenStaves = true };
        }

        if (score.TimeSymbol is null && score.TimeSignature == new TimeSignature(4, new NoteValue(4)))
        {
            if (Id == czernyStarterId)
            {
                score = score with { TimeSymbol = ScoreTimeSymbol.Cut };
            }
            else if (Id == chopinStarterId)
            {
                score = score with { TimeSymbol = ScoreTimeSymbol.Common };
            }
        }

        // Every octave shift in this edition of Czerny applies to the treble staff. Older imports
        // assigned a few of those shifts to bass notes too, even though their sounding pitches are right.
        if (Id == czernyStarterId && score.Measures.Any(measure =>
                measure.Notes.Any(note => note.Staff == Staff.Bass && note.SoundingOctavesAboveNotated != 0)))
        {
            score = score with
            {
                Measures = score.Measures.Select(measure => measure with
                {
                    Notes = measure.Notes.Select(note => note.Staff == Staff.Bass
                        ? note with { SoundingOctavesAboveNotated = 0 }
                        : note).ToArray(),
                }).ToArray(),
            };
        }

        return new(Id, score, CreatedAt, UpdatedAt) { Revision = Revision };
    }
}
