using PianoMapper.Music;
using PianoMapper.Practice;

namespace PianoMapper.Web.Rendering;

internal static class GrandStaffLengthBarFills
{
    /// <summary>
    /// The fills of the row's length bars that the learner's keys play, at the score's tempo. A tied press fills its parts
    /// one after the other, so a part on a later measure or row starts when the one before it is full. Each part is found by
    /// its own note: at a repeat or an ending a press can hold only some of the notes that are tied on the page, or others.
    /// </summary>
    /// <param name="presses">The learner's keys, with the written notes they hold.</param>
    internal static IReadOnlyList<GrandStaffLengthBarFill> Build(
        IReadOnlyList<NoteReadingPress> presses,
        IReadOnlyList<GrandStaffLengthBar> lengthBars,
        Score score)
    {
        var fills = new List<GrandStaffLengthBarFill>();
        foreach (NoteReadingPress press in presses)
        {
            double noteStart = 0;
            foreach (ScoreNote note in press.Notes)
            {
                for (int index = 0; index < lengthBars.Count; index++)
                {
                    GrandStaffLengthBar bar = lengthBars[index];
                    if (note.Equals(bar.FirstNote))
                    {
                        double start = noteStart + bar.FirstNoteOffsetBeats;
                        fills.Add(new GrandStaffLengthBarFill(
                            index,
                            GetSeconds(start),
                            GetSeconds(start + bar.LengthInBeats),
                            press.ReleasedAt?.TotalSeconds));
                    }
                }

                noteStart += MusicalTime.GetBeats(note.NoteValue, score.TimeSignature);
            }

            double GetSeconds(double beat) =>
                (press.PressedAt + MusicalTime.BeatsToDuration(beat, score.Tempo)).TotalSeconds;
        }

        return fills;
    }
}
