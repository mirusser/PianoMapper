using PianoMapper.Music;
using PianoMapper.Rendering;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

public class GrandStaffTiePlacementTests
{
    private const double StartX = -0.2;
    private const double EndX = 0.2;
    private const double EdgeX = 0.96;

    private static readonly double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble);

    [Theory]
    [InlineData(NoteLetter.D, 4, StemDirection.Down)] // Below the staff.
    [InlineData(NoteLetter.E, 4, StemDirection.Down)] // Bottom line.
    [InlineData(NoteLetter.A, 4, StemDirection.Down)] // Last space below the middle line.
    [InlineData(NoteLetter.B, 4, StemDirection.Up)] // Middle line.
    [InlineData(NoteLetter.D, 5, StemDirection.Up)] // Above the middle line.
    [InlineData(NoteLetter.A, 5, StemDirection.Up)] // Above the staff.
    public void Create_SingleNote_CurvesToTheSideOfTheMiddleLineItsNoteIsOn(
        NoteLetter letter,
        int octave,
        StemDirection expected)
    {
        Assert.Equal(expected, CreateSingle(new Pitch(letter, 0, octave)).CurveDirection);
    }

    [Fact]
    public void Create_StemsThatDisagree_CurvesToTheSideItsNoteIsOn()
    {
        // Measure 19 of "I Hope You Die": A4 ends a stem-down beam and is tied to one that starts a stem-up beam.
        GrandStaffTie tie = CreateSingle(new Pitch(NoteLetter.A, 0, 4), StemDirection.Down, StemDirection.Up);

        Assert.Equal(StemDirection.Down, tie.CurveDirection);
    }

    [Fact]
    public void Create_StemsThatAgree_CurvesAwayFromThem()
    {
        // Two C5s beamed with lower notes: both stems point up, through the side the notes themselves are on.
        GrandStaffTie tie = CreateSingle(new Pitch(NoteLetter.C, 0, 5), StemDirection.Up, StemDirection.Up);

        Assert.Equal(StemDirection.Down, tie.CurveDirection);
    }

    [Theory]
    [InlineData(NoteLetter.E, 4)]
    [InlineData(NoteLetter.F, 4)]
    [InlineData(NoteLetter.G, 4)]
    [InlineData(NoteLetter.A, 4)]
    [InlineData(NoteLetter.B, 4)]
    [InlineData(NoteLetter.C, 5)]
    [InlineData(NoteLetter.D, 5)]
    [InlineData(NoteLetter.E, 5)]
    [InlineData(NoteLetter.F, 5)]
    public void Create_SingleNote_StandsClearOfTheHeadsAndTheStaffLines(NoteLetter letter, int octave)
    {
        // The head's ink ends 0.44 staff space from its centre. The arc is about 0.3 to 0.45 high, so its body (the part a
        // reader sees) must not lie along a staff line, where it would look like a thick piece of that line.
        GrandStaffTie tie = CreateSingle(new Pitch(letter, 0, octave));

        Assert.True(tie.TipOffsetInStaffSpaces >= 0.7, $"{tie.TipOffsetInStaffSpaces} from the head's centre");
        double sign = tie.CurveDirection == StemDirection.Up ? 1 : -1;
        foreach (double arcHeight in new[] { 0.3, 0.45 })
        {
            double bodyY = tie.Y0 + (sign * (tie.TipOffsetInStaffSpaces + arcHeight) * staffSpace);
            double distanceToLine = GrandStaffLayout.TrebleLineYs
                .Min(line => Math.Abs(GrandStaffLayout.SeparateStaffY(line, Staff.Treble) - bodyY)) / staffSpace;
            Assert.True(distanceToLine >= 0.25, $"The arc's body is {distanceToLine:F2} staff space from a staff line.");
        }
    }

    [Fact]
    public void Create_SingleNote_ReachesOverBothHeads()
    {
        GrandStaffTie tie = CreateSingle(new Pitch(NoteLetter.A, 0, 4));

        // Half a head is 0.6 staff space wide: an end further in than that would be beside the head.
        Assert.InRange(tie.StartInsetInStaffSpaces, 0, 0.3);
        Assert.InRange(tie.EndInsetInStaffSpaces, 0, 0.3);
    }

    [Theory]
    // Measure 48: C5 with its stem up is tied to C5 with its stem down, over the notes. Only the first stem is in the way.
    [InlineData(NoteLetter.C, 5, true, false)]
    // The mirror image under the notes: the second note's stem hangs from the side of its head the tie arrives at.
    [InlineData(NoteLetter.A, 4, false, true)]
    public void Create_StemOnTheTiesSide_StopsShortOfThatStem(
        NoteLetter letter,
        int octave,
        bool isStartShortened,
        bool isEndShortened)
    {
        GrandStaffTie tie = CreateSingle(new Pitch(letter, 0, octave), StemDirection.Up, StemDirection.Down);

        // A stem stands 0.5 staff space from its head's centre.
        Assert.Equal(isStartShortened, tie.StartInsetInStaffSpaces > 0.5);
        Assert.Equal(isEndShortened, tie.EndInsetInStaffSpaces > 0.5);
    }

    [Theory]
    [InlineData(1, true)] // The chord's stem, drawn from its lower head, runs on past the upper one.
    [InlineData(5, false)] // Another voice's stem, which ends below the tied note.
    public void Create_StemOfALowerNote_IsInTheWayOnlyIfItReachesTheTiedNote(
        double staffSpacesBelow,
        bool isInTheWay)
    {
        GrandStaffTieNotehead start = Notehead(new Pitch(NoteLetter.G, 0, 5), StartX, StemDirection.Up, hasStem: false);
        GrandStaffTieNotehead end = Notehead(new Pitch(NoteLetter.G, 0, 5), EndX, StemDirection.Up, hasStem: false);
        double lowerY = start.Y - (staffSpacesBelow * staffSpace);
        GrandStaffTieNotehead lower = start with { Y = lowerY, StemEndY = lowerY + GrandStaffLayout.StemLength };

        GrandStaffTie tie = GrandStaffTiePlacement.Create(start, end, EdgeX, isActive: false, [start, end, lower]);

        Assert.Equal(StemDirection.Up, tie.CurveDirection);
        Assert.Equal(isInTheWay, tie.StartInsetInStaffSpaces > 0.5);
    }

    [Fact]
    public void Create_ChordOfThirds_CurvesOutwardsWithOnlyTheOuterTiesClearOfTheHeads()
    {
        // Measure 67: whole notes C4, E4 and G4.
        Pitch[] chord = [new(NoteLetter.C, 0, 4), new(NoteLetter.E, 0, 4), new(NoteLetter.G, 0, 4)];

        GrandStaffTie[] ties = CreateChord(Staff.Treble, chord);

        Assert.Equal(
            [StemDirection.Down, StemDirection.Down, StemDirection.Up],
            ties.Select(tie => tie.CurveDirection));
        // E4's tie curves down towards C4's head, so it stays beside the heads.
        Assert.Equal([true, false, true], ties.Select(tie => tie.TipOffsetInStaffSpaces >= 0.7));
        Assert.True(ties[1].StartInsetInStaffSpaces > 0.6);
        Assert.True(ties[1].EndInsetInStaffSpaces > 0.6);
    }

    [Fact]
    public void Create_ChordOfWholeNotes_StartsItsInnerTieRightOfTheWiderHead()
    {
        // A whole note's head ends 1.035 staff space right of its column, and starts where the others do on the left.
        GrandStaffTieNotehead WholeNote(NoteLetter letter, double x) =>
            Notehead(new Pitch(letter, 0, 4), x, StemDirection.Up, hasStem: false) with { IsWhole = true };
        GrandStaffTieNotehead[] all =
        [
            .. new[] { NoteLetter.C, NoteLetter.E, NoteLetter.G }.SelectMany(letter =>
                new[] { WholeNote(letter, StartX), WholeNote(letter, EndX) }),
        ];

        GrandStaffTie inner = GrandStaffTiePlacement.Create(all[2], all[3], EdgeX, isActive: false, all);
        GrandStaffTie outer = GrandStaffTiePlacement.Create(all[4], all[5], EdgeX, isActive: false, all);

        Assert.InRange(inner.StartInsetInStaffSpaces, 1.1, 1.4);
        Assert.InRange(inner.EndInsetInStaffSpaces, 0.7, 1);
        Assert.InRange(outer.StartInsetInStaffSpaces, 0, 0.3);
    }

    [Theory]
    [InlineData(NoteLetter.C, NoteLetter.E, NoteLetter.G, 3, Staff.Bass)] // E3 is in a space.
    [InlineData(NoteLetter.F, NoteLetter.A, NoteLetter.C, 4, Staff.Treble)] // A4 is in a space.
    [InlineData(NoteLetter.C, NoteLetter.E, NoteLetter.G, 4, Staff.Treble)] // E4 is on a line.
    public void Create_InnerNoteOfAChord_KeepsItsArcOffTheStaffLines(
        NoteLetter lower,
        NoteLetter middle,
        NoteLetter upper,
        int octave,
        Staff staff)
    {
        int upperOctave = upper == NoteLetter.C ? octave + 1 : octave;

        GrandStaffTie tie = CreateChord(
            staff,
            [new(lower, 0, octave), new(middle, 0, octave), new(upper, 0, upperOctave)])[1];

        double sign = tie.CurveDirection == StemDirection.Up ? 1 : -1;
        IReadOnlyList<float> staffLineYs = staff == Staff.Treble ? GrandStaffLayout.TrebleLineYs : GrandStaffLayout.BassLineYs;
        foreach (double arcHeight in new[] { 0.3, 0.45 })
        {
            double bodyY = tie.Y0 + (sign * (tie.TipOffsetInStaffSpaces + arcHeight) * staffSpace);
            double distanceToLine = staffLineYs
                .Min(line => Math.Abs(GrandStaffLayout.SeparateStaffY(line, staff) - bodyY)) / staffSpace;
            Assert.True(distanceToLine >= 0.25 - 1e-6, $"The arc's body is {distanceToLine:F2} staff space from a staff line.");
        }
    }

    [Fact]
    public void Create_MiddleNoteOfAChord_CurvesToTheSideItIsOn()
    {
        // Measure 67's bass chord: E3 is above the bass staff's middle line, where E4 is below the treble's.
        Pitch[] chord = [new(NoteLetter.C, 0, 3), new(NoteLetter.E, 0, 3), new(NoteLetter.G, 0, 3)];

        GrandStaffTie[] ties = CreateChord(Staff.Bass, chord);

        Assert.Equal(
            [StemDirection.Down, StemDirection.Up, StemDirection.Up],
            ties.Select(tie => tie.CurveDirection));
    }

    [Fact]
    public void Create_UntiedChordNoteInTheWay_CurvesAwayFromIt()
    {
        GrandStaffTieNotehead start = Notehead(new Pitch(NoteLetter.G, 0, 4), StartX, StemDirection.Up);
        GrandStaffTieNotehead end = Notehead(new Pitch(NoteLetter.G, 0, 4), EndX, StemDirection.Up);
        GrandStaffTieNotehead untied = Notehead(new Pitch(NoteLetter.E, 0, 4), EndX, StemDirection.Up);

        GrandStaffTie tie = GrandStaffTiePlacement.Create(start, end, EdgeX, isActive: false, [start, end, untied]);

        Assert.Equal(StemDirection.Up, tie.CurveDirection);
    }

    [Fact]
    public void Create_NotesOfAnotherOnset_DoNotCountAsAChord()
    {
        GrandStaffTieNotehead start = Notehead(new Pitch(NoteLetter.A, 0, 4), StartX, StemDirection.Up);
        GrandStaffTieNotehead end = Notehead(new Pitch(NoteLetter.A, 0, 4), EndX, StemDirection.Up);
        // A neighbouring sixteenth of a five-measure window is about 0.0164 scene units away.
        GrandStaffTieNotehead neighbour = Notehead(new Pitch(NoteLetter.G, 0, 4), StartX - 0.0164, StemDirection.Up);

        GrandStaffTie tie = GrandStaffTiePlacement.Create(start, end, EdgeX, isActive: false, [neighbour, start, end]);

        Assert.Equal(StemDirection.Down, tie.CurveDirection);
        Assert.True(tie.TipOffsetInStaffSpaces >= 0.7);
    }

    [Fact]
    public void Create_OtherStaffAtTheSameOnset_DoesNotAffectTheTie()
    {
        var pitch = new Pitch(NoteLetter.G, 0, 4);
        GrandStaffTieNotehead start = Notehead(pitch, StartX, StemDirection.Up);
        GrandStaffTieNotehead end = Notehead(pitch, EndX, StemDirection.Up);
        GrandStaffTieNotehead bass = Notehead(new Pitch(NoteLetter.E, 0, 3), StartX, StemDirection.Up, staff: Staff.Bass);

        GrandStaffTie alone = GrandStaffTiePlacement.Create(start, end, EdgeX, isActive: false, [start, end]);
        GrandStaffTie overBass = GrandStaffTiePlacement.Create(start, end, EdgeX, isActive: false, [start, end, bass]);

        Assert.Equal(alone, overBass);
    }

    [Fact]
    public void Create_DisplacedSecond_StillCountsAsTheSameChord()
    {
        // A chord's second sits on the other side of the stem, so its head is drawn away from the onset it belongs to.
        GrandStaffTieNotehead lower = Notehead(new Pitch(NoteLetter.A, 0, 4), StartX, StemDirection.Up);
        GrandStaffTieNotehead upper = Notehead(new Pitch(NoteLetter.B, 0, 4), StartX, StemDirection.Up)
            with { X = StartX + 0.016 };

        GrandStaffTie tie = GrandStaffTiePlacement.Create(lower, null, EdgeX, isActive: false, [lower, upper]);

        Assert.Equal(StemDirection.Down, tie.CurveDirection);
    }

    [Fact]
    public void Create_TieThatLeavesTheRow_RunsToTheEdgeWithoutAGap()
    {
        GrandStaffTieNotehead start = Notehead(new Pitch(NoteLetter.A, 0, 4), StartX, StemDirection.Up);

        GrandStaffTie tie = GrandStaffTiePlacement.Create(start, null, EdgeX, isActive: true, [start]);

        Assert.Equal((StartX, EdgeX), (tie.X0, tie.X1));
        Assert.Equal(0, tie.EndInsetInStaffSpaces);
        Assert.True(tie.IsActive);
    }

    [Fact]
    public void Create_TieThatArrivesFromThePreviousRow_StartsAtTheEdgeWithoutAGap()
    {
        GrandStaffTieNotehead end = Notehead(new Pitch(NoteLetter.A, 0, 4), EndX, StemDirection.Up);

        GrandStaffTie tie = GrandStaffTiePlacement.Create(null, end, -0.58, isActive: false, [end]);

        Assert.Equal((-0.58, EndX), (tie.X0, tie.X1));
        Assert.Equal(0, tie.StartInsetInStaffSpaces);
    }

    [Fact]
    public void Create_HalvesOfATieAcrossRowsWhoseStemsDisagree_CurveTheSameWay()
    {
        var pitch = new Pitch(NoteLetter.C, 0, 5);
        GrandStaffTieNotehead start = Notehead(pitch, StartX, StemDirection.Up);
        GrandStaffTieNotehead end = Notehead(pitch, EndX, StemDirection.Down);

        GrandStaffTie outgoing = GrandStaffTiePlacement.Create(start, null, EdgeX, isActive: false, [start]);
        GrandStaffTie incoming = GrandStaffTiePlacement.Create(null, end, -0.58, isActive: false, [end]);

        Assert.Equal(outgoing.CurveDirection, incoming.CurveDirection);
    }

    private static GrandStaffTie CreateSingle(
        Pitch pitch,
        StemDirection? startStem = null,
        StemDirection? endStem = null)
    {
        StemDirection ownStem = GrandStaffLayout.GetStemDirection(GrandStaffLayout.GetLivePosition(pitch));
        GrandStaffTieNotehead start = Notehead(pitch, StartX, startStem ?? ownStem);
        GrandStaffTieNotehead end = Notehead(pitch, EndX, endStem ?? ownStem);
        return GrandStaffTiePlacement.Create(start, end, EdgeX, isActive: false, [start, end]);
    }

    private static GrandStaffTie[] CreateChord(Staff staff, IReadOnlyList<Pitch> pitches)
    {
        GrandStaffTieNotehead[] HeadsAt(double x) => pitches
            .Select(pitch => Notehead(pitch, x, StemDirection.Up, hasStem: false, staff))
            .ToArray();
        GrandStaffTieNotehead[] starts = HeadsAt(StartX);
        GrandStaffTieNotehead[] ends = HeadsAt(EndX);
        GrandStaffTieNotehead[] all = [.. starts, .. ends];
        return starts
            .Zip(ends, (start, end) => GrandStaffTiePlacement.Create(start, end, EdgeX, isActive: false, all))
            .ToArray();
    }

    private static GrandStaffTieNotehead Notehead(
        Pitch pitch,
        double x,
        StemDirection stemDirection,
        bool hasStem = true,
        Staff staff = Staff.Treble)
    {
        double y = GrandStaffLayout.SeparateStaffY(GrandStaffLayout.GetLivePosition(pitch).Y, staff);
        double stemLength = stemDirection == StemDirection.Up ? GrandStaffLayout.StemLength : -GrandStaffLayout.StemLength;
        return new GrandStaffTieNotehead(x, y, OnsetX: x, staff, stemDirection, hasStem ? y + stemLength : null);
    }
}
