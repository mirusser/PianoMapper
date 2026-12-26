using PianoMapper.Music;
using PianoMapper.Rendering;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

// Tremolo strokes: on the stem of one note, or between the two notes that alternate.
public sealed partial class GrandStaffSceneBuilderTests
{
    private const double TremoloStrokeSpacing = 0.73;
    private const double TremoloStrokeHeight = 1.05;

    private static readonly NoteValue halfOfAPair = new(2, 0, 2, 1);

    private static ScoreNote TremoloNote(
        NoteLetter letter, int octave, NoteValue value, double beat, ScoreTremolo? tremolo, BeamState beam = BeamState.None) =>
        new(new Pitch(letter, 0, octave), value, 0, beat, Staff.Treble, BeamState: beam) { Tremolo = tremolo };

    private static GrandStaffScene TremoloScene(params ScoreNote[] notes) => GrandStaffSceneBuilder.BuildScore(
        DirectionScore(new ScoreMeasure(notes, [])), firstVisibleMeasure: 0, visibleMeasureCount: 1);

    private static ScoreTremolo Strokes(int marks, ScoreTremoloKind kind = ScoreTremoloKind.Single) => new(marks, kind);

    // From the middle of the strokes to the outer edge of the outermost one.
    private static double HalfStrokes(int marks) => (TremoloStrokeHeight + ((marks - 1) * TremoloStrokeSpacing)) / 2;

    [Theory]
    [InlineData(NoteLetter.G, 4, 1)]
    [InlineData(NoteLetter.G, 4, 3)]
    [InlineData(NoteLetter.F, 5, 4)]
    public void BuildScore_TremoloOnAStem_StandsBetweenTheHeadAndTheStemsEnd(NoteLetter letter, int octave, int marks)
    {
        var scene = TremoloScene(TremoloNote(letter, octave, new NoteValue(4), 0, Strokes(marks)));

        GrandStaffNote note = Assert.Single(scene.Notes);
        double staffSpace = StaffSpaceOf(scene);
        double sign = note.StemDirection == StemDirection.Up ? 1 : -1;
        double fromHead = sign * (note.Tremolo!.Y - note.Y) / staffSpace;
        double fromEnd = sign * (note.StemEndY!.Value - note.Tremolo.Y) / staffSpace;
        Assert.Equal(marks, note.Tremolo.Marks);
        Assert.True(fromHead - HalfStrokes(marks) >= 0.6, $"{fromHead}");
        Assert.True(fromEnd - HalfStrokes(marks) >= 0.15, $"{fromEnd}");
    }

    [Fact]
    public void BuildScore_TremoloThatFitsItsStem_LeavesTheStemAsItWas()
    {
        ScoreNote plain = TremoloNote(NoteLetter.G, 4, new NoteValue(4), 0, tremolo: null);

        double withoutTremolo = Assert.Single(TremoloScene(plain).Notes).StemEndY!.Value;
        double withTremolo = Assert.Single(TremoloScene(plain with { Tremolo = Strokes(3) }).Notes).StemEndY!.Value;

        Assert.Equal(withoutTremolo, withTremolo);
    }

    [Fact]
    public void BuildScore_TremoloOnAFlaggedNote_StandsClearOfItsFlag()
    {
        var scene = TremoloScene(TremoloNote(NoteLetter.G, 4, new NoteValue(8), 0, Strokes(2)));

        GrandStaffNote note = Assert.Single(scene.Notes);
        Assert.Equal(1, note.FlagCount);
        // The flag hangs 2.1 staff spaces down beside the stem before it curls back to it.
        Assert.True((note.StemEndY!.Value - note.Tremolo!.Y) / StaffSpaceOf(scene) >= 2.1 + HalfStrokes(2));
    }

    [Fact]
    public void BuildScore_TremoloUnderABeam_StandsBetweenTheHeadsAndTheBeam()
    {
        var eighth = new NoteValue(8);
        var scene = TremoloScene(
            TremoloNote(NoteLetter.F, 4, eighth, 0, Strokes(3), BeamState.Begin),
            TremoloNote(NoteLetter.G, 4, eighth, 0.5, Strokes(3), BeamState.End));

        Assert.All(scene.Notes, note =>
        {
            double staffSpace = StaffSpaceOf(scene);
            Assert.True((note.Tremolo!.Y - note.Y) / staffSpace >= 0.6 + HalfStrokes(3));
            // The beam is 0.5 thick.
            Assert.True((note.StemEndY!.Value - note.Tremolo.Y) / staffSpace >= 0.65 + HalfStrokes(3));
        });
    }

    [Fact]
    public void BuildScore_TremoloOnAChord_StandsOnceBesideTheHeadNearestTheStemsEnd()
    {
        var scene = TremoloScene(
            TremoloNote(NoteLetter.E, 4, new NoteValue(2), 0, Strokes(2)),
            TremoloNote(NoteLetter.C, 5, new NoteValue(2), 0, tremolo: null) with { IsChordContinuation = true });

        GrandStaffNote note = Assert.Single(scene.Notes, note => note.Tremolo is not null);
        Assert.True(note.HasStem);
        double nearestHeadY = note.StemDirection == StemDirection.Up ? scene.Notes.Max(n => n.Y) : scene.Notes.Min(n => n.Y);
        Assert.True(Math.Abs(note.Tremolo!.Y - nearestHeadY) / StaffSpaceOf(scene) is > 1.4 and < 3);
    }

