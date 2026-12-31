using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Rendering;

namespace Pianoer.Web.Practice;

/// <summary>
/// How a pass over a loaded score went, on its written notes. It stays on the staff until the next pass has its first key.
/// </summary>
/// <param name="Verdicts">The latest grade of each note played or missed.</param>
/// <param name="Marks">The notes a wrong key was played for, which a grade no longer tells once the right key came.</param>
/// <param name="Summary">The counts of a timed run; null for a pass that waited for the learner.</param>
/// <param name="WeakMeasures">
/// The neighboring measures with the most mistakes, the first of equals, as 0-based indexes in the passage; null when there
/// were none, or when they are the whole passage.
/// </param>
internal sealed record ScorePracticeReview(
    IReadOnlyDictionary<ScoreNote, Verdict> Verdicts,
    IReadOnlyDictionary<ScoreNote, ReviewMark> Marks,
    GradingSummary? Summary,
    (int First, int Last)? WeakMeasures)
{
    internal static ScorePracticeReview CreateTimed(
        ScorePerformance performance,
        IReadOnlyDictionary<ScoreNote, Verdict> playedVerdicts,
        GradingSummary? summary) =>
        Create(performance, playedVerdicts, new Dictionary<ScoreNote, ReviewMark>(), summary);

    internal static ScorePracticeReview CreateSelfPaced(ScorePerformance performance, NoteReadingSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Create(performance, session.Verdicts, FindWrongKeys(performance, session.PromptResults), summary: null);
    }

    /// <summary>The written notes that a wrong key was played for before the right one.</summary>
    internal static IReadOnlyDictionary<ScoreNote, ReviewMark> FindWrongKeys(
        ScorePerformance performance,
        IReadOnlyList<NoteReadingPromptResult> promptResults)
    {
        var playedNotes = ExerciseReviewMarks.Build(promptResults)
            .Where(mark => mark.Value == ReviewMark.Pitch)
            .Select(mark => mark.Key)
            .ToHashSet<ScoreNote>(ReferenceEqualityComparer.Instance);
        return PerformanceMarkMapper.MapNotes(performance, playedNotes).ToDictionary(note => note, _ => ReviewMark.Pitch);
    }

    private static ScorePracticeReview Create(
        ScorePerformance performance,
        IReadOnlyDictionary<ScoreNote, Verdict> playedVerdicts,
        IReadOnlyDictionary<ScoreNote, ReviewMark> marks,
        GradingSummary? summary)
    {
        IReadOnlyDictionary<ScoreNote, Verdict> verdicts =
            PerformanceMarkMapper.MapVerdicts(performance, playedVerdicts, playedBeats: null);
        IEnumerable<ScoreNote> mistakes = verdicts
            .Where(verdict => verdict.Value != Verdict.Correct)
            .Select(verdict => verdict.Key)
            .Union(marks.Keys);
        return new ScorePracticeReview(verdicts, marks, summary, FindWeakMeasures(mistakes, performance.Written.Measures.Count));
    }

    private static (int First, int Last)? FindWeakMeasures(IEnumerable<ScoreNote> mistakes, int measureCount)
    {
        var weakest = mistakes
            .CountBy(note => note.MeasureIndex)
            .OrderBy(measure => measure.Key)
            .Index()
            // The index goes up by one with each measure of a stretch, so their difference is the same for all of it.
            .GroupBy(measure => measure.Item.Key - measure.Index, measure => measure.Item)
            .MaxBy(stretch => stretch.Sum(measure => measure.Value));
        if (weakest is null)
        {
            return null;
        }

        (int First, int Last) measures = (weakest.First().Key, weakest.Last().Key);
        return measures == (0, measureCount - 1) ? null : measures;
    }
}
