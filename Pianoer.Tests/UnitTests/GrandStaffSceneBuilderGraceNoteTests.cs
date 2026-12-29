using Pianoer.Music;
using Pianoer.Rendering;
using Pianoer.Web.Rendering;

namespace Pianoer.Tests.UnitTests;

// Grace notes stand small before their main note. The scene says what they look like and which head they stand before;
// canvas.js puts them side by side, in staff spaces.
public sealed partial class GrandStaffSceneBuilderTests
{
    private const double GraceStemLength = 2.1;

    private static ScoreGraceNote Grace(
        NoteLetter letter, int octave, double beat, int denominator = 16, int alter = 0, Staff staff = Staff.Treble) =>
        new(new Pitch(letter, alter, octave), new NoteValue(denominator), beat, staff);

    private static ScoreGraceNote WithBeams(ScoreGraceNote note, ScoreBeamKind kind) =>
        note with { Beams = [new ScoreBeam(1, kind), new ScoreBeam(2, kind)] };

    private static ScoreNote MainNote(NoteLetter letter, int octave, double beat, Staff staff = Staff.Treble) =>
        new(new Pitch(letter, 0, octave), new NoteValue(4), 0, beat, staff);

    private static GrandStaffScene GraceScene(IReadOnlyList<ScoreNote> notes, params ScoreGraceNote[] graceNotes) =>
        GrandStaffSceneBuilder.BuildScore(
            DirectionScore(new ScoreMeasure(notes, []) { GraceNotes = graceNotes }), firstVisibleMeasure: 0, visibleMeasureCount: 1);

    [Fact]
    public void BuildScore_GraceNoteWithASlash_StandsBeforeItsMainNoteWithItsStemUp()
    {
        var scene = GraceScene(
            [MainNote(NoteLetter.C, 5, 0), MainNote(NoteLetter.E, 5, 1)],
            Grace(NoteLetter.F, 5, 1, denominator: 8) with { HasSlash = true });

        GrandStaffGraceGroup group = Assert.Single(scene.GraceGroups);
        GrandStaffGraceChord chord = Assert.Single(group.Chords);
        GrandStaffGraceHead head = Assert.Single(chord.Heads);
        Assert.Equal(scene.Notes[1].X, group.AnchorX);
        Assert.False(group.IsBeforeBarline);
        Assert.True(chord.HasSlash);
        Assert.Equal((1, false), (chord.StrokeCount, chord.IsBeamedToNext));
        Assert.Equal(StemDirection.Up, chord.StemDirection);
        // F5 is half a staff space over E5.
        Assert.Equal(0.5, (head.Y - scene.Notes[1].Y) / StaffSpaceOf(scene), precision: 5);
        Assert.Equal(GraceStemLength, (chord.StemEndY - head.Y) / StaffSpaceOf(scene), precision: 5);
        // It is no note of the score: it has no address, name or moment.
        Assert.Equal(2, scene.Notes.Count);
    }

    [Fact]
    public void BuildScore_BeamedGraceNotes_ShareABeamThatKeepsEveryStemLongEnough()
    {
        var scene = GraceScene(
            [MainNote(NoteLetter.F, 5, 1)],
            WithBeams(Grace(NoteLetter.E, 5, 1), ScoreBeamKind.Begin),
            WithBeams(Grace(NoteLetter.F, 5, 1), ScoreBeamKind.Continue),
            WithBeams(Grace(NoteLetter.G, 5, 1), ScoreBeamKind.End) with { HasSlash = true });

        IReadOnlyList<GrandStaffGraceChord> chords = Assert.Single(scene.GraceGroups).Chords;
        double[] stemLengths = [.. chords.Select(chord => (chord.StemEndY - chord.Heads[0].Y) / StaffSpaceOf(scene))];
        double rise = (chords[2].StemEndY - chords[0].StemEndY) / StaffSpaceOf(scene);
        Assert.Equal([true, true, false], chords.Select(chord => chord.IsBeamedToNext));
        Assert.All(chords, chord => Assert.Equal(2, chord.StrokeCount));
        Assert.Equal([true, false, false], chords.Select(chord => chord.HasSlash));
        Assert.Equal(GraceStemLength, stemLengths.Min(), precision: 5);
        Assert.InRange(rise, 0.1, 0.4);
    }

    [Fact]
    public void BuildScore_GraceNotesOfAFileWithoutBeams_AreBeamedTogether()
    {
        var scene = GraceScene([MainNote(NoteLetter.A, 5, 1)], Grace(NoteLetter.F, 5, 1), Grace(NoteLetter.G, 5, 1));

        Assert.Equal([true, false], Assert.Single(scene.GraceGroups).Chords.Select(chord => chord.IsBeamedToNext));
    }

    [Fact]
    public void BuildScore_GraceNotesWithAWrittenBreakBetweenTheirBeams_KeepIt()
    {
        var scene = GraceScene(
            [MainNote(NoteLetter.A, 5, 1)],
            Grace(NoteLetter.D, 5, 1, denominator: 8),
            WithBeams(Grace(NoteLetter.F, 5, 1), ScoreBeamKind.Begin),
            WithBeams(Grace(NoteLetter.G, 5, 1), ScoreBeamKind.End));

        Assert.Equal([false, true, false], Assert.Single(scene.GraceGroups).Chords.Select(chord => chord.IsBeamedToNext));
    }