    [Theory]
    [InlineData(NoteLetter.E, 4, 1)]
    [InlineData(NoteLetter.F, 5, -1)]
    public void BuildScore_TremoloOnAWholeNote_StandsWhereItsStemWouldBe(NoteLetter letter, int octave, int side)
    {
        var scene = TremoloScene(TremoloNote(letter, octave, new NoteValue(1), 0, Strokes(3)));

        GrandStaffNote note = Assert.Single(scene.Notes);
        Assert.False(note.HasStem);
        Assert.True(side * (note.Tremolo!.Y - note.Y) / StaffSpaceOf(scene) >= 0.6 + HalfStrokes(3));
    }

    [Fact]
    public void BuildScore_TremoloBetweenHalfNotes_JoinsTheirStemsWithoutATupletNumeral()
    {
        var scene = TremoloScene(
            TremoloNote(NoteLetter.C, 4, halfOfAPair, 0, Strokes(3, ScoreTremoloKind.Start)),
            TremoloNote(NoteLetter.G, 4, halfOfAPair, 1, Strokes(3, ScoreTremoloKind.Stop)));

        GrandStaffBeam strokes = Assert.Single(scene.Beams);
        Assert.Equal(3, strokes.Count);
        Assert.Equal(GrandStaffTremoloSpan.BetweenStems, strokes.TremoloSpan);
        Assert.Equal(scene.Notes.Select(note => note.X), [strokes.X0, strokes.X1]);
        Assert.Equal(scene.Notes.Select(note => note.StemEndY), [strokes.Y0, strokes.Y1]);
        Assert.All(scene.Notes, note => Assert.Equal((strokes.StemDirection, true), (note.StemDirection, note.HasStem)));
        Assert.All(scene.Notes, note => Assert.Null(note.Tremolo));
        Assert.Empty(scene.TupletBrackets);
        Assert.DoesNotContain(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Tuplet);
    }

    [Fact]
    public void BuildScore_TremoloBetweenBeamedEighths_StandsInsideTheirBeam()
    {
        var eighth = new NoteValue(8, 0, 2, 1);
        var scene = TremoloScene(
            TremoloNote(NoteLetter.C, 4, eighth, 0, Strokes(2, ScoreTremoloKind.Start), BeamState.Begin),
            TremoloNote(NoteLetter.E, 4, eighth, 0.25, Strokes(2, ScoreTremoloKind.Stop), BeamState.End));

        Assert.Equal([GrandStaffTremoloSpan.None, GrandStaffTremoloSpan.BetweenStems], scene.Beams.Select(beam => beam.TremoloSpan));
        Assert.Equal([(1, 0), (2, 1)], scene.Beams.Select(beam => (beam.Count, beam.Level)));
        Assert.All(scene.Notes, note => Assert.Equal(0, note.FlagCount));
    }

    [Fact]
    public void BuildScore_TremoloBetweenWholeNotes_StandsBetweenTheirHeads()
    {
        var whole = new NoteValue(1, 0, 2, 1);
        var scene = TremoloScene(
            TremoloNote(NoteLetter.E, 4, whole, 0, Strokes(3, ScoreTremoloKind.Start)),
            TremoloNote(NoteLetter.G, 4, whole, 0, tremolo: null) with { IsChordContinuation = true },
            TremoloNote(NoteLetter.C, 5, whole, 2, Strokes(3, ScoreTremoloKind.Stop)));

        GrandStaffBeam strokes = Assert.Single(scene.Beams);
        double staffSpace = StaffSpaceOf(scene);
        // Three beams 0.75 apart and 0.5 thick are 2 high.
        double middle = ((strokes.Y0 + strokes.Y1) / 2) - staffSpace;
        double headsMiddle = (((scene.Notes[0].Y + scene.Notes[1].Y) / 2) + scene.Notes[2].Y) / 2;
        Assert.Equal(GrandStaffTremoloSpan.BetweenHeads, strokes.TremoloSpan);
        Assert.Equal((scene.Notes[0].X, scene.Notes[2].X), (strokes.X0, strokes.X1));
        Assert.Equal(headsMiddle, middle, precision: 6);
        Assert.InRange((strokes.Y1 - strokes.Y0) / staffSpace, 0.5, 1.001);
    }

    [Fact]
    public void BuildScore_TremoloStartWithoutItsSecondNote_DrawsNoStrokes()
    {
        var scene = TremoloScene(
            TremoloNote(NoteLetter.C, 4, halfOfAPair, 0, Strokes(3, ScoreTremoloKind.Start)),
            TremoloNote(NoteLetter.G, 4, new NoteValue(4), 1, tremolo: null));

        Assert.Empty(scene.Beams);
    }

    [Fact]
    public void BuildScore_TremoloInAFittedWindow_KeepsItsPlaceOnItsStem()
    {
        ScoreNote high = TremoloNote(NoteLetter.C, 8, new NoteValue(4), 0, Strokes(2));

        var scene = TremoloScene(high, high with { Pitch = new Pitch(NoteLetter.A, 0, 0), Staff = Staff.Bass, Tremolo = null });

        GrandStaffNote note = Assert.Single(scene.Notes, note => note.Tremolo is not null);
        Assert.True(scene.VerticalFitScale < 1);
        Assert.InRange(note.Tremolo!.Y, Math.Min(note.Y, note.StemEndY!.Value), Math.Max(note.Y, note.StemEndY.Value));
    }
}
