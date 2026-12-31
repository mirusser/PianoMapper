using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Playback;
using Pianoer.Web.Practice;
using Pianoer.Web.Rendering;

namespace Pianoer.Tests.UnitTests;

public sealed class ScorePracticeReviewTests
{
    private static readonly Verdict[] Mistakes = [Verdict.Missed, Verdict.WrongPitch, Verdict.Late];

    /// <summary>
    /// The mistakes of each written measure, and the measures to practice, counted from 1: the stretch of neighbors with the
    /// most mistakes, not the single worst measure.
    /// </summary>
    [Theory]
    [InlineData("0 0 0 0", null)]
    [InlineData("0 0 1 2 0", "3-4")]
    [InlineData("3 0 1 1 1 1 0", "3-6")]
    [InlineData("0 2 0 1 1 0", "2-2")]
    [InlineData("0 0 1", "3-3")]
    // The whole passage is what was just played.
    [InlineData("1 1 1", null)]
    public void CreateTimed_MistakesInSomeMeasures_OffersTheNeighborsWithTheMost(string mistakes, string? expected)
    {
        int[] mistakesPerMeasure = [.. mistakes.Split(' ').Select(int.Parse)];
        Score score = RepeatTestScores.Parse(string.Join(' ', mistakesPerMeasure.Select(_ => "m")));
        var verdicts = score.Measures
            .SelectMany((measure, index) => measure.Notes.Select((note, position) => (
                Note: note,
                Verdict: position < mistakesPerMeasure[index] ? Mistakes[position % Mistakes.Length] : Verdict.Correct)))
            .ToDictionary(graded => graded.Note, graded => graded.Verdict);

        ScorePracticeReview review = ScorePracticeReview.CreateTimed(ScorePerformance.CreateLinear(score), verdicts, summary: null);

        Assert.Equal(expected, review.WeakMeasures is { } measures ? $"{measures.First + 1}-{measures.Last + 1}" : null);
        Assert.Equal(verdicts, review.Verdicts);
    }

    /// <summary>A mistake in either pass of a repeat belongs to the measure as written, and the passage counts from its start.</summary>
    [Fact]
    public void CreateTimed_MistakeInTheFirstPassOfARepeat_BelongsToItsWrittenMeasure()
    {
        Score written = RepeatTestScores.Parse("m |:m m:| m m");
        Score range = ScoreMeasureRange.Create(written, 1, 3);
        ScorePerformance performance = ScorePerformance.Create(written, range, 1, 3);
        ScoreNote missed = performance.Played.Measures[1].Notes[0];
        var verdicts = performance.Played.Measures
            .SelectMany(measure => measure.Notes)
            .ToDictionary<ScoreNote, ScoreNote, Verdict>(
                note => note, note => ReferenceEquals(note, missed) ? Verdict.Missed : Verdict.Correct, ReferenceEqualityComparer.Instance);

        ScorePracticeReview review = ScorePracticeReview.CreateTimed(performance, verdicts, summary: null);

        Assert.Equal((1, 1), review.WeakMeasures);
        Assert.Equal(Verdict.Missed, review.Verdicts[range.Measures[1].Notes[0]]);
    }

    /// <summary>In Wait for me the right key always comes in the end, so the wrong one before it needs a mark of its own.</summary>
    [Fact]
    public void CreateSelfPaced_WrongKeyBeforeTheRightOne_MarksTheNoteAndOffersItsMeasure()
    {
        Score score = RepeatTestScores.Parse("m m m");
        var session = new NoteReadingSession();
        session.Reset(score);
        ScoreNote firstMissed = score.Measures[1].Notes[0];
        while (!session.IsComplete)
        {
            ScoreNote[] expected = [.. session.ExpectedNotes];
            if (expected.Contains(firstMissed))
            {
                session.Check(new Pitch(NoteLetter.B, 0, 0));
            }

            foreach (ScoreNote note in expected)
            {
                session.Check(note.Pitch);
            }
        }

        ScorePracticeReview review = ScorePracticeReview.CreateSelfPaced(ScorePerformance.CreateLinear(score), session);

        Assert.All(review.Verdicts.Values, verdict => Assert.Equal(Verdict.Correct, verdict));
        Assert.Contains(firstMissed, review.Marks.Keys);
        Assert.All(review.Marks, mark => Assert.Equal((1, ReviewMark.Pitch), (mark.Key.MeasureIndex, mark.Value)));
        Assert.Equal((1, 1), review.WeakMeasures);
        Assert.Null(review.Summary);
    }

    [Theory]
    [InlineData(3, 4, "Practice measures 3–4")]
    [InlineData(5, 5, "Practice measure 5")]
    public void PracticeMeasures_Range_NamesItAsTheStaffDoes(int first, int last, string expected) =>
        Assert.Equal(expected, SightReadingLabels.PracticeMeasures(first, last));
}
