using PianoMapper.Music;
using PianoMapper.Rendering;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

public sealed class GrandStaffWrongKeysTests
{
    [Fact]
    public void BuildScoreOverlay_WrongKeyOnTheLineOfItsNote_StandsAtThatNotesColumnWithItsSign()
    {
        Score score = CreateScore(ParsePitch("D4"));
        ScoreNote written = score.Measures[0].Notes[0];
        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0);
        GrandStaffNote writtenHead = parts.Notes.Single(note => note.Address == new ScoreNoteAddress(0, 0));

        GrandStaffScoreOverlay overlay = BuildOverlay(score, parts, new WrongKeyPress(ParsePitch("D#4"), written, 0));

        GrandStaffWrongKey ghost = Assert.Single(overlay.WrongKeys);
        Assert.Equal(writtenHead.X, ghost.X, precision: 9);
        Assert.Equal(writtenHead.Y, ghost.Y, precision: 9);
        Assert.Equal("♯", ghost.Accidental);
        Assert.Empty(overlay.Notes);
    }

    [Fact]
    public void BuildScoreOverlay_WrongWhiteKey_StandsOnItsOwnLineOrSpaceWithoutASign()
    {
        Score score = CreateScore(ParsePitch("D4"));
        ScoreNote written = score.Measures[0].Notes[0];
        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0);
        StaffPlacement e4 = GrandStaffLayout.GetPosition(ParsePitch("E4"), Staff.Treble);

        GrandStaffWrongKey ghost = Assert.Single(
            BuildOverlay(score, parts, new WrongKeyPress(ParsePitch("E4"), written, 0)).WrongKeys);

        Assert.Equal(parts.VerticalFit.Map(GrandStaffLayout.SeparateStaffY(e4.Y, Staff.Treble)), ghost.Y, precision: 9);
        Assert.Null(ghost.Accidental);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void BuildScoreOverlay_WrongKey_SaysWhetherItsNoteHasAWholeNotesWiderHead(int denominator, bool isBesideWholeNote)
    {
        Score score = CreateScore(ParsePitch("D4"), denominator: denominator);
        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0);

        GrandStaffWrongKey ghost = Assert.Single(
            BuildOverlay(score, parts, new WrongKeyPress(ParsePitch("E4"), score.Measures[0].Notes[0], 0)).WrongKeys);

        Assert.Equal(isBesideWholeNote, ghost.IsBesideWholeNote);
    }

    [Fact]
    public void BuildScoreOverlay_WrongKeyBelowTheStaff_BringsItsLedgerLines()
    {
        Score score = CreateScore(ParsePitch("E4"));
        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0);

        GrandStaffWrongKey ghost = Assert.Single(
            BuildOverlay(score, parts, new WrongKeyPress(ParsePitch("A5"), score.Measures[0].Notes[0], 0)).WrongKeys);

        Assert.Single(ghost.LedgerLineYs);
    }

    [Fact]
    public void BuildScoreOverlay_WrongKeyOfANoteOutsideTheRow_IsLeftOut()
    {
        Score score = CreateScore(ParsePitch("D4"), measureCount: 2);
        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(
            score, firstVisibleMeasure: 0, visibleMeasureCount: 1);

        GrandStaffScoreOverlay overlay = GrandStaffSceneBuilder.BuildScoreOverlay(
            parts,
            score,
            firstVisibleMeasure: 0,
            cursorBeats: null,
            visibleMeasureCount: 1,
            wrongKeys: [new WrongKeyPress(ParsePitch("D#4"), score.Measures[1].Notes[0], 4)]);

        Assert.Same(GrandStaffScoreOverlay.Empty, overlay);
    }

    [Fact]
    public void WrongKey_RebuiltTheSame_IsEqual()
    {
        var first = new GrandStaffWrongKey(0.1, 0.2, "♯") { LedgerLineYs = [0.5] };
        var second = new GrandStaffWrongKey(0.1, 0.2, "♯") { LedgerLineYs = [0.5] };

        Assert.Equal(first, second);
    }

    private static GrandStaffScoreOverlay BuildOverlay(
        Score score,
        GrandStaffStaticScoreParts parts,
        params WrongKeyPress[] wrongKeys) =>
        GrandStaffSceneBuilder.BuildScoreOverlay(parts, score, firstVisibleMeasure: 0, cursorBeats: null, wrongKeys: wrongKeys);

    private static Pitch ParsePitch(string value) =>
        Pitch.TryParse(value, out Pitch pitch) ? pitch : throw new ArgumentException($"Not a pitch: {value}", nameof(value));

    // A note of the given pitch, a whole one by default, in each measure, in C major.
    private static Score CreateScore(Pitch pitch, int measureCount = 1, int denominator = 1) =>
        new(
            "wrong keys",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [.. Enumerable.Range(0, measureCount).Select(measure =>
                new ScoreMeasure([new ScoreNote(pitch, new NoteValue(denominator), measure, 0, Staff.Treble)], []))]);
}