    [Fact]
    public void BuildScore_GraceChord_HasOneStemAndItsSecondOnTheOtherSideOfIt()
    {
        var scene = GraceScene(
            [MainNote(NoteLetter.G, 4, 1)],
            Grace(NoteLetter.E, 4, 1),
            Grace(NoteLetter.F, 4, 1, alter: 1) with { IsChordContinuation = true },
            Grace(NoteLetter.C, 5, 1, alter: 1) with { IsChordContinuation = true });

        GrandStaffGraceChord chord = Assert.Single(Assert.Single(scene.GraceGroups).Chords);
        Assert.Equal([false, true, false], chord.Heads.Select(head => head.IsDisplaced));
        Assert.Equal([null, "♯", "♯"], chord.Heads.Select(head => head.Accidental));
        Assert.Equal(GraceStemLength, (chord.StemEndY - chord.Heads[2].Y) / StaffSpaceOf(scene), precision: 5);
    }

    [Fact]
    public void BuildScore_GraceNoteWithAWrittenAccidental_ShowsItEvenWhenTheKeyHasIt()
    {
        var scene = GraceScene(
            [MainNote(NoteLetter.E, 5, 1)], Grace(NoteLetter.E, 5, 1) with { Accidental = ScoreAccidental.Natural });

        Assert.Equal("♮", Assert.Single(Assert.Single(Assert.Single(scene.GraceGroups).Chords).Heads).Accidental);
    }

    [Fact]
    public void BuildScore_GraceNoteOverTheStaff_HasItsLedgerLines()
    {
        var scene = GraceScene([MainNote(NoteLetter.A, 5, 1)], Grace(NoteLetter.C, 6, 1));

        GrandStaffGraceChord chord = Assert.Single(Assert.Single(scene.GraceGroups).Chords);
        Assert.Equal(2, chord.LedgerLineYs.Count);
        Assert.Contains(chord.LedgerLineYs, y => Math.Abs(y - chord.Heads[0].Y) < 1e-6);
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("2", -1)]
    public void BuildScore_GraceNoteOfOneOfTwoVoices_PointsWhereItsVoiceDoes(string voice, int side)
    {
        var scene = GraceScene(
            [
                MainNote(NoteLetter.C, 5, 1) with { Voice = "1", StemDirection = ScoreStemDirection.Up },
                MainNote(NoteLetter.E, 4, 1) with { Voice = "2", StemDirection = ScoreStemDirection.Down },
            ],
            Grace(NoteLetter.A, 4, 1) with { Voice = voice });

        GrandStaffGraceChord chord = Assert.Single(Assert.Single(scene.GraceGroups).Chords);
        Assert.Equal(side, Math.Sign(chord.StemEndY - chord.Heads[0].Y));
    }

    [Fact]
    public void BuildScore_GraceNoteWithAWrittenStemDirection_KeepsIt()
    {
        var scene = GraceScene(
            [MainNote(NoteLetter.C, 5, 1)], Grace(NoteLetter.D, 5, 1) with { StemDirection = ScoreStemDirection.Down });

        Assert.Equal(StemDirection.Down, Assert.Single(Assert.Single(scene.GraceGroups).Chords).StemDirection);
    }

