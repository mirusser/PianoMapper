using PianoMapper.Music;
using PianoMapper.Practice;

namespace PianoMapper.Web.Practice;

internal static class ScorePracticeSelection
{
    internal static Score FilterStaff(Score score, Staff? staff) => staff is null
        ? score
        : score with
        {
            Measures = [.. score.Measures.Select(measure => measure with
            {
                Notes = [.. measure.Notes.Where(note => note.Staff == staff)],
                GraceNotes = [.. measure.GraceNotes.Where(note => note.Staff == staff)],
            })],
        };

    /// <summary>
    /// The staff the app plays along with a timed run, when the learner asks for the other staff: the one not practised,
    /// and none when both staves are.
    /// </summary>
    internal static Staff? GetAccompanimentStaff(Staff? practiceStaff, bool playOtherStaff) =>
        playOtherStaff
            ? practiceStaff switch
            {
                Staff.Treble => Staff.Bass,
                Staff.Bass => Staff.Treble,
                _ => null,
            }
            : null;

    internal static bool ShouldRepeatTimed(GradingResult? result) =>
        result is not null &&
        result.Summary.Counts.GetValueOrDefault(Verdict.Correct) > 0 &&
        result.Summary.Counts.All(count => count.Key == Verdict.Correct || count.Value == 0);

    internal static bool ShouldRepeatSelfPaced(NoteReadingSession session) =>
        session.IsComplete && session.PromptCount > 0 &&
        session.Verdicts.Values.All(verdict => verdict == Verdict.Correct);
}
