using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScoreEndingBracketTests
{
    private static ScoreBarline Start(string numbers) => new(Ending: new ScoreEnding(numbers, ScoreEndingType.Start));

    private static ScoreBarline End(ScoreEndingType type, string numbers, ScoreRepeatDirection? repeat = null) =>
        new(Repeat: repeat, Ending: new ScoreEnding(numbers, type));

    private static readonly ScoreBarline forward = new(Repeat: ScoreRepeatDirection.Forward);
    private static readonly ScoreBarline backward = new(Repeat: ScoreRepeatDirection.Backward);

    private static Score CreateScore(params (ScoreBarline? Left, ScoreBarline? Right)[] barlines) =>
        new(
            "endings",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [.. barlines.Select(barline => new ScoreMeasure([], [], LeftBarline: barline.Left, RightBarline: barline.Right))]);

    [Fact]
    public void Find_FirstAndSecondEnding_ReturnsBothWithTheirLabelsAndHooks()
    {
        var score = CreateScore(
            (forward, null),
            (Start("1"), End(ScoreEndingType.Stop, "1", ScoreRepeatDirection.Backward)),
            (Start("2"), End(ScoreEndingType.Discontinue, "2")),
            (null, null));

        Assert.Equal(
            [
                new ScoreEndingBracket(1, 1, "1.", HasRightHook: true),
                new ScoreEndingBracket(2, 2, "2.", HasRightHook: false),
            ],
            ScoreEndingBracket.Find(score));
    }

    [Fact]
    public void Find_EndingOfSeveralMeasures_RunsToItsOwnEnd()
    {
        var score = CreateScore(
            (Start("1"), null),
            (null, null),
            (null, End(ScoreEndingType.Stop, "1")),
            (null, null));

        Assert.Equal([new ScoreEndingBracket(0, 2, "1.", HasRightHook: true)], ScoreEndingBracket.Find(score));
    }

    [Fact]
    public void Find_EndIsMissingBeforeABackwardRepeat_EndsThereWithoutAHook()
    {
        var score = CreateScore((Start("1"), null), (null, backward), (null, null));

        Assert.Equal([new ScoreEndingBracket(0, 1, "1.", HasRightHook: false)], ScoreEndingBracket.Find(score));
    }

    [Fact]
    public void Find_EndIsMissingBeforeTheNextEnding_EndsTheMeasureBeforeIt()
    {
        var score = CreateScore(
            (Start("1"), null),
            (null, null),
            (Start("2"), End(ScoreEndingType.Stop, "2")));

        Assert.Equal(
            [
                new ScoreEndingBracket(0, 1, "1.", HasRightHook: false),
                new ScoreEndingBracket(2, 2, "2.", HasRightHook: true),
            ],
            ScoreEndingBracket.Find(score));
    }

    [Fact]
    public void Find_EndIsMissingBeforeAForwardRepeat_EndsTheMeasureBeforeIt()
    {
        var score = CreateScore((Start("2"), null), (null, null), (forward, null));

        Assert.Equal([new ScoreEndingBracket(0, 1, "2.", HasRightHook: false)], ScoreEndingBracket.Find(score));
    }

    [Fact]
    public void Find_EndIsMissing_EndsWithTheScore()
    {
        var score = CreateScore((null, null), (Start("2"), null), (null, null));

        Assert.Equal([new ScoreEndingBracket(1, 2, "2.", HasRightHook: false)], ScoreEndingBracket.Find(score));
    }

    [Fact]
    public void Find_EndComesAfterTheBackwardRepeatThatClosedTheBracket_BelongsToNoBracket()
    {
        var score = CreateScore(
            (Start("1"), backward),
            (null, End(ScoreEndingType.Stop, "1")),
            (null, null));

        Assert.Equal([new ScoreEndingBracket(0, 0, "1.", HasRightHook: false)], ScoreEndingBracket.Find(score));
    }

    [Fact]
    public void Find_EndWithoutAStart_ReturnsNothing()
    {
        var score = CreateScore(
            (null, End(ScoreEndingType.Stop, "1")),
            (null, End(ScoreEndingType.Discontinue, "2")));

        Assert.Empty(ScoreEndingBracket.Find(score));
    }

    [Fact]
    public void Find_EndsStoredOnTheWrongBarline_AreIgnored()
    {
        var score = CreateScore(
            (Start("1"), null),
            (End(ScoreEndingType.Stop, "1"), Start("2")),
            (null, null));

        Assert.Equal([new ScoreEndingBracket(0, 2, "1.", HasRightHook: false)], ScoreEndingBracket.Find(score));
    }

    [Theory]
    [InlineData("1", "1.")]
    [InlineData("2", "2.")]
    [InlineData("1, 2", "1., 2.")]
    [InlineData("1,2,3", "1., 2., 3.")]
    [InlineData(" 1 ", "1.")]
    [InlineData("1,", "1.")]
    [InlineData("", "")]
    [InlineData(" ", "")]
    public void Find_EndingNumbers_AreShownAsSaved(string numbers, string label)
    {
        var score = CreateScore((Start(numbers), End(ScoreEndingType.Stop, numbers)));

        Assert.Equal(label, Assert.Single(ScoreEndingBracket.Find(score)).Label);
    }

    [Fact]
    public void Find_SecondEndingIsStoredAsTheFirst_KeepsTheSavedNumber()
    {
        var score = CreateScore(
            (Start("1"), End(ScoreEndingType.Stop, "1", ScoreRepeatDirection.Backward)),
            (Start("1"), End(ScoreEndingType.Discontinue, "1")));

        Assert.Equal(["1.", "1."], ScoreEndingBracket.Find(score).Select(bracket => bracket.Label));
    }

    [Fact]
    public void Find_ReferenceStructure_ReturnsItsSixBrackets()
    {
        // "I Hope You Die": measure numbers count from 1, as printed, and the recognized file opens measure 41 with a
        // "final" style.
        var barlines = new (ScoreBarline? Left, ScoreBarline? Right)[68];
        foreach (int measure in new[] { 11, 18, 37, 42, 54, 59 })
        {
            barlines[measure - 1].Left = forward;
        }

        foreach (int measure in new[] { 21, 45, 62 })
        {
            barlines[measure - 1].Right = backward;
        }

        foreach (int measure in new[] { 14, 40, 57 })
        {
            barlines[measure - 1] = (Start("1"), End(ScoreEndingType.Stop, "1", ScoreRepeatDirection.Backward));
            barlines[measure] = (Start("2"), End(ScoreEndingType.Discontinue, "2"));
        }

        barlines[40].Left = Start("2") with { Style = ScoreBarlineStyle.Final };

        IReadOnlyList<ScoreEndingBracket> brackets = ScoreEndingBracket.Find(CreateScore(barlines));

        Assert.Equal(
            [(14, "1.", true), (15, "2.", false), (40, "1.", true), (41, "2.", false), (57, "1.", true), (58, "2.", false)],
            brackets.Select(bracket => (bracket.FirstMeasure + 1, bracket.Label, bracket.HasRightHook)));
        Assert.All(brackets, bracket => Assert.Equal(bracket.FirstMeasure, bracket.LastMeasure));
    }

    [Fact]
    public void Find_ScoreWithoutEndings_ReturnsNothing() =>
        Assert.Empty(ScoreEndingBracket.Find(CreateScore((forward, null), (null, backward))));
}
