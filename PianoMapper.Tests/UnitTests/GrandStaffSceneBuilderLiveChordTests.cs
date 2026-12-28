using PianoMapper.Music;
using PianoMapper.Rendering;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

// Neighbouring notes of a chord played live: they stand on either side of one stem, as in scores.
public sealed partial class GrandStaffSceneBuilderTests
{
    [Fact]
    public void BuildLivePair_DenseAccidentalRun_KeepsAnchorsNearTheirOwnHeads()
    {
        // Sequential notes 10 ms apart can form an unbroken chain of nearby onsets. Their
        // accidentals must not all end up beside the first note in the measure.
        PerformedNote[] notes = [.. Enumerable.Range(0, 100).Select(index => PerformedNote.Completed(
            new Pitch(index % 2 == 0 ? NoteLetter.F : NoteLetter.A, 1, 4),
            TimeSpan.FromMilliseconds(index * 10), TimeSpan.FromMilliseconds(index * 10 + 5)))];
        var (upper, _) = GrandStaffSceneBuilder.BuildLivePair(notes, TimeSpan.FromSeconds(1.1));
        GrandStaffGlyph[] signs = [.. upper.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.Accidental)];

        Assert.Equal(100, signs.Length);
        Assert.True(signs.Select(glyph => glyph.AnchorX).Distinct().Count() > 10);
        Assert.InRange(signs[^1].NoteX!.Value - signs[^1].AnchorX!.Value, 0, GrandStaffTiePlacement.OnsetTolerance + 1e-6);
    }

    private const double LiveSecondDistance = 1.15;

    private static PerformedNote LiveChordNote(
        NoteLetter letter, double startMilliseconds, double? endMilliseconds = null, int octave = 5, int alter = 0) => new()
        {
            Pitch = new Pitch(letter, alter, octave),
            StartTime = TimeSpan.FromMilliseconds(1000 + startMilliseconds),
            ReleaseTime = endMilliseconds is { } end ? TimeSpan.FromMilliseconds(1000 + end) : null,
        };

    private static GrandStaffScene BuildLiveChord(params PerformedNote[] notes) =>
        GrandStaffSceneBuilder.Build(notes, TimeSpan.FromSeconds(1.6));

    private static GrandStaffNote LiveHead(GrandStaffScene scene, string label) =>
        Assert.Single(scene.Notes, note => note.Label == label);

    [Theory]
    [InlineData(0)]
    [InlineData(40)]
    [InlineData(80)]
    public void Build_HeldSecondUnderTheMiddleLine_PutsTheUpperHeadOnTheRight(double millisecondsLater)
    {
        GrandStaffScene scene = BuildLiveChord(
            LiveChordNote(NoteLetter.F, 0, octave: 4),
            LiveChordNote(NoteLetter.G, millisecondsLater, octave: 4));
        double alone = Assert.Single(BuildLiveChord(LiveChordNote(NoteLetter.F, 0, octave: 4)).Notes).X;

        GrandStaffHeadShift shift = Assert.Single(scene.HeadShifts);
        Assert.Equal(alone, LiveHead(scene, "F4").X, 6);
        Assert.Equal(shift.X, LiveHead(scene, "G4").X, 6);
        Assert.Equal(alone, shift.ColumnX, 6);
        Assert.True(shift.X > shift.ColumnX);
        Assert.Equal(LiveSecondDistance, shift.DistanceInStaffSpaces);
        Assert.All(scene.Notes, note => Assert.Equal(StemDirection.Up, note.StemDirection));
    }

    [Theory]
    [InlineData(0, 40)]
    [InlineData(40, 0)]
    public void Build_HeldSecondOverTheMiddleLine_PutsTheLowerHeadOnTheLeftWhicheverCameFirst(double lower, double upper)
    {
        GrandStaffScene scene = BuildLiveChord(LiveChordNote(NoteLetter.D, lower), LiveChordNote(NoteLetter.E, upper));
        double firstX = Assert.Single(BuildLiveChord(LiveChordNote(NoteLetter.D, 0)).Notes).X;

        GrandStaffHeadShift shift = Assert.Single(scene.HeadShifts);
        Assert.Equal(firstX, LiveHead(scene, "E5").X, 6);
        Assert.Equal(shift.X, LiveHead(scene, "D5").X, 6);
        Assert.Equal(-LiveSecondDistance, shift.DistanceInStaffSpaces);
    }

    [Fact]
    public void Build_FourHeldNeighbours_StandOnTheSidesOfTheStemInTurn()
    {
        GrandStaffScene scene = BuildLiveChord(
            LiveChordNote(NoteLetter.C, 30),
            LiveChordNote(NoteLetter.F, 0),
            LiveChordNote(NoteLetter.D, 20),
            LiveChordNote(NoteLetter.E, 10));

        double columnX = LiveHead(scene, "F5").X;
        Assert.Equal(columnX, LiveHead(scene, "D5").X, 6);
        Assert.True(LiveHead(scene, "E5").X < columnX);
        Assert.Equal(LiveHead(scene, "E5").X, LiveHead(scene, "C5").X, 6);
        Assert.Single(scene.HeadShifts);
    }

    [Theory]
    [InlineData(NoteLetter.G, 81, null)]
    [InlineData(NoteLetter.G, 60, 50.0)]
    [InlineData(NoteLetter.A, 40, null)]
    public void Build_HeldNotesThatAreNoSecond_StayWhereTheyWerePlayed(NoteLetter letter, double start, double? firstEnd)
    {
        PerformedNote first = LiveChordNote(NoteLetter.F, 0, firstEnd, octave: 4);
        PerformedNote second = LiveChordNote(letter, start, octave: 4);

        GrandStaffScene scene = BuildLiveChord(first, second);

        Assert.Empty(scene.HeadShifts);
        Assert.Equal(BuildLiveChord(first).Notes.Concat(BuildLiveChord(second).Notes), scene.Notes);
    }

    [Fact]
    public void Build_SecondThatWasLetGo_HasOneStemPastBothHeads()
    {
        // A4 on its own has a stem up, and B4 one down.
        GrandStaffScene scene = BuildLiveChord(
            LiveChordNote(NoteLetter.A, 0, 250, octave: 4),
            LiveChordNote(NoteLetter.B, 30, 240, octave: 4));

        GrandStaffNote owner = Assert.Single(scene.Notes, note => note.HasStem);
        GrandStaffNote other = Assert.Single(scene.Notes, note => !note.HasStem);
        Assert.Equal("A4", owner.Label);
        Assert.Equal(StemDirection.Up, owner.StemDirection);
        Assert.Equal(StemDirection.Up, other.StemDirection);
        Assert.Equal(1, owner.FlagCount);
        Assert.Equal(0, other.FlagCount);
        Assert.Null(other.StemEndY);
        Assert.Equal(
            GrandStaffLayout.StemLength * scene.VerticalFitScale, owner.StemEndY!.Value - other.Y, 6);
    }

    [Fact]
    public void Build_SecondOfAWholeNoteAndAShorterOne_KeepsTheShorterOneAtItsStem()
    {
        GrandStaffScene scene = GrandStaffSceneBuilder.Build(
            [LiveChordNote(NoteLetter.F, -1000, 1000, octave: 4), LiveChordNote(NoteLetter.G, -1000, -500, octave: 4)],
            TimeSpan.FromSeconds(2.5));

        GrandStaffNote whole = LiveHead(scene, "F4");
        GrandStaffNote quarter = LiveHead(scene, "G4");
        GrandStaffHeadShift shift = Assert.Single(scene.HeadShifts);
        Assert.True(whole.IsWhole);
        Assert.True(quarter.HasStem);
        Assert.Equal(shift.ColumnX, quarter.X, 6);
        Assert.Equal(shift.X, whole.X, 6);
    }

    [Fact]
    public void Build_SecondWithSharps_PutsBothSignsLeftOfItsLeftmostHead()
    {
        GrandStaffScene scene = BuildLiveChord(
            LiveChordNote(NoteLetter.C, 0, alter: 1),
            LiveChordNote(NoteLetter.D, 40, alter: 1));

        double leftmostX = LiveHead(scene, "C#5").X;
        GrandStaffGlyph[] signs = [.. scene.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.Accidental)];
        Assert.True(leftmostX < LiveHead(scene, "D#5").X);
        Assert.Equal(2, signs.Length);
        Assert.All(signs, sign => Assert.Equal(leftmostX, sign.AnchorX!.Value, 6));
        Assert.All(signs, sign => Assert.True(sign.X < leftmostX));
        Assert.Equal(2, signs.Select(sign => Math.Round(sign.X, 6)).Distinct().Count());
    }

    [Fact]
    public void Build_SecondOnLedgerLines_TakesTheLineOfTheMovedHeadAlong()
    {
        GrandStaffScene scene = BuildLiveChord(LiveChordNote(NoteLetter.A, 0), LiveChordNote(NoteLetter.B, 30));

        double[] centers =
        [
            .. scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Ledger)
                .Select(line => Math.Round((line.X0 + line.X1) / 2, 6)).Distinct().Order(),
        ];
        Assert.Equal([Math.Round(LiveHead(scene, "A5").X, 6), Math.Round(LiveHead(scene, "B5").X, 6)], centers);
    }

    [Fact]
    public void Build_SecondHeldOverABarline_StandsOnBothSidesOfTheStemInBothMeasures()
    {
        GrandStaffScene scene = GrandStaffSceneBuilder.Build(
            [LiveChordNote(NoteLetter.D, 0), LiveChordNote(NoteLetter.E, 40)],
            TimeSpan.FromSeconds(3));

        Assert.Equal(2, scene.HeadShifts.Count);
        Assert.Equal(4, scene.Notes.Count);
        foreach (GrandStaffHeadShift shift in scene.HeadShifts)
        {
            Assert.Single(scene.Notes, note => note.Label == "D5" && note.X == shift.X);
            Assert.Single(scene.Notes, note => note.Label == "E5" && note.X == shift.ColumnX);
        }

        Assert.Equal(2, scene.Ties.Count);
        Assert.All(scene.Ties, tie => Assert.True(tie.X0 < tie.X1));
    }

    [Fact]
    public void Build_NoteRightAfterASecond_LimitsHowFarItsHeadIsMoved()
    {
        GrandStaffScene scene = BuildLiveChord(
            LiveChordNote(NoteLetter.F, 0, 90, octave: 4),
            LiveChordNote(NoteLetter.G, 10, 90, octave: 4),
            LiveChordNote(NoteLetter.E, 120, octave: 4));

        GrandStaffHeadShift shift = Assert.Single(scene.HeadShifts);
        Assert.Equal(LiveHead(scene, "E4").X, shift.LimitX, 6);
        Assert.InRange(shift.X, shift.ColumnX, shift.LimitX);
    }

    [Fact]
    public void Build_SecondWithNames_LeavesTheStavesWhereTheyAre()
    {
        GrandStaffScene withSecond = BuildLiveChord(
            LiveChordNote(NoteLetter.F, 0, octave: 4), LiveChordNote(NoteLetter.G, 30, octave: 4));

        Assert.Equal(
            GrandStaffSceneBuilder.Build([], TimeSpan.FromSeconds(1.6)).Lines,
            withSecond.Lines);
    }

    [Fact]
    public void BuildLivePair_Second_MovesItsHeadInTheRowItIsIn()
    {
        var (upper, lower) = GrandStaffSceneBuilder.BuildLivePair(
            [LiveChordNote(NoteLetter.D, 0), LiveChordNote(NoteLetter.E, 0)],
            TimeSpan.FromSeconds(1),
            LiveRowsSignature,
            LiveRowsTempo,
            growsActiveNotesInBrowser: true);

        Assert.Single(upper.HeadShifts);
        Assert.Empty(lower.HeadShifts);
    }
}
