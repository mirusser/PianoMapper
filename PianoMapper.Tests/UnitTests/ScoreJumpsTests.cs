using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

// What the printed marks lead to is in ScorePlayOrderTests; this is what a file says for playback.
public sealed class ScoreJumpsTests
{
    [Fact]
    public void Find_NamedSegnosAndCodas_PairsByName()
    {
        Score score = CreateScore(
            7,
            (1, ScoreDirectionKind.PlaybackSegno, "first"),
            (2, ScoreDirectionKind.PlaybackSegno, "second"),
            (2, ScoreDirectionKind.PlaybackToCoda, "later"),
            (3, ScoreDirectionKind.PlaybackDalSegno, "first"),
            (5, ScoreDirectionKind.PlaybackCoda, "sooner"),
            (6, ScoreDirectionKind.PlaybackCoda, "later"));

        ScoreJumps jumps = ScoreJumps.Find(score);

        Assert.Equal(new ScoreJump(3, 1, GoesToFine: true, GoesToCoda: true, TakesRepeats: false), Assert.Single(jumps.Returns));
        Assert.Equal(6, Assert.Single(jumps.CodasByToCoda, pair => pair.Key == 2).Value);
    }

    /// <summary>A coda of one measure can lead on to the next one.</summary>
    [Fact]
    public void Find_CodaAndToCodaInOneMeasure_KeepsBoth()
    {
        Score score = CreateScore(
            6,
            (0, ScoreDirectionKind.PlaybackToCoda, "a"),
            (1, ScoreDirectionKind.PlaybackDaCapo, ""),
            (2, ScoreDirectionKind.PlaybackCoda, "a"),
            (2, ScoreDirectionKind.PlaybackToCoda, "b"),
            (3, ScoreDirectionKind.PlaybackDaCapo, ""),
            (4, ScoreDirectionKind.PlaybackCoda, "b"));

        Assert.Equal([(0, 2), (2, 4)], ScoreJumps.Find(score).CodasByToCoda.OrderBy(pair => pair.Key).Select(pair => (pair.Key, pair.Value)));
    }

    // <sound> has no "al Fine": the words beside it say where the jump ends, and it says where it goes.
    [Theory]
    [InlineData("D.S. al Fine", true, false, false)]
    [InlineData("D.S. al Coda con repetizione", false, true, true)]
    [InlineData("Menuetto D.S.", true, true, false)] // no words of a jump
    public void Find_PlaybackJumpWithWords_TakesTheEndFromTheWords(
        string words, bool goesToFine, bool goesToCoda, bool takesRepeats)
    {
        Score score = CreateScore(
            6,
            (0, ScoreDirectionKind.PlaybackSegno, "s"),
            (1, ScoreDirectionKind.Segno, ""),
            (1, ScoreDirectionKind.PlaybackFine, ""),
            (2, ScoreDirectionKind.PlaybackToCoda, "c"),
            (3, ScoreDirectionKind.Words, words),
            (3, ScoreDirectionKind.PlaybackDalSegno, "s"),
            (5, ScoreDirectionKind.PlaybackCoda, "c"));

        Assert.Equal([new ScoreJump(3, 0, goesToFine, goesToCoda, takesRepeats)], ScoreJumps.Find(score).Returns);
    }

    [Theory]
    [InlineData("D.S. al Fine", 1)] // no segno and no Fine
    [InlineData("D.C. al Fine", 1)]
    [InlineData("D.C. al Coda", 1)]
    [InlineData("D.C.", 0)]
    [InlineData("Fine", 0)]
    public void Find_MissingMarks_CountsTheJumpsThatNameThem(string words, int expected) =>
        Assert.Equal(expected, ScoreJumps.Find(CreateScore(2, (1, ScoreDirectionKind.Words, words))).IncompleteCount);

    /// <summary>Jumps and their ends stand at their measure's end, signs at its start.</summary>
    private static Score CreateScore(int measureCount, params (int Measure, ScoreDirectionKind Kind, string Text)[] marks) =>
        RepeatTestScores.CreateScore(
        [
            .. Enumerable.Range(0, measureCount).Select(measure => new ScoreMeasure([], [], Directions:
            [
                .. marks.Where(mark => mark.Measure == measure).Select(mark => new ScoreDirection(
                    mark.Kind,
                    mark.Kind is ScoreDirectionKind.Segno or ScoreDirectionKind.PlaybackSegno or ScoreDirectionKind.PlaybackCoda
                        ? 0
                        : RepeatTestScores.BeatsPerMeasure,
                    Staff.Treble,
                    mark.Text)),
            ])),
        ]);
}
