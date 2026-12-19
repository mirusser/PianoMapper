using PianoMapper.Music;

namespace PianoMapper.Web.Rendering;

/// <summary>A slur of a score, from the note it starts on to the one it stops on.</summary>
internal readonly record struct ScoreSlurSpan(ScoreNoteAddress Start, ScoreNoteAddress Stop)
{
    /// <summary>
    /// The slurs of the whole score: a window may show either end of one, or only its middle. A start is matched with the next
    /// stop of its <see cref="ScoreSlur.Number"/> on its written staff, in the order the notes are stored, because several
    /// slurs can be open at once. One that is never stopped, or that starts again first, has lost its stop and is left out.
    /// </summary>
    internal static IReadOnlyList<ScoreSlurSpan> Find(Score score)
    {
        var spans = new List<ScoreSlurSpan>();
        var openStarts = new Dictionary<(Staff Staff, int Number), ScoreNoteAddress>();
        for (int measureIndex = 0; measureIndex < score.Measures.Count; measureIndex++)
        {
            IReadOnlyList<ScoreNote> notes = score.Measures[measureIndex].Notes;
            for (int noteIndex = 0; noteIndex < notes.Count; noteIndex++)
            {
                if (notes[noteIndex].Slur is not { } firstEnd)
                {
                    continue;
                }

                var address = new ScoreNoteAddress(measureIndex, noteIndex);
                // One slur may stop and the next one with its number start on the same note.
                foreach (ScoreSlur end in firstEnd.Chain().OrderBy(end => end.IsStart))
                {
                    var key = (notes[noteIndex].Staff, end.Number);
                    if (end.IsStart)
                    {
                        openStarts[key] = address;
                    }
                    else if (openStarts.Remove(key, out ScoreNoteAddress start))
                    {
                        spans.Add(new ScoreSlurSpan(start, address));
                    }
                }
            }
        }

        return spans;
    }
}
