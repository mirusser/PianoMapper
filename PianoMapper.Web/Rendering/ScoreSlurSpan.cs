using PianoMapper.Music;

namespace PianoMapper.Web.Rendering;

/// <summary>A slur of a score, from the note it starts on to the one it stops on.</summary>
/// <param name="StartGraceNote">
/// The index in <see cref="ScoreMeasure.GraceNotes"/> of the grace note it starts on. <paramref name="Start"/> is then the
/// note that this one stands before, or the last note of its measure.
/// </param>
/// <param name="StopGraceNote">The same for the end of the slur.</param>
internal readonly record struct ScoreSlurSpan(
    ScoreNoteAddress Start,
    ScoreNoteAddress Stop,
    int? StartGraceNote = null,
    int? StopGraceNote = null)
{
    /// <summary>
    /// The slurs of the whole score: a window may show either end of one, or only its middle. A start is matched with the next
    /// stop of its <see cref="ScoreSlur.Number"/> on its written staff, in the order the notes are stored, because several
    /// slurs can be open at once. One that is never stopped, or that starts again first, has lost its stop and is left out.
    /// </summary>
    internal static IReadOnlyList<ScoreSlurSpan> Find(Score score)
    {
        var spans = new List<ScoreSlurSpan>();
        var openStarts = new Dictionary<(Staff Staff, int Number), (ScoreNoteAddress Address, int? GraceNote)>();

        void AddEnds(ScoreSlur? ends, Staff staff, ScoreNoteAddress address, int? graceNote)
        {
            // One slur may stop and the next one with its number start on the same note.
            foreach (ScoreSlur end in (ends?.Chain() ?? []).OrderBy(end => end.IsStart))
            {
                var key = (staff, end.Number);
                if (end.IsStart)
                {
                    openStarts[key] = (address, graceNote);
                }
                else if (openStarts.Remove(key, out var start))
                {
                    spans.Add(new ScoreSlurSpan(start.Address, address, start.GraceNote, graceNote));
                }
            }
        }

        for (int measureIndex = 0; measureIndex < score.Measures.Count; measureIndex++)
        {
            ScoreMeasure measure = score.Measures[measureIndex];
            IReadOnlyList<ScoreNote> notes = measure.Notes;
            List<ScoreGraceSequence> graceSequences = [.. ScoreGraceSequence.Find(measure)];

            void AddGraceNotes(ScoreGraceSequence sequence, int noteIndex)
            {
                foreach (int index in sequence.Chords.SelectMany(chord => chord))
                {
                    ScoreGraceNote note = measure.GraceNotes[index];
                    AddEnds(note.Slur, note.Staff, new ScoreNoteAddress(measureIndex, noteIndex), index);
                }
            }

            for (int noteIndex = 0; noteIndex < notes.Count; noteIndex++)
            {
                ScoreNote note = notes[noteIndex];
                if (graceSequences.FirstOrDefault(sequence => sequence.IsBefore(note)) is { } graceNotes)
                {
                    graceSequences.Remove(graceNotes);
                    AddGraceNotes(graceNotes, noteIndex);
                }

                AddEnds(note.Slur, note.Staff, new ScoreNoteAddress(measureIndex, noteIndex), graceNote: null);
            }

            foreach (ScoreGraceSequence sequence in graceSequences.Where(_ => notes.Count > 0))
            {
                int lastIndex = Enumerable.Range(0, notes.Count).LastOrDefault(
                    index => notes[index].Staff == sequence.Staff && notes[index].Voice == sequence.Voice, notes.Count - 1);
                AddGraceNotes(sequence, lastIndex);
            }
        }

        return spans;
    }
}
