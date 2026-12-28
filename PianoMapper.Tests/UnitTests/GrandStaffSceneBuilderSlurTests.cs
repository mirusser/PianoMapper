using PianoMapper.Music;
using PianoMapper.Rendering;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

// Which side a slur bends to, and how it keeps clear of the notes between its ends.
public sealed partial class GrandStaffSceneBuilderTests
{
    // canvas.js starts a slur one staff space off the place it is given, and its control points stand at least 0.6 staff space
    // from the line between its tips.
    private const double SlurTipOffsetInStaffSpaces = 1;
    private const double SlurMinimumHeightInStaffSpaces = 0.6;
    private static readonly double slurStaffSpace = GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble);

    [Fact]
    public void BuildScore_LongSlurOverHigherNotes_ArchesOverThem()
    {
        // The first phrase of Beyer's Op. 101 No. 38: G4 to A4, over D5s three spaces up.
        Score score = TimedScore(
            Measure(Whole(NoteLetter.G, 4) with { Slur = new ScoreSlur(true, 1) }),
            Measure(Note(0, NoteLetter.D, 5, 2), Note(2, NoteLetter.C, 5, 2)),
            Measure(
                Note(0, NoteLetter.B, 4), Note(1, NoteLetter.D, 5), Note(2, NoteLetter.C, 5), Note(3, NoteLetter.B, 4)),
            Measure(Whole(NoteLetter.A, 4) with { Slur = new ScoreSlur(false, 1) }));

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        GrandStaffSlur slur = Assert.Single(scene.Slurs);
        Assert.Equal(StemDirection.Up, slur.CurveDirection);
        AssertSlurClearsItsNotes(scene, slur);
        // The arch takes it over them: its tips stay at the heads it joins.
        Assert.Equal((scene.Notes[0].Y, scene.Notes[^1].Y), (slur.Y0, slur.Y1));
    }

    [Fact]
    public void BuildScore_SlurOverNotesHighInTheirStaffWithWrittenUpStems_BendsBelowThem()
    {
        // Beyer's left hand is written in the treble clef with its stems up, and stands at the top of the bass staff here.
        Score score = TimedScore(Measure(
            Note(0, NoteLetter.G, 3, staff: Staff.Bass, stem: ScoreStemDirection.Up) with { Slur = new ScoreSlur(true, 1) },
            Note(1, NoteLetter.D, 4, staff: Staff.Bass, stem: ScoreStemDirection.Up),
            Note(2, NoteLetter.B, 3, staff: Staff.Bass, stem: ScoreStemDirection.Up),
            Note(3, NoteLetter.G, 3, staff: Staff.Bass, stem: ScoreStemDirection.Up) with { Slur = new ScoreSlur(false, 1) }));

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        GrandStaffSlur slur = Assert.Single(scene.Slurs);
        Assert.Equal(StemDirection.Down, slur.CurveDirection);
        AssertSlurClearsItsNotes(scene, slur);
    }

    [Fact]
    public void BuildScore_SlurFromAWholeNoteToANoteWithAWrittenUpStem_BendsBelowThem()
    {
        // The whole note has no stem to keep away from, though its place in the bass staff would point one down.
        Score score = TimedScore(
            Measure(Whole(NoteLetter.B, 3, Staff.Bass) with { Slur = new ScoreSlur(true, 1) }),
            Measure(Note(0, NoteLetter.C, 4, staff: Staff.Bass, stem: ScoreStemDirection.Up) with
            {
                Slur = new ScoreSlur(false, 1),
            }));

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(StemDirection.Down, Assert.Single(scene.Slurs).CurveDirection);
    }

    [Fact]
    public void BuildScore_SlurOverStemsOfBothDirections_BendsAboveThem()
    {
        // Measure 12 of the same piece: G4 and A4 are under the middle line, and most of the notes are.
        Score score = TimedScore(
            Measure(
                Note(1, NoteLetter.G, 4) with { Slur = new ScoreSlur(true, 1) },
                Note(2, NoteLetter.B, 4),
                Note(3, NoteLetter.A, 4)),
            Measure(Whole(NoteLetter.G, 4) with { Slur = new ScoreSlur(false, 1) }));

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        GrandStaffSlur slur = Assert.Single(scene.Slurs);
        Assert.Equal(StemDirection.Up, slur.CurveDirection);
        AssertSlurClearsItsNotes(scene, slur);
        // Its first note's stem points at it, so it starts over the end of that stem.
        Assert.True(GetSlurY(slur, slur.X0) > scene.Notes[0].StemEndY);
    }

    [Theory]
    [InlineData(ScoreStemDirection.Up, StemDirection.Up)]
    [InlineData(ScoreStemDirection.Down, StemDirection.Down)]
    public void BuildScore_SlurOverOneOfTwoVoices_BendsToTheSideOfItsStems(ScoreStemDirection stem, StemDirection expected)
    {
        // The other voice, with its stems the other way, is on the side of the heads. A file has each voice's notes in a row.
        bool isUpperVoice = stem == ScoreStemDirection.Up;
        ScoreNote OwnNote(double beat) => Note(beat, isUpperVoice ? NoteLetter.D : NoteLetter.F, isUpperVoice ? 5 : 4, stem: stem);
        ScoreStemDirection otherStem = isUpperVoice ? ScoreStemDirection.Down : ScoreStemDirection.Up;
        ScoreNote OtherNote(double beat) =>
            Note(beat, isUpperVoice ? NoteLetter.F : NoteLetter.D, isUpperVoice ? 4 : 5, stem: otherStem) with { Voice = "2" };
        Score score = TimedScore(Measure(
            OwnNote(0) with { Voice = "1", Slur = new ScoreSlur(true, 1) },
            OwnNote(1) with { Voice = "1", Slur = new ScoreSlur(false, 1) },
            OtherNote(0),
            OtherNote(1)));

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(expected, Assert.Single(scene.Slurs).CurveDirection);
    }

    [Fact]
    public void BuildScore_SlurOverABeamThatPointsAtIt_ArchesOverTheBeam()
    {
        ScoreNote Eighth(double beat, NoteLetter letter, int octave, ScoreBeamKind beam, ScoreStemDirection stem) =>
            new(new Pitch(letter, 0, octave), new NoteValue(8), 0, beat, Staff.Treble, StemDirection: stem)
            {
                Beams = [new ScoreBeam(1, beam)],
            };
        Score score = TimedScore(Measure(
            Note(0, NoteLetter.C, 5, stem: ScoreStemDirection.Down) with { Slur = new ScoreSlur(true, 1) },
            Eighth(1, NoteLetter.G, 4, ScoreBeamKind.Begin, ScoreStemDirection.Up),
            Eighth(1.5, NoteLetter.A, 4, ScoreBeamKind.End, ScoreStemDirection.Up),
            Note(2, NoteLetter.C, 5, stem: ScoreStemDirection.Down) with { Slur = new ScoreSlur(false, 1) }));

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        GrandStaffSlur slur = Assert.Single(scene.Slurs);
        GrandStaffBeam beam = Assert.Single(scene.Beams);
        Assert.Equal(StemDirection.Up, slur.CurveDirection);
        Assert.True(GetSlurY(slur, beam.X0) > beam.Y0);
        Assert.True(GetSlurY(slur, beam.X1) > beam.Y1);
        AssertSlurClearsItsNotes(scene, slur);
    }

    [Fact]
    public void BuildScore_SlurContinuedOnTheNextRow_KeepsItsSideAndClearsTheNotesOfBoth()
    {
        // Measures 5 to 8 of the same piece, with a new row at measure 6. Its D5 stands right where the arc comes in.
        Score score = TimedScore(
            Measure(Whole(NoteLetter.G, 4) with { Slur = new ScoreSlur(true, 1) }),
            Measure(Note(0, NoteLetter.D, 5, 2), Note(2, NoteLetter.C, 5, 2)),
            Measure(
                Note(0, NoteLetter.B, 4), Note(1, NoteLetter.D, 5), Note(2, NoteLetter.C, 5), Note(3, NoteLetter.A, 4)),
            Measure(Whole(NoteLetter.G, 4) with { Slur = new ScoreSlur(false, 1) }));

        for (int rowStart = 0; rowStart < 4; rowStart++)
        {
            GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(score, rowStart, visibleMeasureCount: 1);
            GrandStaffSlur slur = Assert.Single(scene.Slurs);
            Assert.Equal(StemDirection.Up, slur.CurveDirection);
            AssertSlurClearsItsNotes(scene, slur);
        }
    }

    [Fact]
    public void BuildScore_SlurOverASharp_ClearsTheSharp()
    {
        Score score = TimedScore(Measure(
            Note(0, NoteLetter.D, 5) with { Slur = new ScoreSlur(true, 1) },
            TimedNote(1, letter: NoteLetter.F, alter: 1, octave: 5),
            Note(2, NoteLetter.D, 5) with { Slur = new ScoreSlur(false, 1) }));

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        GrandStaffSlur slur = Assert.Single(scene.Slurs);
        GrandStaffGlyph sharp = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Accidental);
        double sharpTopY = sharp.Y + (GrandStaffSceneBuilder.GetAccidentalInk(sharp.Text).Above * slurStaffSpace);
        Assert.True(GetSlurY(slur, sharp.X) > sharpTopY);
    }

    [Fact]
    public void BuildScore_SlurToANoteWithASharp_ClearsTheSharp()
    {
        Score score = TimedScore(Measure(
            Note(0, NoteLetter.F, 5) with { Slur = new ScoreSlur(true, 1) },
            TimedNote(1, letter: NoteLetter.G, alter: 1, octave: 5) with { Slur = new ScoreSlur(false, 1) }));

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        GrandStaffSlur slur = Assert.Single(scene.Slurs);
        GrandStaffGlyph sharp = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Accidental);
        double sharpTopY = sharp.Y + (GrandStaffSceneBuilder.GetAccidentalInk(sharp.Text).Above * slurStaffSpace);
        Assert.True(GetSlurY(slur, sharp.X) > sharpTopY);
    }

    [Fact]
    public void BuildScore_SlurFromAnAccentedNote_StartsOutsideTheAccent()
    {
        Score score = TimedScore(Measure(
            Note(0, NoteLetter.D, 5) with { Articulation = ScoreArticulation.Accent, Slur = new ScoreSlur(true, 1) },
            Note(1, NoteLetter.C, 5) with { Slur = new ScoreSlur(false, 1) }));

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        GrandStaffSlur slur = Assert.Single(scene.Slurs);
        GrandStaffGlyph accent = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Articulation);
        Assert.True(GetSlurY(slur, slur.X0) > accent.Y + (accent.Height!.Value / 2));
    }

    [Fact]
    public void BuildScore_SlurOverAnotherOne_RunsOutsideIt()
    {
        Score score = TimedScore(Measure(
            Note(0, NoteLetter.C, 5) with { Slur = new ScoreSlur(true, 1, new ScoreSlur(true, 2)) },
            Note(1, NoteLetter.E, 5),
            Note(2, NoteLetter.C, 5) with { Slur = new ScoreSlur(false, 2) },
            Note(3, NoteLetter.C, 5) with { Slur = new ScoreSlur(false, 1) }));

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        GrandStaffSlur inner = Assert.Single(scene.Slurs, slur => slur.X1 == scene.Notes[2].X);
        GrandStaffSlur outer = Assert.Single(scene.Slurs, slur => slur.X1 == scene.Notes[3].X);
        for (double share = 0; share <= 1; share += 0.05)
        {
            double x = double.Lerp(inner.X0, inner.X1, share);
            Assert.True(GetSlurY(outer, x) > GetSlurY(inner, x), $"The outer slur is inside the inner one at {share:0%} of it.");
        }
    }

    [Fact]
    public void BuildScore_SlurToANoteUnderAnotherVoicesStem_EndsOverTheStem()
    {
        // Measure 7 of Chopin's Op. 10 No. 12: the slur's last note has the other voice's beamed notes over it.
        Score score = TimedScore(
            Measure(
                Note(0, NoteLetter.D, 5, stem: ScoreStemDirection.Up) with { Voice = "1", Slur = new ScoreSlur(true, 1) },
                Note(3, NoteLetter.F, 4, stem: ScoreStemDirection.Down) with { Voice = "1", Slur = new ScoreSlur(false, 1) },
                Note(3, NoteLetter.B, 4, stem: ScoreStemDirection.Up) with { Voice = "2" }));

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        GrandStaffSlur slur = Assert.Single(scene.Slurs);
        Assert.Equal(StemDirection.Up, slur.CurveDirection);
        Assert.True(GetSlurY(slur, slur.X1) > Assert.Single(scene.Notes, note => note.Label == "B4").StemEndY);
    }

    [Fact]
    public void BuildScore_SlurUnderTheTrebleStaff_StaysOverTheNoteNames()
    {
        // It hangs lowest between the notes, where only the names are.
        Score score = TimedScore(
            Measure(Whole(NoteLetter.E, 4) with { Slur = new ScoreSlur(true, 1) }),
            Measure(Whole(NoteLetter.E, 4)),
            Measure(Whole(NoteLetter.E, 4) with { Slur = new ScoreSlur(false, 1) }));

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        GrandStaffSlur slur = Assert.Single(scene.Slurs);
        Assert.Equal(StemDirection.Down, slur.CurveDirection);
        double lowestY = GrandStaffSlurPlacement.GetOuterY(slur, slurStaffSpace);
        Assert.All(scene.Notes, note => Assert.True(lowestY > note.LabelY));
    }

    [Fact]
    public void BuildScore_FingeringOverASlurThatArchesOverHighNotes_ClearsTheSlur()
    {
        ScoreNote[] notes =
        [
            FingeredNote(new Pitch(NoteLetter.G, 0, 4), Staff.Treble, beatOffset: 0) with { Slur = new ScoreSlur(true, 1) },
            FingeredNote(new Pitch(NoteLetter.F, 0, 5), Staff.Treble, beatOffset: 2),
            FingeredNote(new Pitch(NoteLetter.G, 0, 4), Staff.Treble, beatOffset: 3.5) with { Slur = new ScoreSlur(false, 1) },
        ];

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        GrandStaffSlur slur = Assert.Single(scene.Slurs);
        AssertSlurClearsItsNotes(scene, slur);
        Assert.All(scene.Notes, note => Assert.True(note.FingeringY!.Value - FingeringInkReach > GetSlurY(slur, note.X)));
    }

    private static ScoreMeasure Measure(params ScoreNote[] notes) => new(notes, []);

    private static ScoreNote Whole(NoteLetter letter, int octave, Staff staff = Staff.Treble) =>
        Note(0, letter, octave, denominator: 1, staff);

    private static ScoreNote Note(
        double beat,
        NoteLetter letter,
        int octave,
        int denominator = 4,
        Staff staff = Staff.Treble,
        ScoreStemDirection? stem = null) =>
        new(new Pitch(letter, 0, octave), new NoteValue(denominator), 0, beat, staff, StemDirection: stem);

    // The middle of the arc that canvas.js draws, at its lowest height: its control points stand a third of the way in.
    private static double GetSlurY(GrandStaffSlur slur, double x)
    {
        double share = (x - slur.X0) / (slur.X1 - slur.X0);
        double height = Math.Max(SlurMinimumHeightInStaffSpaces, slur.HeightInStaffSpaces);
        int sign = slur.CurveDirection == StemDirection.Up ? 1 : -1;
        return double.Lerp(slur.Y0, slur.Y1, share) +
            (sign * slurStaffSpace * (SlurTipOffsetInStaffSpaces + (3 * share * (1 - share) * height)));
    }

    // Every head and stem of the notes strictly between the slur's ends, on its staff.
    private static void AssertSlurClearsItsNotes(GrandStaffScene scene, GrandStaffSlur slur)
    {
        int sign = slur.CurveDirection == StemDirection.Up ? 1 : -1;
        double headReach = GrandStaffLayout.NoteHeadHalfHeightInStaffSpaces * slurStaffSpace;
        foreach (GrandStaffNote note in scene.Notes.Where(note => note.X > slur.X0 && note.X < slur.X1))
        {
            double slurY = sign * GetSlurY(slur, note.X);
            Assert.True(slurY > (sign * note.Y) + headReach, $"The slur runs through the head of {note.Label}.");
            if (note.HasStem)
            {
                Assert.True(slurY > sign * note.StemEndY!.Value, $"The slur runs through the stem of {note.Label}.");
            }
        }
    }
}