    [Fact]
    public void BuildScore_GraceNotesAtTheMeasuresEnd_StandBeforeItsBarline()
    {
        var scene = GraceScene([MainNote(NoteLetter.C, 5, 0)], Grace(NoteLetter.D, 5, 4), Grace(NoteLetter.C, 5, 4));

        GrandStaffGraceGroup group = Assert.Single(scene.GraceGroups);
        Assert.True(group.IsBeforeBarline);
        Assert.Equal(scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Barline).Max(line => line.X0), group.AnchorX, precision: 5);
    }

    [Fact]
    public void BuildScore_GraceNoteOfABassNoteDrawnOnTheTrebleStaff_StandsOnThatStaff()
    {
        // A left hand up here is drawn on the treble staff.
        var scene = GraceScene(
            [MainNote(NoteLetter.C, 5, 0), MainNote(NoteLetter.G, 4, 1, Staff.Bass)],
            Grace(NoteLetter.G, 4, 1, staff: Staff.Bass));

        Assert.Equal(scene.Notes[1].Y, Assert.Single(Assert.Single(scene.GraceGroups).Chords).Heads[0].Y, precision: 6);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void BuildScore_GraceNotes_MakeRoomBeforeTheirMainNoteInANarrowRow(double beat)
    {
        ScoreNote[] notes =
        [
            .. Enumerable.Range(0, 8).Select(index => MainNote(NoteLetter.C, 5, index / 2.0) with { NoteValue = new NoteValue(8) }),
        ];
        ScoreGraceNote[] graceNotes = [Grace(NoteLetter.A, 4, beat), Grace(NoteLetter.B, 4, beat), Grace(NoteLetter.D, 5, beat)];
        GrandStaffScene Build(ScoreGraceNote[] graces) => GrandStaffSceneBuilder.BuildScore(
            DirectionScore([.. Enumerable.Range(0, 5).Select(measure => new ScoreMeasure(
                [.. notes.Select(note => note with { MeasureIndex = measure })], []) { GraceNotes = measure == 0 ? graces : [] })]),
            firstVisibleMeasure: 0);
        double GapBefore(GrandStaffScene scene) => beat == 0
            ? scene.Notes[0].X - GrandStaffLayout.ScoreX0
            : scene.Notes[(int)(beat * 2)].X - scene.Notes[(int)(beat * 2) - 1].X;

        double without = GapBefore(Build([]));
        double with = GapBefore(Build(graceNotes));

        Assert.True(with > without + 0.01, $"{with} after {without}");
        Assert.True(with > 0.075, $"{with}");
    }

    [Fact]
    public void BuildScore_GraceNotesUnderAHighFit_KeepTheirPlaceOnTheStaff()
    {
        var scene = GraceScene(
            [MainNote(NoteLetter.C, 8, 1), MainNote(NoteLetter.A, 0, 1, Staff.Bass)], Grace(NoteLetter.C, 8, 1));

        GrandStaffGraceChord chord = Assert.Single(Assert.Single(scene.GraceGroups).Chords);
        Assert.True(scene.VerticalFitScale < 1);
        Assert.Equal(scene.Notes[0].Y, chord.Heads[0].Y, precision: 6);
        Assert.Contains(chord.LedgerLineYs, y => Math.Abs(y - chord.Heads[0].Y) < 1e-6);
        Assert.Equal(GraceStemLength, (chord.StemEndY - chord.Heads[0].Y) / StaffSpaceOf(scene), precision: 5);
    }

    [Fact]
    public void BuildScore_HighGraceNote_LiftsTheFingeringOverItself()
    {
        ScoreNote fingered = MainNote(NoteLetter.C, 5, 1) with { Fingering = new ScoreFingering(2) };

        double without = Assert.Single(GraceScene([fingered]).Notes).FingeringY!.Value;
        GrandStaffScene scene = GraceScene([fingered], Grace(NoteLetter.C, 6, 1));

        Assert.True(Assert.Single(scene.Notes).FingeringY > without);
        Assert.True(Assert.Single(scene.Notes).FingeringY > Assert.Single(scene.GraceGroups).Chords[0].StemEndY);
    }

    [Fact]
    public void BuildScore_SlurFromAGraceNoteToItsMainNote_BendsAwayFromTheGraceNotesStem()
    {
        var scene = GraceScene(
            [MainNote(NoteLetter.C, 5, 0), MainNote(NoteLetter.F, 5, 1) with { Slur = new ScoreSlur(false, 1) }],
            WithBeams(Grace(NoteLetter.D, 5, 1), ScoreBeamKind.Begin) with { Slur = new ScoreSlur(true, 1) },
            WithBeams(Grace(NoteLetter.E, 5, 1), ScoreBeamKind.End));

        GrandStaffSlur slur = Assert.Single(scene.Slurs);
        Assert.Equal(StemDirection.Down, slur.CurveDirection);
        Assert.Equal(new GrandStaffGraceSlurEnd(Group: 0, Chord: 0, IsAtItsMainNote: true), slur.StartGrace);
        Assert.Null(slur.StopGrace);
        Assert.Equal(scene.GraceGroups[0].Chords[0].Heads[0].Y, slur.Y0, precision: 6);
        Assert.Equal((scene.Notes[1].X, scene.Notes[1].Y), (slur.X1, slur.Y1));
    }

    [Fact]
    public void BuildScore_SlurFromAGraceNoteOverAPhrase_KeepsThePhrasesSideAndClearsTheStem()
    {
        var scene = GraceScene(
            [MainNote(NoteLetter.C, 5, 0), MainNote(NoteLetter.F, 5, 1), MainNote(NoteLetter.G, 5, 2) with { Slur = new ScoreSlur(false, 1) }],
            Grace(NoteLetter.D, 5, 1) with { Slur = new ScoreSlur(true, 1) });

        GrandStaffSlur slur = Assert.Single(scene.Slurs);
        Assert.Equal(StemDirection.Up, slur.CurveDirection);
        Assert.Equal(new GrandStaffGraceSlurEnd(0, 0, IsAtItsMainNote: false), slur.StartGrace);
        Assert.Equal(scene.GraceGroups[0].Chords[0].StemEndY, slur.Y0, precision: 6);
    }

    [Fact]
    public void BuildScore_SlurOntoAGraceNoteBeforeTheBarline_EndsThere()
    {
        var scene = GraceScene(
            [MainNote(NoteLetter.C, 5, 0) with { Slur = new ScoreSlur(true, 1) }],
            Grace(NoteLetter.D, 5, 4),
            Grace(NoteLetter.C, 5, 4) with { Slur = new ScoreSlur(false, 1) });

        GrandStaffSlur slur = Assert.Single(scene.Slurs);
        Assert.Null(slur.StartGrace);
        Assert.Equal((0, 1), (slur.StopGrace!.Group, slur.StopGrace.Chord));
    }
}
