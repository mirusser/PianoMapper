using PianoMapper.Music;

namespace PianoMapper.Web.Rendering;

/// <summary>The grace notes that one voice of a measure plays before one moment, chord by chord.</summary>
/// <param name="Chords">The indexes of their notes in <see cref="ScoreMeasure.GraceNotes"/>.</param>
internal sealed record ScoreGraceSequence(
    Staff Staff,
    string? Voice,
    double BeatOffset,
    IReadOnlyList<IReadOnlyList<int>> Chords)
{
    internal bool IsBefore(ScoreNote note) => note.BeatOffset == BeatOffset && note.Staff == Staff && note.Voice == Voice;

    internal static IReadOnlyList<ScoreGraceSequence> Find(ScoreMeasure measure)
    {
        var sequences = new List<ScoreGraceSequence>();
        foreach (var notes in measure.GraceNotes
            .Select((note, index) => (Note: note, Index: index))
            .GroupBy(item => (item.Note.Staff, item.Note.Voice, item.Note.BeatOffset)))
        {
            var chords = new List<List<int>>();
            foreach (var (note, index) in notes)
            {
                if (chords.Count == 0 || !note.IsChordContinuation)
                {
                    chords.Add([]);
                }

                chords[^1].Add(index);
            }

            sequences.Add(new ScoreGraceSequence(notes.Key.Staff, notes.Key.Voice, notes.Key.BeatOffset, chords));
        }

        return sequences;
    }
}
