using PianoMapper.Music;
using PianoMapper.Rendering;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

// Several marks on one note, and the articulations, ornaments and slur ends added by the MusicXML coverage work.
public sealed partial class GrandStaffSceneBuilderTests
{
    [Fact]
    public void BuildScore_BeamedTrebleChordsCrossMiddleC_StayTogetherWithoutCrossStaffBeams()
    {
        ScoreNote ChordNote(NoteLetter letter, int octave, double beat, bool isContinuation, ScoreBeamKind beam) =>
            new(new Pitch(letter, 0, octave), new NoteValue(8), 0, beat, Staff.Treble,
                IsChordContinuation: isContinuation,
                BeamState: beam == ScoreBeamKind.Begin ? BeamState.Begin : BeamState.End,
                StemDirection: ScoreStemDirection.Up)
            {
                StemEndYInTenths = 5,
                Beams = [new ScoreBeam(1, beam)],
            };
        ScoreNote[] notes =
        [
            ChordNote(NoteLetter.B, 3, 0, false, ScoreBeamKind.Begin),
            ChordNote(NoteLetter.E, 4, 0, true, ScoreBeamKind.Begin),
            ChordNote(NoteLetter.G, 4, 0, true, ScoreBeamKind.Begin),
            ChordNote(NoteLetter.B, 3, 0.5, false, ScoreBeamKind.End),
            ChordNote(NoteLetter.E, 4, 0.5, true, ScoreBeamKind.End),
            ChordNote(NoteLetter.G, 4, 0.5, true, ScoreBeamKind.End),
            new(new Pitch(NoteLetter.E, 0, 2), new NoteValue(4), 0, 0, Staff.Bass),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);
        GrandStaffLine[] staffLines = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).ToArray();
        double betweenStaves = (staffLines.Take(5).Min(line => line.Y0) + staffLines.Skip(5).Max(line => line.Y0)) / 2;

        GrandStaffNote[] lowChordNotes = scene.Notes.Where(note => note.Label == "B3").ToArray();
        Assert.Equal(2, lowChordNotes.Length);
        Assert.All(lowChordNotes, note => Assert.True(note.Y > betweenStaves));
        Assert.NotEmpty(scene.Beams);
        Assert.All(scene.Beams, beam => Assert.True(beam.Y0 > betweenStaves && beam.Y1 > betweenStaves));
    }

    [Fact]
    public void BuildScore_IndependentTrebleVoicesAcrossMiddleC_KeepPitchBasedStaffAssignment()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.B, 0, 3), new NoteValue(4), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.E, 0, 2), new NoteValue(4), 0, 0, Staff.Bass),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);
        GrandStaffLine[] staffLines = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).ToArray();
        double betweenStaves = (staffLines.Take(5).Min(line => line.Y0) + staffLines.Skip(5).Max(line => line.Y0)) / 2;

        Assert.True(Assert.Single(scene.Notes, note => note.Label == "B3").Y < betweenStaves);
        Assert.True(Assert.Single(scene.Notes, note => note.Label == "E4").Y > betweenStaves);
    }

    private static ScoreNote NoteAt(double beatOffset, ScoreSlur? slur = null, ScoreArticulation? articulation = null, ScoreOrnament? ornament = null) =>
        new(
            new Pitch(NoteLetter.C, 0, 4),
            new NoteValue(4),
            0,
            beatOffset,
            Staff.Treble,
            Slur: slur,
            Articulation: articulation,
            Ornament: ornament);

    [Fact]
    public void BuildScore_SlurEndingAndStartingOnOneNote_DrawsTwoArcsMeetingAtThatNote()
    {
        var score = ScoreWithNotes(
        [
            NoteAt(0, new ScoreSlur(true, 1)),
            NoteAt(1, new ScoreSlur(false, 1, new ScoreSlur(true, 1))),
            NoteAt(2, new ScoreSlur(false, 1)),
        ]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(2, scene.Slurs.Count);
        var first = Assert.Single(scene.Slurs, slur => slur.X0 == scene.Notes[0].X);
        var second = Assert.Single(scene.Slurs, slur => slur.X0 == scene.Notes[1].X);
        Assert.Equal(scene.Notes[1].X, first.X1);
        Assert.Equal(scene.Notes[2].X, second.X1);
    }

    [Fact]
    public void BuildScore_SlurOverAStaccatoNote_PassesOutsideItsDot()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.D, 0, 5), new NoteValue(4), 0, 0, Staff.Treble, Slur: new ScoreSlur(true, 1)),
            new(new Pitch(NoteLetter.E, 0, 5), new NoteValue(4), 0, 1, Staff.Treble,
                Articulation: ScoreArticulation.Staccato, Slur: new ScoreSlur(false, 1)),
        ];

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        GrandStaffSlur slur = Assert.Single(scene.Slurs);
        GrandStaffGlyph dot = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Articulation);
        Assert.Equal(StemDirection.Up, slur.CurveDirection);
        Assert.Equal(scene.Notes[0].Y, slur.Y0);
        // canvas.js starts a slur one staff space off the place that it is given.
        double tipY = slur.Y1 + GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble);
        Assert.True(tipY > dot.Y + (dot.Height!.Value / 2), $"The tip is at {tipY}, the dot at {dot.Y}.");
    }

    [Fact]
    public void BuildScore_SlurOverChords_StartsAndEndsAtTheHeadsItBendsAround()
    {
        // MusicXML puts a chord's slur on its first note, usually the lowest one.
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.B, 0, 4), new NoteValue(4), 0, 0, Staff.Treble, Slur: new ScoreSlur(true, 1)),
            new(new Pitch(NoteLetter.F, 0, 5), new NoteValue(4), 0, 0, Staff.Treble, IsChordContinuation: true),
            new(new Pitch(NoteLetter.C, 0, 5), new NoteValue(4), 0, 1, Staff.Treble, Slur: new ScoreSlur(false, 1)),
            new(new Pitch(NoteLetter.G, 0, 5), new NoteValue(4), 0, 1, Staff.Treble, IsChordContinuation: true),
        ];

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        GrandStaffSlur slur = Assert.Single(scene.Slurs);
        Assert.Equal(StemDirection.Up, slur.CurveDirection);
        Assert.Equal((scene.Notes[1].Y, scene.Notes[3].Y), (slur.Y0, slur.Y1));
    }

    [Fact]
    public void BuildScore_TwoSlursStartingTogether_DrawsBothArcs()
    {
        var score = ScoreWithNotes(
        [
            NoteAt(0, new ScoreSlur(true, 1, new ScoreSlur(true, 2))),
            NoteAt(1, new ScoreSlur(false, 2)),
            NoteAt(2, new ScoreSlur(false, 1)),
        ]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(2, scene.Slurs.Count);
        Assert.Contains(scene.Slurs, slur => slur.X1 == scene.Notes[1].X);
        Assert.Contains(scene.Slurs, slur => slur.X1 == scene.Notes[2].X);
    }

    [Fact]
    public void BuildScore_StaccatoAndAccent_DrawsBothWithoutOverlap()
    {
        var score = ScoreWithNotes([NoteAt(0, articulation: ScoreArticulation.Staccato | ScoreArticulation.Accent)]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var marks = scene.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.Articulation).ToArray();
        Assert.Equal(["●", ">"], marks.Select(mark => mark.Text));
        Assert.All(marks, mark => Assert.Equal(scene.Notes[0].X, mark.X));
        Assert.True(marks[1].Y > marks[0].Y);
        Assert.True(marks[0].Y < scene.Notes[0].Y);
        Assert.True(marks[1].Y > scene.Notes[0].Y);
    }

    [Theory]
    [InlineData(ScoreStemDirection.Up, true)]
    [InlineData(ScoreStemDirection.Down, false)]
    public void BuildScore_Staccato_DotIsSmallAndNearTheNoteOppositeItsStem(
        ScoreStemDirection stem, bool isBelow)
    {
        var note = new ScoreNote(new Pitch(NoteLetter.C, 0, 3), new NoteValue(16, dots: 1), 0, 0,
            Staff.Bass, StemDirection: stem, Articulation: ScoreArticulation.Staccato);

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes([note]), firstVisibleMeasure: 0);

        var rendered = Assert.Single(scene.Notes);
        var mark = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Articulation);
        double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(Staff.Bass) * scene.VerticalFitScale;
        Assert.Equal("●", mark.Text);
        Assert.InRange(mark.Height!.Value, 0.2 * staffSpace, 0.41 * staffSpace);
        Assert.Equal(isBelow, mark.Y < rendered.Y);
        Assert.InRange(Math.Abs(mark.Y - rendered.Y), 0.5 * staffSpace, 1.0 * staffSpace);
        Assert.True(rendered.HasDot);
        if (isBelow)
        {
            Assert.True(rendered.LabelY < mark.Y - mark.Height.Value / 2);
        }
    }

    [Theory]
    [InlineData(NoteLetter.G, 4, Staff.Treble, 1)] // line
    [InlineData(NoteLetter.C, 5, Staff.Treble, 0)] // space
    [InlineData(NoteLetter.F, 5, Staff.Treble, 1)] // top line
    [InlineData(NoteLetter.B, 3, Staff.Treble, 0)] // space under a ledger line
    [InlineData(NoteLetter.C, 4, Staff.Treble, 1)] // ledger line
    [InlineData(NoteLetter.B, 2, Staff.Bass, 1)]
    [InlineData(NoteLetter.C, 3, Staff.Bass, 0)]
    [InlineData(NoteLetter.E, 2, Staff.Bass, 1)]
    public void BuildScore_DottedNote_PutsTheDotInASpace(
        NoteLetter letter, int octave, Staff staff, int expectedOffsetInHalfSpaces)
    {
        var note = new ScoreNote(new Pitch(letter, 0, octave), new NoteValue(2, dots: 1), 0, 0, staff);

        var rendered = Assert.Single(
            GrandStaffSceneBuilder.BuildScore(ScoreWithNotes([note]), firstVisibleMeasure: 0).Notes);

        Assert.True(rendered.HasDot);
        Assert.Equal(expectedOffsetInHalfSpaces, rendered.DotOffsetInHalfSpaces);
        Assert.Equal(rendered.X, rendered.DotAnchorX);
    }

    // Two neighbours cannot both use the space of the upper one: the lower one's dot goes down.
    [Theory]
    [InlineData(new[] { NoteLetter.E, NoteLetter.G }, new[] { 1, 1 })]
    [InlineData(new[] { NoteLetter.E, NoteLetter.F }, new[] { -1, 0 })]
    [InlineData(new[] { NoteLetter.F, NoteLetter.G }, new[] { 0, 1 })]
    [InlineData(new[] { NoteLetter.E, NoteLetter.F, NoteLetter.G }, new[] { -1, 0, 1 })]
    public void BuildScore_DottedChord_GivesEveryDotItsOwnSpaceInOneColumn(NoteLetter[] letters, int[] expectedOffsets)
    {
        ScoreNote[] notes = letters
            .Select((letter, index) => new ScoreNote(
                new Pitch(letter, 0, 4), new NoteValue(2, dots: 1), 0, 0, Staff.Treble, IsChordContinuation: index > 0))
            .ToArray();

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        Assert.Equal(expectedOffsets, scene.Notes.Select(note => note.DotOffsetInHalfSpaces));
        double rightmostHeadX = scene.Notes.Max(note => note.X);
        Assert.All(scene.Notes, note => Assert.Equal(rightmostHeadX, note.DotAnchorX));
    }

    [Fact]
    public void BuildScore_DottedNoteBesideAnUndottedVoice_KeepsItsDotRightOfBothHeads()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.G, 0, 4), new NoteValue(2, dots: 1), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.A, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        GrandStaffNote dotted = scene.Notes.Single(note => note.HasDot);
        GrandStaffNote undotted = scene.Notes.Single(note => !note.HasDot);
        Assert.True(undotted.X > dotted.X);
        Assert.Equal(undotted.X, dotted.DotAnchorX);
        Assert.Null(undotted.DotAnchorX);
    }

    // What a dot could run into: the next head, accidental or rest of its measure that reaches the dot's height.
    [Fact]
    public void BuildScore_DottedNoteBeforeAHeadAtItsHeight_IsLimitedByThatHead()
    {
        var scene = GrandStaffSceneBuilder.BuildScore(
            ScoreWithNotes([DottedEighth(NoteLetter.G, 4), At(NoteLetter.G, 4, 0.75), At(NoteLetter.G, 4, 1)]),
            firstVisibleMeasure: 0);

        Assert.Equal(scene.Notes[1].X, scene.Notes[0].DotLimitX);
        Assert.Null(scene.Notes[1].DotLimitX);
    }

    [Theory]
    [InlineData(NoteLetter.A, 4, true)] // the dot's own space
    [InlineData(NoteLetter.B, 4, true)] // half a space above the dot
    [InlineData(NoteLetter.C, 5, false)] // a whole space above it
    [InlineData(NoteLetter.F, 4, false)]
    public void BuildScore_DottedLineNote_IsLimitedOnlyByHeadsThatReachItsDot(NoteLetter letter, int octave, bool isLimited)
    {
        var scene = GrandStaffSceneBuilder.BuildScore(
            ScoreWithNotes([DottedEighth(NoteLetter.G, 4), At(letter, octave, 0.75)]),
            firstVisibleMeasure: 0);

        Assert.Equal(isLimited ? scene.Notes[1].X : null, scene.Notes[0].DotLimitX);
    }

    [Fact]
    public void BuildScore_DottedNoteBeforeAnAccidental_IsLimitedByTheAccidental()
    {
        var scene = GrandStaffSceneBuilder.BuildScore(
            ScoreWithNotes([DottedEighth(NoteLetter.G, 4), At(NoteLetter.F, 4, 0.75, alter: 1)]),
            firstVisibleMeasure: 0);

        GrandStaffGlyph accidental = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Accidental);
        Assert.InRange(scene.Notes[0].DotLimitX!.Value, accidental.X - 0.006, accidental.X);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BuildScore_DottedNoteBeforeARest_IsLimitedByTheRestThatIsDrawn(bool drawRests)
    {
        var score = new Score(
            "test",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [new ScoreMeasure([DottedEighth(NoteLetter.B, 4)], [new ScoreRest(new NoteValue(16), 0, 0.75, Staff.Treble)])]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, drawRests: drawRests);

        double? restX = scene.Glyphs.SingleOrDefault(glyph => glyph.Kind == GrandStaffGlyphKind.Rest)?.X;
        Assert.Equal(drawRests, restX is not null);
        Assert.Equal(restX, scene.Notes[0].DotLimitX);
    }

    [Fact]
    public void BuildScore_DottedChord_LimitsItsWholeColumnByTheFirstThingInTheWayOfAnyDot()
    {
        ScoreNote[] notes =
        [
            DottedEighth(NoteLetter.E, 4),
            DottedEighth(NoteLetter.C, 5) with { IsChordContinuation = true },
            At(NoteLetter.C, 5, 0.75),
            At(NoteLetter.E, 4, 1),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        Assert.All(scene.Notes.Take(2), note => Assert.Equal(scene.Notes[2].X, note.DotLimitX));
    }

    // A narrow row, where three quarters of the even gap between the dotted note and the note after it (what any two heads
    // keep) would leave the dot no place between them.
    [Theory]
    [InlineData(NoteLetter.G, 4, true)] // the dotted note's own pitch
    [InlineData(NoteLetter.B, 4, true)] // half a space above its dot
    [InlineData(NoteLetter.D, 5, false)] // far above its dot, so there is nothing to make room for
    public void BuildScore_CrowdedNarrowMeasure_KeepsRoomForADotOnlyBeforeAHeadItCouldMeet(
        NoteLetter nextLetter, int nextOctave, bool keepsRoom)
    {
        var scene = GrandStaffSceneBuilder.BuildScore(
            ScoreWithNotes(CrowdedMeasure(DottedEighth(NoteLetter.G, 4), At(nextLetter, nextOctave, 0.75))),
            firstVisibleMeasure: 0,
            visibleMeasureCount: 11);

        Assert.Equal(keepsRoom, scene.Notes[1].X - scene.Notes[0].X > 0.0269);
    }

    // The other notes of a very narrow measure need what is left, so the dotted one is held to its own part of the time.
    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    public void BuildScore_CrowdedNarrowMeasure_GivesADottedNoteNoMoreThanItsShareOfTheMeasure(int visibleMeasureCount)
    {
        var parts = GrandStaffSceneBuilder.BuildStaticScoreParts(
            ScoreWithNotes(CrowdedMeasure(DottedEighth(NoteLetter.G, 4), At(NoteLetter.G, 4, 0.75))),
            firstVisibleMeasure: 0,
            visibleMeasureCount: visibleMeasureCount);

        double measureWidth = (GrandStaffLayout.ScoreX1 - GrandStaffLayout.ScoreX0) / visibleMeasureCount;
        double share = measureWidth * 0.75 / 4;
        Assert.Equal(Math.Min(0.027, share), parts.Notes[1].X - parts.Notes[0].X, tolerance: 0.00001);
        Assert.InRange(
            parts.Notes.Max(note => note.X),
            GrandStaffLayout.ScoreX0,
            GrandStaffLayout.ScoreX0 + measureWidth - 0.0146 + 1e-6);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(GrandStaffLayout.DefaultVisibleMeasureCount)]
    [InlineData(6)]
    public void BuildScore_MeasureWithRoomForItsDot_IsSpacedAsWithoutTheDot(int visibleMeasureCount)
    {
        ScoreNote dotted = DottedEighth(NoteLetter.G, 4);
        ScoreNote next = At(NoteLetter.G, 4, 0.75);

        double[] Xs(ScoreNote first) => GrandStaffSceneBuilder
            .BuildScore(ScoreWithNotes(CrowdedMeasure(first, next)), firstVisibleMeasure: 0, visibleMeasureCount: visibleMeasureCount)
            .Notes.Select(note => note.X).ToArray();

        Assert.Equal(Xs(dotted with { NoteValue = new NoteValue(8) }), Xs(dotted));
    }

    private static ScoreNote[] CrowdedMeasure(params ScoreNote[] notes) =>
    [
        .. notes,
        new(new Pitch(NoteLetter.F, 1, 4), new NoteValue(4), 0, 3, Staff.Treble),
        .. Enumerable.Range(0, 16).Select(index =>
            new ScoreNote(new Pitch(NoteLetter.E, 0, 2), new NoteValue(16), 0, index / 4.0, Staff.Bass)),
    ];

    private static ScoreNote DottedEighth(NoteLetter letter, int octave) =>
        new(new Pitch(letter, 0, octave), new NoteValue(8, dots: 1), 0, 0, Staff.Treble);

    private static ScoreNote At(NoteLetter letter, int octave, double beatOffset, int alter = 0) =>
        new(new Pitch(letter, alter, octave), new NoteValue(16), 0, beatOffset, Staff.Treble);

    // A stem-down 2nd has its lower head left of the stem. On the first beat it used to land on the barline.
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public void BuildScore_MeasureStartingWithAHeadLeftOfItsStem_KeepsThatHeadAtLeastAsFarFromTheBarlineAsAnyFirstHead(
        int measureIndex, bool isBeamed)
    {
        var plain = BuildTwoMeasures(measureIndex, Chord(ScoreStemDirection.Down, isBeamed, NoteLetter.C, NoteLetter.E));
        var second = BuildTwoMeasures(measureIndex, Chord(ScoreStemDirection.Down, isBeamed, NoteLetter.C, NoteLetter.D));

        double FirstHeadX(GrandStaffScene scene) =>
            scene.Notes.Where(note => note.Address!.Value.MeasureIndex == measureIndex).Min(note => note.X);
        Assert.True(FirstHeadX(second) >= FirstHeadX(plain) - 1e-5);
        // Only that measure makes room: the other one is where it was.
        Assert.Equal(
            plain.Notes.Where(note => note.Address!.Value.MeasureIndex != measureIndex).Select(note => note.X),
            second.Notes.Where(note => note.Address!.Value.MeasureIndex != measureIndex).Select(note => note.X));
    }

    // Nothing is left of the stem here, so nothing moves: a stem-up 2nd has its upper head on the right, and a 2nd later in
    // the measure has no barline to land on.
    [Theory]
    [InlineData(ScoreStemDirection.Up, false, 0)]
    [InlineData(ScoreStemDirection.Up, true, 0)]
    [InlineData(ScoreStemDirection.Down, false, 2)]
    public void BuildScore_MeasureStartingWithoutAHeadLeftOfItsStem_KeepsItsFirstOnset(
        ScoreStemDirection stemDirection, bool isBeamed, double beatOffset)
    {
        ScoreNote[] Notes(NoteLetter upper) =>
        [
            .. beatOffset > 0 ? [At(NoteLetter.G, 4, 0) with { NoteValue = new NoteValue(4) }] : Array.Empty<ScoreNote>(),
            .. Chord(stemDirection, isBeamed, NoteLetter.C, upper).Select(note => note with { BeatOffset = note.BeatOffset + beatOffset }),
        ];

        var plain = BuildTwoMeasures(1, Notes(NoteLetter.E));
        var second = BuildTwoMeasures(1, Notes(NoteLetter.D));

        double FirstHeadX(GrandStaffScene scene) =>
            scene.Notes.Where(note => note.Address!.Value.MeasureIndex == 1).Min(note => note.X);
        Assert.Equal(FirstHeadX(plain), FirstHeadX(second), precision: 5);
    }

    private static ScoreNote[] Chord(ScoreStemDirection stemDirection, bool isBeamed, NoteLetter lower, NoteLetter upper)
    {
        ScoreNote Member(NoteLetter letter, double beatOffset, ScoreBeamKind beam) =>
            (isBeamed
                ? BeamedNote(letter, 5, 8, beatOffset, new ScoreBeam(1, beam))
                : new ScoreNote(new Pitch(letter, 0, 5), new NoteValue(8), 0, beatOffset, Staff.Treble)) with
            {
                StemDirection = stemDirection,
                IsChordContinuation = letter == upper,
            };

        return
        [
            Member(lower, 0, ScoreBeamKind.Begin),
            Member(upper, 0, ScoreBeamKind.Begin),
            Member(lower, 0.5, ScoreBeamKind.End),
            Member(upper, 0.5, ScoreBeamKind.End),
        ];
    }

    private static GrandStaffScene BuildTwoMeasures(int measureIndex, ScoreNote[] notes)
    {
        ScoreNote[] other = [At(NoteLetter.G, 4, 0), At(NoteLetter.G, 4, 2)];
        ScoreMeasure Measure(int index) => new(
            [.. (index == measureIndex ? notes : other).Select(note => note with { MeasureIndex = index })],
            []);
        return GrandStaffSceneBuilder.BuildScore(
            new Score("test", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0, [Measure(0), Measure(1)]),
            firstVisibleMeasure: 0);
    }

    [Fact]
    public void BuildScore_StaccatoAndAccentOnHighDownStemNote_DoNotOverlap()
    {
        var note = new ScoreNote(new Pitch(NoteLetter.C, 0, 6), new NoteValue(4), 0, 0, Staff.Treble,
            StemDirection: ScoreStemDirection.Down, Articulation: ScoreArticulation.Staccato | ScoreArticulation.Accent);

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes([note]), firstVisibleMeasure: 0);

        var dot = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Articulation && glyph.Text == "●");
        var accent = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Articulation && glyph.Text == ">");
        Assert.True(accent.Y - accent.Height!.Value / 2 > dot.Y + dot.Height!.Value / 2);
    }

    [Theory]
    [InlineData(NoteLetter.B, 2)]
    [InlineData(NoteLetter.C, 3)]
    public void BuildScore_StaccatoOnBassLineOrSpace_DoesNotSitOnAStaffLine(NoteLetter letter, int octave)
    {
        var note = new ScoreNote(new Pitch(letter, 0, octave), new NoteValue(16), 0, 0,
            Staff.Bass, StemDirection: ScoreStemDirection.Down, Articulation: ScoreArticulation.Staccato);
        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes([note]), firstVisibleMeasure: 0);
        var mark = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Articulation);
        double minimumClearance = mark.Height!.Value / 2;

        foreach (var line in scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).Skip(5))
        {
            Assert.True(Math.Abs(mark.Y - line.Y0) > minimumClearance);
        }
    }

    [Fact]
    public void BuildScore_ArticulationAndOrnamentOnOneNote_DoNotShareAPosition()
    {
        var score = ScoreWithNotes(
            [NoteAt(0, articulation: ScoreArticulation.Staccato, ornament: ScoreOrnament.TrillMark)]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var articulation = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Articulation);
        var ornament = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Ornament);
        Assert.NotEqual(articulation.Y, ornament.Y);
    }

    [Theory]
    [InlineData(ScoreArticulation.StrongAccent)]
    [InlineData(ScoreArticulation.BreathMark)]
    [InlineData(ScoreArticulation.Caesura)]
    public void BuildScore_NewArticulation_DrawsOneMarkAboveTheNote(ScoreArticulation articulation)
    {
        var score = ScoreWithNotes([NoteAt(0, articulation: articulation)]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var mark = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Articulation);
        Assert.False(string.IsNullOrWhiteSpace(mark.Text));
        Assert.True(mark.Y > scene.Notes[0].Y);
    }

    [Theory]
    [InlineData(ScoreOrnament.Turn)]
    [InlineData(ScoreOrnament.InvertedTurn)]
    [InlineData(ScoreOrnament.Mordent)]
    [InlineData(ScoreOrnament.InvertedMordent)]
    [InlineData(ScoreOrnament.Shake)]
    public void BuildScore_NewOrnament_DrawsOneMarkAboveTheNote(ScoreOrnament ornament)
    {
        var score = ScoreWithNotes([NoteAt(0, ornament: ornament)]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var mark = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Ornament);
        Assert.False(string.IsNullOrWhiteSpace(mark.Text));
        Assert.True(mark.Y > scene.Notes[0].Y);
    }

    [Fact]
    public void BuildScore_TrillAndTurnOnOneNote_DrawsBothOrnaments()
    {
        var score = ScoreWithNotes([NoteAt(0, ornament: ScoreOrnament.TrillMark | ScoreOrnament.Turn)]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(2, scene.Glyphs.Count(glyph => glyph.Kind == GrandStaffGlyphKind.Ornament));
    }

    [Theory]
    [InlineData(16, 2)]
    [InlineData(32, 3)]
    [InlineData(64, 4)]
    public void BuildScore_ShortNote_DrawsOneFlagPerBeamCount(int denominator, int expectedFlags)
    {
        var note = new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(denominator), 0, 0, Staff.Treble);

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes([note]), firstVisibleMeasure: 0);

        var rendered = Assert.Single(scene.Notes);
        Assert.Equal(expectedFlags, rendered.FlagCount);
        Assert.True(rendered.HasStem);
        Assert.True(rendered.IsFilled);
    }

    [Fact]
    public void BuildScore_BeamedThirtySecondNotes_DrawThreeBeams()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 0, 4), new NoteValue(32), 0, 0, Staff.Treble, BeamState: BeamState.Begin),
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(32), 0, 0.125, Staff.Treble, BeamState: BeamState.Continue),
            new(new Pitch(NoteLetter.E, 0, 4), new NoteValue(32), 0, 0.25, Staff.Treble, BeamState: BeamState.End),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        var beam = Assert.Single(scene.Beams);
        Assert.Equal(3, beam.Count);
        Assert.All(scene.Notes, note => Assert.Equal(0, note.FlagCount));
    }

    [Theory]
    [InlineData(ScoreBeamKind.ForwardHook, true)]
    [InlineData(ScoreBeamKind.BackwardHook, false)]
    public void BuildScore_SecondaryBeamHook_DrawsHookAndSuppressesTheFlag(
        ScoreBeamKind hookKind,
        bool extendsForward)
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 0, 4), new NoteValue(16), 0, 0, Staff.Treble, BeamState: BeamState.Begin)
            {
                Beams =
                [
                    new ScoreBeam(1, ScoreBeamKind.Begin),
                    new ScoreBeam(2, hookKind),
                ],
            },
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(8), 0, 0.5, Staff.Treble, BeamState: BeamState.End)
            {
                Beams = [new ScoreBeam(1, ScoreBeamKind.End)],
            },
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        var primaryBeam = Assert.Single(scene.Beams, beam => beam.Level == 0 && beam.Count == 1);
        var hook = Assert.Single(
            scene.Beams,
            beam => beam.Level == 1 && beam.Count == 1 && (beam.X1 > beam.X0) == extendsForward);
        double primarySlope = (primaryBeam.Y1 - primaryBeam.Y0) / (primaryBeam.X1 - primaryBeam.X0);
        double hookSlope = (hook.Y1 - hook.Y0) / (hook.X1 - hook.X0);
        Assert.Equal(primarySlope, hookSlope, precision: 6);
        Assert.Equal(0, scene.Notes.Single(note => note.Label == "C4").FlagCount);
    }

    // The last beat of measures 3 and 5 of "I Hope You Die": the notes' stems, and not the space a fixed length needs,
    // bound the partial beams, so the eighth in the middle keeps only its own beam.
    [Theory]
    [InlineData(1)]
    [InlineData(GrandStaffLayout.DefaultVisibleMeasureCount)]
    [InlineData(12)]
    public void BuildScore_SixteenthEighthSixteenth_KeepsBothHooksOnTheirSixteenthsHalfOfTheGap(int visibleMeasureCount)
    {
        ScoreNote[] notes =
        [
            BeamedNote(NoteLetter.C, 5, 16, 3, new(1, ScoreBeamKind.Begin), new(2, ScoreBeamKind.ForwardHook)),
            BeamedNote(NoteLetter.D, 5, 8, 3.25, new ScoreBeam(1, ScoreBeamKind.Continue)),
            BeamedNote(NoteLetter.E, 5, 16, 3.75, new(1, ScoreBeamKind.End), new(2, ScoreBeamKind.BackwardHook)),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(
            ScoreWithNotes(notes),
            firstVisibleMeasure: 0,
            visibleMeasureCount: visibleMeasureCount);

        double[] noteXs = scene.Notes.Select(note => note.X).Order().ToArray();
        GrandStaffBeam[] hooks = scene.Beams.Where(beam => beam.IsHook).OrderBy(beam => beam.X0).ToArray();
        Assert.Equal(2, hooks.Length);
        Assert.Equal(noteXs[0], hooks[0].X0, precision: 6);
        Assert.Equal((noteXs[0] + noteXs[1]) / 2, hooks[0].X1, precision: 6);
        Assert.Equal(noteXs[2], hooks[1].X0, precision: 6);
        Assert.Equal((noteXs[1] + noteXs[2]) / 2, hooks[1].X1, precision: 6);
    }

    [Fact]
    public void BuildScore_SixteenthBeforeDottedEighth_HookDoesNotPassTheLastNote()
    {
        ScoreNote[] notes =
        [
            BeamedNote(NoteLetter.G, 4, 16, 3, new(1, ScoreBeamKind.Begin), new(2, ScoreBeamKind.ForwardHook)),
            BeamedNote(NoteLetter.A, 4, 8, 3.25, new ScoreBeam(1, ScoreBeamKind.End)),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        GrandStaffBeam hook = Assert.Single(scene.Beams, beam => beam.IsHook);
        Assert.InRange(hook.X1, hook.X0, scene.Notes.Max(note => note.X));
    }

    [Fact]
    public void BuildScore_SecondaryBeamBetweenTwoNotes_IsNotAHook()
    {
        ScoreNote[] notes =
        [
            BeamedNote(NoteLetter.C, 5, 16, 3, new(1, ScoreBeamKind.Begin), new(2, ScoreBeamKind.Begin)),
            BeamedNote(NoteLetter.D, 5, 16, 3.25, new(1, ScoreBeamKind.Continue), new(2, ScoreBeamKind.End)),
            BeamedNote(NoteLetter.E, 5, 8, 3.5, new ScoreBeam(1, ScoreBeamKind.End)),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        Assert.Equal(2, scene.Beams.Count);
        Assert.All(scene.Beams, beam => Assert.False(beam.IsHook));
    }

    [Fact]
    public void BuildScore_HookUnderAnotherStaffsBeam_FollowsItsOwnBeam()
    {
        ScoreNote[] notes =
        [
            BeamedNote(NoteLetter.F, 4, 8, 0, new ScoreBeam(1, ScoreBeamKind.Begin)),
            BeamedNote(NoteLetter.F, 4, 8, 0.5, new ScoreBeam(1, ScoreBeamKind.End)),
            BeamedNote(NoteLetter.A, 2, 8, 0, new ScoreBeam(1, ScoreBeamKind.Begin)) with { Staff = Staff.Bass },
            BeamedNote(NoteLetter.C, 3, 16, 0.5, new(1, ScoreBeamKind.End), new(2, ScoreBeamKind.BackwardHook)) with
            {
                Staff = Staff.Bass,
            },
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        GrandStaffBeam hook = Assert.Single(scene.Beams, beam => beam.IsHook);
        GrandStaffBeam ownBeam = scene.Beams.Where(beam => beam.Level == 0).MinBy(beam => beam.Y0)!;
        Assert.Equal(
            (ownBeam.Y1 - ownBeam.Y0) / (ownBeam.X1 - ownBeam.X0),
            (hook.Y1 - hook.Y0) / (hook.X1 - hook.X0),
            precision: 5);
    }

    // Measure 16 of "I Hope You Die". Audiveris writes the beams on every note of a chord, MusicXML asks for them on its
    // first note only, and either way the chord is one stem under one beam.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BuildScore_BeamedChords_DrawOneBeamAndNoFlags(bool beamsOnEveryNote)
    {
        ScoreNote[] notes =
        [
            .. BeamedChord([(NoteLetter.E, 4), (NoteLetter.G, 4)], 8, 0, beamsOnEveryNote, new ScoreBeam(1, ScoreBeamKind.Begin)),
            .. BeamedChord(
                [(NoteLetter.E, 4), (NoteLetter.G, 4)],
                16,
                0.75,
                beamsOnEveryNote,
                new(1, ScoreBeamKind.End),
                new(2, ScoreBeamKind.BackwardHook)),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        Assert.All(scene.Notes, note => Assert.Equal(0, note.FlagCount));
        GrandStaffBeam beam = Assert.Single(scene.Beams, beam => !beam.IsHook);
        Assert.Equal(scene.Notes.Min(note => note.X), beam.X0, precision: 6);
        Assert.Equal(scene.Notes.Max(note => note.X), beam.X1, precision: 6);
        Assert.Equal(beam.Y0, beam.Y1, precision: 6);
        GrandStaffBeam hook = Assert.Single(scene.Beams, beam => beam.IsHook);
        Assert.Equal(scene.Notes.Max(note => note.X), hook.X0, precision: 6);
        Assert.InRange(hook.X1, scene.Notes.Min(note => note.X), hook.X0);
    }

    // The chord's note nearest the beam has the full stem; the others reach it along the same stem.
    [Theory]
    [InlineData(ScoreStemDirection.Up, "G4", true)]
    [InlineData(ScoreStemDirection.Up, "G4", false)]
    [InlineData(ScoreStemDirection.Down, "C4", true)]
    [InlineData(ScoreStemDirection.Down, "C4", false)]
    public void BuildScore_BeamedChord_MeasuresItsStemFromTheNoteNearestTheBeam(
        ScoreStemDirection stemDirection,
        string nearestNote,
        bool beamsOnEveryNote)
    {
        ScoreNote[] notes =
        [
            .. BeamedChord(
                [(NoteLetter.E, 4), (NoteLetter.C, 4), (NoteLetter.G, 4)],
                16,
                0,
                beamsOnEveryNote,
                new(1, ScoreBeamKind.Begin),
                new(2, ScoreBeamKind.Begin)),
            BeamedNote(NoteLetter.F, 4, 16, 0.25, new(1, ScoreBeamKind.End), new(2, ScoreBeamKind.End)),
        ];
        notes = notes.Select(note => note with { StemDirection = stemDirection }).ToArray();

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        int sign = stemDirection == ScoreStemDirection.Up ? 1 : -1;
        double stemEndY = scene.Notes.Single(note => note.Label == nearestNote).Y + (sign * GrandStaffLayout.StemLength);
        GrandStaffNote[] chord = scene.Notes.Where(note => note.Label != "F4").ToArray();
        Assert.Equal(3, chord.Length);
        Assert.All(chord, note => Assert.Equal(stemEndY, note.StemEndY!.Value, precision: 6));
        Assert.All(scene.Notes, note => Assert.Equal(0, note.FlagCount));
        Assert.Equal([0, 1], scene.Beams.Select(beam => beam.Level).Order());
        Assert.All(scene.Beams, beam => Assert.Equal(stemEndY, beam.Y0, precision: 6));
    }

    // Scores saved before beam levels were stored have only the primary BeamState.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BuildScore_BeamedChordsWithOnlyABeamState_DrawOneBeamAndNoFlags(bool beamsOnEveryNote)
    {
        ScoreNote[] notes =
        [
            .. BeamedChord([(NoteLetter.E, 4), (NoteLetter.G, 4)], 8, 0, beamsOnEveryNote, new ScoreBeam(1, ScoreBeamKind.Begin)),
            .. BeamedChord([(NoteLetter.E, 4), (NoteLetter.G, 4)], 8, 0.5, beamsOnEveryNote, new ScoreBeam(1, ScoreBeamKind.End)),
        ];
        notes = notes.Select(note => note with { Beams = [] }).ToArray();

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        GrandStaffBeam beam = Assert.Single(scene.Beams);
        Assert.Equal(beam.Y0, beam.Y1, precision: 6);
        Assert.All(scene.Notes, note => Assert.Equal(0, note.FlagCount));
    }

    private static ScoreNote[] BeamedChord(
        IReadOnlyList<(NoteLetter Letter, int Octave)> pitches,
        int denominator,
        double beatOffset,
        bool beamsOnEveryNote,
        params ScoreBeam[] beams) =>
        pitches
            .Select((pitch, index) =>
                BeamedNote(pitch.Letter, pitch.Octave, denominator, beatOffset, index == 0 || beamsOnEveryNote ? beams : []) with
                {
                    IsChordContinuation = index > 0,
                })
            .ToArray();

    private static ScoreNote BeamedNote(
        NoteLetter letter,
        int octave,
        int denominator,
        double beatOffset,
        params ScoreBeam[] beams) =>
        new(new Pitch(letter, 0, octave), new NoteValue(denominator), 0, beatOffset, Staff.Treble,
            BeamState: beams.FirstOrDefault()?.Kind switch
            {
                ScoreBeamKind.Begin => BeamState.Begin,
                ScoreBeamKind.Continue => BeamState.Continue,
                ScoreBeamKind.End => BeamState.End,
                _ => BeamState.None,
            })
        {
            Beams = beams,
        };

    [Fact]
    public void BuildScore_ImportedStemEndY_UsesTheMusicXmlStemEndpoint()
    {
        var note = new ScoreNote(
            new Pitch(NoteLetter.C, 0, 4),
            new NoteValue(4),
            0,
            0,
            Staff.Treble,
            StemDirection: ScoreStemDirection.Up)
        {
            StemEndYInTenths = 18.5,
        };

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes([note]), firstVisibleMeasure: 0);

        var rendered = Assert.Single(scene.Notes);
        double expectedStemEndY = GrandStaffLayout.SeparateStaffY(
            GrandStaffLayout.TrebleLineYs[^1] +
            (1.85 * (GrandStaffLayout.TrebleLineYs[1] - GrandStaffLayout.TrebleLineYs[0])),
            Staff.Treble);
        Assert.NotNull(rendered.StemEndY);
        Assert.Equal(expectedStemEndY, rendered.StemEndY.Value, precision: 6);
    }

    [Fact]
    public void BuildScore_WrittenTrebleRunEndingBelowMiddleC_KeepsEveryStemOnItsWrittenSideOfTheBeam()
    {
        // Beethoven's run in bar 10: its last note belongs on the bass staff by pitch, and its imported end does not.
        Pitch[] pitches =
        [
            new(NoteLetter.D, 0, 5), new(NoteLetter.B, 0, 4), new(NoteLetter.F, 0, 4), new(NoteLetter.D, 0, 4),
            new(NoteLetter.B, 0, 3),
        ];
        double[] endsInTenths = [20, 10, 0, -10, -20];
        ScoreNote[] notes =
        [
            .. pitches.Select((pitch, index) => new ScoreNote(
                pitch, new NoteValue(8), 0, index * 0.5, Staff.Treble, StemDirection: ScoreStemDirection.Up)
            {
                StemEndYInTenths = endsInTenths[index],
                Beams = [new ScoreBeam(1, index switch
                {
                    0 => ScoreBeamKind.Begin,
                    4 => ScoreBeamKind.End,
                    _ => ScoreBeamKind.Continue,
                })],
            }),
            new(new Pitch(NoteLetter.E, 0, 2), new NoteValue(4), 0, 0, Staff.Bass),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        AssertStemsClearTheirHeads(scene.Notes.Where(note => note.Label != "E2"), StemDirection.Up);
        GrandStaffBeam beam = Assert.Single(scene.Beams);
        Assert.True(beam.Y0 > scene.Notes.Single(note => note.Label == "D5").Y);
        Assert.Equal(beam.Y0, beam.Y1, precision: 6);
    }

    [Theory]
    [InlineData(ScoreStemDirection.Up, 4, 5, 4)]
    [InlineData(ScoreStemDirection.Down, 5, 4, 5)]
    public void BuildScore_BeamedMiddleNoteReachingPastTheLineBetweenTheEnds_MovesTheBeamOffItsHead(
        ScoreStemDirection stemDirection,
        int firstOctave,
        int middleOctave,
        int lastOctave)
    {
        ScoreNote[] notes =
        [
            .. new[] { firstOctave, middleOctave, lastOctave }.Select((octave, index) => new ScoreNote(
                new Pitch(NoteLetter.E, 0, octave), new NoteValue(8), 0, index * 0.5, Staff.Treble,
                BeamState: index switch { 0 => BeamState.Begin, 1 => BeamState.Continue, _ => BeamState.End },
                StemDirection: stemDirection)),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        AssertStemsClearTheirHeads(
            scene.Notes,
            stemDirection == ScoreStemDirection.Up ? StemDirection.Up : StemDirection.Down);
    }

    [Theory]
    [InlineData(ScoreStemDirection.Up, 4, 5, 1)]
    [InlineData(ScoreStemDirection.Up, 5, 4, -1)]
    [InlineData(ScoreStemDirection.Down, 4, 5, 1)]
    [InlineData(ScoreStemDirection.Down, 5, 4, -1)]
    public void BuildScore_BeamedOctaveLeaps_SlantTheBeamByOneStaffSpace(
        ScoreStemDirection stemDirection,
        int firstOctave,
        int lastOctave,
        int expectedRiseInStaffSpaces)
    {
        ScoreNote[] notes =
            CreateBeamedEighths([firstOctave, lastOctave, firstOctave, lastOctave], Staff.Treble, stemDirection);

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        AssertBeamRise(expectedRiseInStaffSpaces, Assert.Single(scene.Beams));
        AssertStemsClearTheirHeads(
            scene.Notes,
            stemDirection == ScoreStemDirection.Up ? StemDirection.Up : StemDirection.Down);
    }

    [Theory]
    // Beethoven's bar 16, where the left hand is printed in the treble clef under a level beam.
    [InlineData(14, 14, 0)]
    [InlineData(14, 19, 0.5)]
    public void BuildScore_BeamPrintedOnTheOtherStaff_KeepsItsPrintedSlant(
        double firstEndInTenths,
        double lastEndInTenths,
        double expectedRiseInStaffSpaces)
    {
        ScoreNote[] notes = CreateBeamedEighths([4, 5, 4, 5], Staff.Bass, ScoreStemDirection.Up);
        notes[0] = notes[0] with { StemEndYInTenths = firstEndInTenths };
        notes[^1] = notes[^1] with { StemEndYInTenths = lastEndInTenths };

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        AssertBeamRise(expectedRiseInStaffSpaces, Assert.Single(scene.Beams));
        AssertStemsClearTheirHeads(scene.Notes, StemDirection.Up);
    }

    private static ScoreNote[] CreateBeamedEighths(int[] octavesOfC, Staff staff, ScoreStemDirection stemDirection) =>
    [
        .. octavesOfC.Select((octave, index) => new ScoreNote(
            new Pitch(NoteLetter.C, 0, octave), new NoteValue(8), 0, index * 0.5, staff, StemDirection: stemDirection)
        {
            Beams = [new ScoreBeam(
                1,
                index == 0 ? ScoreBeamKind.Begin :
                index == octavesOfC.Length - 1 ? ScoreBeamKind.End :
                ScoreBeamKind.Continue)],
        }),
    ];

    private static void AssertBeamRise(double expectedInStaffSpaces, GrandStaffBeam beam) =>
        Assert.Equal(
            expectedInStaffSpaces,
            (beam.Y1 - beam.Y0) / GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble),
            precision: 4);

    private static void AssertStemsClearTheirHeads(IEnumerable<GrandStaffNote> notes, StemDirection direction)
    {
        double minimumLength = 2 * GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble);
        Assert.All(notes, note =>
        {
            Assert.Equal(direction, note.StemDirection);
            Assert.NotNull(note.StemEndY);
            double length = direction == StemDirection.Up ? note.StemEndY.Value - note.Y : note.Y - note.StemEndY.Value;
            Assert.True(length >= minimumLength - 1e-6, $"The stem of {note.Label} is {length} long.");
        });
    }

    [Fact]
    public void BuildScore_AdjacentVoicesWithWrittenStemDirections_KeepThoseDirections()
    {
        // Mozart bar 5: the recognized lower voice stems up and the upper one down, and their printed ends follow that.
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.A, 0, 4), new NoteValue(8), 0, 0, Staff.Treble, StemDirection: ScoreStemDirection.Up)
            {
                Voice = "1",
            },
            new(new Pitch(NoteLetter.B, 0, 4), new NoteValue(4), 0, 0, Staff.Treble, StemDirection: ScoreStemDirection.Down)
            {
                Voice = "2",
            },
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        Assert.Equal(StemDirection.Up, Assert.Single(scene.Notes, note => note.Label == "A4").StemDirection);
        Assert.Equal(StemDirection.Down, Assert.Single(scene.Notes, note => note.Label == "B4").StemDirection);
        Assert.NotEqual(scene.Notes[0].X, scene.Notes[1].X);
    }

    [Theory]
    // Bach's trills in bars 23, 25 and 29: on the top line, above it, and under it with the stem up.
    [InlineData(NoteLetter.F, 1, 5)]
    [InlineData(NoteLetter.G, 1, 5)]
    [InlineData(NoteLetter.A, 0, 5)]
    [InlineData(NoteLetter.B, 0, 4)]
    // A flat's stem reaches highest over its note.
    [InlineData(NoteLetter.G, -1, 5)]
    [InlineData(NoteLetter.G, -2, 5)]
    public void BuildScore_Trill_StandsClearAboveItsHeadAndAccidental(NoteLetter letter, int alter, int octave)
    {
        var note = new ScoreNote(
            new Pitch(letter, alter, octave), new NoteValue(4), 0, 0, Staff.Treble, Ornament: ScoreOrnament.TrillMark);

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes([note]), firstVisibleMeasure: 0);

        GrandStaffNote head = Assert.Single(scene.Notes);
        GrandStaffGlyph trill = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Ornament);
        double trillBottomY = trill.Y - (trill.Height!.Value / 2);
        Assert.Equal(head.X, trill.X);
        Assert.True(
            trillBottomY > head.Y + (0.5 * GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble)),
            "The trill touches its head.");
        Assert.All(
            scene.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.Accidental),
            accidental => Assert.True(
                trillBottomY > accidental.Y + (GrandStaffSceneBuilder.GetAccidentalInk(accidental.Text).Above *
                    GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble)),
                "The trill touches the accidental."));
    }

    [Fact]
    public void BuildScore_EveryMarkAtOnceOnOneNote_StacksThemWithoutOverlap()
    {
        var note = new ScoreNote(
            new Pitch(NoteLetter.G, 1, 5), new NoteValue(4), 0, 0, Staff.Treble,
            Fermata: ScoreFermata.Upright,
            Articulation: ScoreArticulation.Staccato | ScoreArticulation.Accent | ScoreArticulation.Tenuto,
            Ornament: ScoreOrnament.TrillMark | ScoreOrnament.InvertedMordent,
            AccidentalMark: ScoreAccidental.Sharp,
            StemDirection: ScoreStemDirection.Down);

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes([note]), firstVisibleMeasure: 0);

        GrandStaffGlyph[] marks =
        [
            .. scene.Glyphs.Where(glyph => glyph.Kind is GrandStaffGlyphKind.Fermata or GrandStaffGlyphKind.Articulation
                or GrandStaffGlyphKind.Ornament or GrandStaffGlyphKind.AccidentalMark).OrderBy(glyph => glyph.Y),
        ];
        Assert.Equal(7, marks.Length);
        Assert.Equal(GrandStaffGlyphKind.Fermata, marks[^1].Kind);
        Assert.All(marks.Zip(marks.Skip(1)), pair => Assert.True(
            pair.First.Y + (pair.First.Height!.Value / 2) <= pair.Second.Y - (pair.Second.Height!.Value / 2) + 1e-9,
            $"{pair.First.Kind} '{pair.First.Text}' runs into {pair.Second.Kind} '{pair.Second.Text}'."));
        Assert.True(Assert.Single(scene.Notes).FingeringY is null);
    }

    [Fact]
    public void BuildScore_MarksOnTheLowestChordNote_StandAboveTheWholeChord()
    {
        // MusicXML puts a chord's marks on its first note, which is the lowest one.
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 0, 5), new NoteValue(4), 0, 0, Staff.Treble,
                Fermata: ScoreFermata.Upright, Ornament: ScoreOrnament.TrillMark, StemDirection: ScoreStemDirection.Down),
            new(new Pitch(NoteLetter.C, 0, 6), new NoteValue(4), 0, 0, Staff.Treble,
                IsChordContinuation: true, StemDirection: ScoreStemDirection.Down),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        double topHeadY = scene.Notes.Max(note => note.Y) + (0.4 * GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble));
        GrandStaffGlyph[] marks =
        [
            .. scene.Glyphs.Where(glyph => glyph.Kind is GrandStaffGlyphKind.Ornament or GrandStaffGlyphKind.Fermata),
        ];
        Assert.Equal(2, marks.Length);
        Assert.All(marks, mark => Assert.True(mark.Y - (mark.Height!.Value / 2) > topHeadY));
    }

    private static ScoreMeasure SlurMeasure(ScoreSlur? slur, NoteLetter letter = NoteLetter.E, int octave = 4, Staff staff = Staff.Treble) =>
        new([new ScoreNote(new Pitch(letter, 0, octave), new NoteValue(1), 0, 0, staff, Slur: slur)], []);

    [Fact]
    public void BuildScore_SlurOverThreePages_IsDrawnOnEachOfThem()
    {
        Score score = TimedScore(
            SlurMeasure(new ScoreSlur(true, 1)), SlurMeasure(null), SlurMeasure(new ScoreSlur(false, 1)));
        GrandStaffScene[] pages =
        [
            .. Enumerable.Range(0, 3).Select(page =>
                GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: page, visibleMeasureCount: 1)),
        ];

        GrandStaffSlur[] slurs = [.. pages.Select(page => Assert.Single(page.Slurs))];

        Assert.Equal(pages[0].Notes[0].X, slurs[0].X0);
        Assert.Equal(GrandStaffLayout.ScoreX1, slurs[0].X1, precision: 6);
        Assert.Equal(GrandStaffLayout.ScoreX0, slurs[1].X0, precision: 6);
        Assert.Equal(GrandStaffLayout.ScoreX1, slurs[1].X1, precision: 6);
        Assert.Equal(GrandStaffLayout.ScoreX0, slurs[2].X0, precision: 6);
        Assert.Equal(pages[2].Notes[0].X, slurs[2].X1);
        Assert.Single(slurs.Select(slur => slur.CurveDirection).Distinct());
    }

    [Fact]
    public void BuildScore_SlurBetweenNotesDrawnOnDifferentStaves_JoinsThem()
    {
        // Chopin's melody rises from B3 to D sharp 4 on one written staff, and is drawn on two.
        Score score = TimedScore(
            SlurMeasure(new ScoreSlur(true, 1), NoteLetter.B, 3),
            SlurMeasure(new ScoreSlur(false, 1), NoteLetter.D, 4),
            SlurMeasure(null, NoteLetter.E, 2, Staff.Bass));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        GrandStaffSlur slur = Assert.Single(scene.Slurs);
        Assert.Equal((scene.Notes[0].X, scene.Notes[0].Y), (slur.X0, slur.Y0));
        Assert.Equal((scene.Notes[1].X, scene.Notes[1].Y), (slur.X1, slur.Y1));
        Assert.True(slur.Y1 - slur.Y0 > 4 * GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble));
    }

    [Fact]
    public void BuildScore_SlurWhoseStopWasNotRecognized_IsNotJoinedToTheNextSlursStop()
    {
        Score score = TimedScore(
            SlurMeasure(new ScoreSlur(true, 1)), SlurMeasure(new ScoreSlur(true, 1)), SlurMeasure(new ScoreSlur(false, 1)));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(scene.Notes[1].X, Assert.Single(scene.Slurs).X0);
        Assert.Empty(GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 1).Slurs);
    }

    [Fact]
    public void BuildScore_TieAndSlurLeavingARowShorterThanItsCanvas_EndAtTheRowsLastBarline()
    {
        // A pickup leaves the end of its row empty.
        ScoreMeasure pickup = new([TimedNote(0)], [], LengthInBeats: 1);
        ScoreMeasure leaving = new(
            [TimedNote(0, value: new NoteValue(1)) with { TiesToNext = true, Slur = new ScoreSlur(true, 1) }], []);
        ScoreMeasure arriving = new(
            [TimedNote(0, value: new NoteValue(2)), TimedNote(2, letter: NoteLetter.C, octave: 5) with { Slur = new ScoreSlur(false, 1) }], []);

        var scene = GrandStaffSceneBuilder.BuildScore(
            TimedScore(pickup, leaving, arriving), firstVisibleMeasure: 0, visibleMeasureCount: 2, drawTies: true);

        double lastBarlineX = BarlineXs(scene)[^1];
        Assert.True(lastBarlineX < GrandStaffLayout.ScoreX1 - 0.1);
        Assert.Equal(lastBarlineX, Assert.Single(scene.Ties).X1, precision: 6);
        Assert.Equal(lastBarlineX, Assert.Single(scene.Slurs).X1, precision: 6);
    }

    [Theory]
    [InlineData(ScoreStemDirection.Down, 2, true)]
    [InlineData(ScoreStemDirection.Up, 0, false)]
    public void BuildScore_StaccatoOnAChordsFirstNote_StandsOutsideTheHeadFarthestFromTheStem(
        ScoreStemDirection stemDirection, int nearestHeadIndex, bool isAbove)
    {
        NoteLetter[] letters = [NoteLetter.F, NoteLetter.A, NoteLetter.C];
        ScoreNote[] notes =
        [
            .. letters.Select((letter, index) => new ScoreNote(
                new Pitch(letter, 0, index == 2 ? 5 : 4), new NoteValue(4), 0, 0, Staff.Treble,
                IsChordContinuation: index > 0,
                StemDirection: stemDirection,
                Articulation: index == 0 ? ScoreArticulation.Staccato : null)),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        GrandStaffGlyph dot = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Articulation);
        double distance = (dot.Y - scene.Notes[nearestHeadIndex].Y) / GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble);
        Assert.InRange(isAbove ? distance : -distance, 0.99, 1.51);
    }

    [Theory]
    // A voice whose stems point down is the lower one, so the rest of the other voice goes over it, and the other way round.
    [InlineData(ScoreStemDirection.Down, Staff.Treble, true)]
    [InlineData(ScoreStemDirection.Up, Staff.Treble, false)]
    // Beethoven's bar 8: the left hand's chords are drawn on the treble staff, under the right hand's rest.
    [InlineData(ScoreStemDirection.Up, Staff.Bass, true)]
    public void BuildScore_RestAtTheOnsetOfAnotherVoice_StandsClearOfItsNotes(
        ScoreStemDirection stemDirection, Staff writtenStaff, bool isAbove)
    {
        ScoreNote note = new(
            new Pitch(NoteLetter.B, 0, 4), new NoteValue(4), 0, 1, writtenStaff, StemDirection: stemDirection)
        {
            Voice = "2",
        };
        ScoreMeasure measure = new(
            [TimedNote(0, value: new NoteValue(4)), note],
            [new ScoreRest(new NoteValue(4), 0, 1, Staff.Treble) { Voice = "1" }]);

        var scene = GrandStaffSceneBuilder.BuildScore(TimedScore(measure), firstVisibleMeasure: 0, drawRests: true);

        GrandStaffNote head = scene.Notes[1];
        GrandStaffGlyph rest = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Rest);
        double headReach = 0.5 * GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble);
        double lowestInk = rest.Y - (rest.Height!.Value / 2);
        double highestInk = rest.Y + (rest.Height!.Value / 2);
        Assert.Equal(isAbove, rest.Y > head.Y);
        Assert.True(isAbove ? lowestInk >= head.Y + headReach : highestInk <= head.Y - headReach);
        if (isAbove && stemDirection == ScoreStemDirection.Up)
        {
            Assert.True(lowestInk > (head.StemEndY ?? (head.Y + GrandStaffLayout.StemLength)));
        }

        if (head.LabelY is { } labelY)
        {
            Assert.True(lowestInk > labelY);
        }
    }

    [Fact]
    public void BuildScore_RestWithItsOwnVoiceOnly_StaysOnTheMiddleLine()
    {
        ScoreMeasure measure = new(
            [TimedNote(0), TimedNote(2)],
            [new ScoreRest(new NoteValue(4), 0, 1, Staff.Treble) { Voice = "1" }]);

        var scene = GrandStaffSceneBuilder.BuildScore(TimedScore(measure), firstVisibleMeasure: 0, drawRests: true);

        GrandStaffGlyph rest = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Rest);
        Assert.Equal(
            GrandStaffLayout.SeparateStaffY(GrandStaffLayout.TrebleLineYs[2], Staff.Treble), rest.Y, precision: 6);
    }

    [Theory]
    [InlineData(ScoreStemDirection.Up)]
    [InlineData(ScoreStemDirection.Down)]
    public void BuildScore_BeamAcrossTheStaves_LeavesTheNameAndFingeringRowsWhereTheyWere(ScoreStemDirection stemDirection)
    {
        Score CreateBeam(ScoreBeamKind? start, ScoreBeamKind? end) => ScoreWithNotes(
        [
            new(new Pitch(NoteLetter.D, 0, 5), new NoteValue(8), 0, 0, Staff.Treble, StemDirection: stemDirection)
            {
                Beams = start is { } first ? [new ScoreBeam(1, first)] : [],
            },
            new(new Pitch(NoteLetter.B, 0, 3), new NoteValue(8), 0, 0.5, Staff.Treble,
                StemDirection: stemDirection, Fingering: new ScoreFingering(1))
            {
                Beams = end is { } last ? [new ScoreBeam(1, last)] : [],
            },
            new(new Pitch(NoteLetter.E, 0, 2), new NoteValue(4), 0, 0, Staff.Bass),
        ]);

        var beamed = GrandStaffSceneBuilder.BuildScore(
            CreateBeam(ScoreBeamKind.Begin, ScoreBeamKind.End), firstVisibleMeasure: 0);
        var flagged = GrandStaffSceneBuilder.BuildScore(CreateBeam(null, null), firstVisibleMeasure: 0);

        Assert.Single(beamed.Beams);
        double trebleBottomY = beamed.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).Take(5).Min(line => line.Y0);
        double fingeringY = Assert.Single(beamed.Notes, note => note.Fingering is not null).FingeringY!.Value;
        Assert.True(fingeringY < trebleBottomY);
        Assert.True(Math.Abs(beamed.Notes[0].LabelY!.Value - flagged.Notes[0].LabelY!.Value) <
            2 * GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble));
        Assert.True(beamed.Notes[0].LabelY!.Value < trebleBottomY);
    }

    private static NoteValue Triplet(int denominator, int dots = 0) => new(denominator, dots, 3, 2);

    private static ScoreNote TripletNote(NoteLetter letter, int denominator, double beat, ScoreBeamKind? beam = null) =>
        new(new Pitch(letter, 0, 4), Triplet(denominator), 0, beat, Staff.Treble)
        {
            Voice = "1",
            Beams = beam is { } kind ? [new ScoreBeam(1, kind)] : [],
        };

    public static TheoryData<string, ScoreNote[], ScoreRest[]> TupletsThatABeamDoesNotHold => new()
    {
        {
            "quarters",
            [TripletNote(NoteLetter.G, 4, 0), TripletNote(NoteLetter.A, 4, 2.0 / 3), TripletNote(NoteLetter.B, 4, 4.0 / 3)],
            []
        },
        {
            "unequal values",
            [TripletNote(NoteLetter.G, 4, 0), TripletNote(NoteLetter.A, 8, 2.0 / 3)],
            []
        },
        {
            "a rest before a beam",
            [
                TripletNote(NoteLetter.G, 8, 1.0 / 3, ScoreBeamKind.Begin),
                TripletNote(NoteLetter.A, 8, 2.0 / 3, ScoreBeamKind.End),
            ],
            [new ScoreRest(Triplet(8), 0, 0, Staff.Treble) { Voice = "1" }]
        },
    };

    [Theory]
    [MemberData(nameof(TupletsThatABeamDoesNotHold))]
    public void BuildScore_TupletThatABeamDoesNotHold_GetsOneBracketOverAllOfIt(string name, ScoreNote[] notes, ScoreRest[] rests)
    {
        var score = new Score(name, new TimeSignature(2, new NoteValue(4)), new Tempo(60), 0, [new ScoreMeasure(notes, rests)]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, drawRests: true);

        GrandStaffTupletBracket bracket = Assert.Single(scene.TupletBrackets);
        Assert.Equal("3", bracket.Text);
        Assert.DoesNotContain(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Tuplet);
        double[] xs = [.. scene.Notes.Select(note => note.X), .. scene.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.Rest).Select(glyph => glyph.X)];
        Assert.Equal(xs.Min(), bracket.X0, precision: 6);
        Assert.Equal(xs.Max(), bracket.X1, precision: 6);
        Assert.All(scene.Notes, note => Assert.True(
            bracket.Y > Math.Max(note.Y, note.StemEndY ?? note.Y + GrandStaffLayout.StemLength)));
    }

    [Fact]
    public void BuildScore_TwoTripletsUnderOneBeam_NumbersEachInItsMiddle()
    {
        NoteLetter[] letters = [NoteLetter.D, NoteLetter.E, NoteLetter.F, NoteLetter.G, NoteLetter.F, NoteLetter.E];
        ScoreNote[] notes =
        [
            .. letters.Select((letter, index) => TripletNote(
                letter,
                8,
                index / 3.0,
                index == 0 ? ScoreBeamKind.Begin : index == 5 ? ScoreBeamKind.End : ScoreBeamKind.Continue)),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        var numerals = scene.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.Tuplet).ToArray();
        Assert.Equal(["3", "3"], numerals.Select(numeral => numeral.Text));
        Assert.Equal((scene.Notes[0].X + scene.Notes[2].X) / 2, numerals[0].X, precision: 6);
        Assert.Equal((scene.Notes[3].X + scene.Notes[5].X) / 2, numerals[1].X, precision: 6);
        Assert.Empty(scene.TupletBrackets);
    }

    [Fact]
    public void BuildScore_TupletBracket_KeepsTheFingeringAboveItAndLeavesTheOtherVoiceOut()
    {
        ScoreNote[] notes =
        [
            TripletNote(NoteLetter.G, 4, 0) with { Fingering = new ScoreFingering(1) },
            TripletNote(NoteLetter.A, 4, 2.0 / 3),
            TripletNote(NoteLetter.B, 4, 4.0 / 3),
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(4), 0, 0, Staff.Treble) { Voice = "2" },
            new(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 1, Staff.Treble) { Voice = "2" },
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        GrandStaffTupletBracket bracket = Assert.Single(scene.TupletBrackets);
        double fingeringY = Assert.Single(scene.Notes, note => note.Fingering is not null).FingeringY!.Value;
        Assert.True(fingeringY > bracket.Y + GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble));
    }

    // Unicode has no mordents: it has the strokes they are written with, which the music font joins into one sign.
    [Theory]
    [InlineData(ScoreOrnament.TrillMark, "tr")]
    [InlineData(ScoreOrnament.Turn, "\U0001D197")]
    [InlineData(ScoreOrnament.InvertedTurn, "\U0001D198")]
    [InlineData(ScoreOrnament.InvertedMordent, "\U0001D19C\U0001D19D")]
    [InlineData(ScoreOrnament.Mordent, "\U0001D19C\U0001D1A0\U0001D19D")]
    [InlineData(ScoreOrnament.Shake, "\U0001D19C\U0001D19C\U0001D19D")]
    public void BuildScore_Ornament_IsDrawnWithItsOwnSign(ScoreOrnament ornament, string sign)
    {
        var note = new ScoreNote(new Pitch(NoteLetter.G, 0, 4), new NoteValue(4), 0, 0, Staff.Treble) { Ornament = ornament };

        var scene = GrandStaffSceneBuilder.BuildScore(SingleNoteScore(note), firstVisibleMeasure: 0);

        Assert.Equal(sign, Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Ornament).Text);
    }

    private static ScoreNote BeamedSixteenth(
        NoteLetter letter, double beat, ScoreStemDirection direction, ScoreBeamKind kind, string voice, bool isChordContinuation = false) =>
        new(new Pitch(letter, 0, 4), new NoteValue(16), 0, beat, Staff.Treble,
            IsChordContinuation: isChordContinuation, StemDirection: direction)
        {
            Voice = voice,
            Beams = [new ScoreBeam(1, kind), new ScoreBeam(2, kind)],
        };

    [Fact]
    public void BuildScore_BeamedVoicePushedAsideByAnother_KeepsItsBeamsOnItsStems()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.G, 0, 4), new NoteValue(4), 0, 0, Staff.Treble, StemDirection: ScoreStemDirection.Down) { Voice = "1" },
            BeamedSixteenth(NoteLetter.G, 0, ScoreStemDirection.Up, ScoreBeamKind.Begin, "2"),
            BeamedSixteenth(NoteLetter.B, 0.25, ScoreStemDirection.Up, ScoreBeamKind.End, "2"),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        GrandStaffNote[] beamed = [.. scene.Notes.Where(note => note.StemDirection == StemDirection.Up)];
        Assert.NotEqual(scene.Notes.Single(note => note.StemDirection == StemDirection.Down).X, beamed[0].X);
        Assert.Equal(2, scene.Beams.Count);
        Assert.All(scene.Beams, beam => Assert.Equal((beamed[0].X, beamed[1].X), (beam.X0, beam.X1)));
    }

    [Theory]
    [InlineData(ScoreStemDirection.Up)]
    [InlineData(ScoreStemDirection.Down)]
    public void BuildScore_BeamedChordWithASecond_PutsItsHeadsOnBothSidesOfOneStem(ScoreStemDirection direction)
    {
        ScoreNote[] notes =
        [
            BeamedSixteenth(NoteLetter.G, 0, direction, ScoreBeamKind.Begin, "1"),
            BeamedSixteenth(NoteLetter.A, 0, direction, ScoreBeamKind.Begin, "1", isChordContinuation: true),
            BeamedSixteenth(NoteLetter.B, 1, direction, ScoreBeamKind.End, "1"),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        GrandStaffNote lower = scene.Notes.Single(note => note.Label == "G4");
        GrandStaffNote upper = scene.Notes.Single(note => note.Label == "A4");
        bool isUp = direction == ScoreStemDirection.Up;
        // The head farther from the beam is on the stem's usual side and carries it; the other one stands across.
        Assert.Equal((isUp, !isUp), (lower.HasStem, upper.HasStem));
        Assert.True(upper.X > lower.X);
        Assert.Equal(isUp ? lower.X : upper.X, scene.Beams[0].X0);
    }

    [Theory]
    // Chopin's bars 2 and 11: the bass note's mark stands where its stem ends, in the middle of the triplets' chord.
    [InlineData(ScoreArticulation.Tenuto, null, NoteLetter.B, 3, true)]
    [InlineData(null, ScoreFermata.Upright, NoteLetter.B, 3, true)]
    // With room between the voices the mark stays with its own note, under the other one's.
    [InlineData(ScoreArticulation.Tenuto, null, NoteLetter.C, 5, false)]
    public void BuildScore_MarkOverALowerVoice_StandsClearOfTheOtherVoicesHeads(
        ScoreArticulation? articulation, ScoreFermata? fermata, NoteLetter upperLetter, int upperOctave, bool isAboveBoth)
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 0, 3), new NoteValue(4), 0, 0, Staff.Bass,
                Articulation: articulation, Fermata: fermata, StemDirection: ScoreStemDirection.Up) { Voice = "2" },
            new(new Pitch(upperLetter, 0, upperOctave), new NoteValue(4), 0, 0, Staff.Bass,
                StemDirection: ScoreStemDirection.Down) { Voice = "1" },
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        GrandStaffGlyph mark = Assert.Single(
            scene.Glyphs, glyph => glyph.Kind is GrandStaffGlyphKind.Articulation or GrandStaffGlyphKind.Fermata);
        double reach = (mark.Height!.Value / 2) + (0.5 * GrandStaffLayout.GetRenderedStaffSpace(Staff.Bass) * scene.VerticalFitScale);
        GrandStaffNote upperHead = scene.Notes[1];
        Assert.All(scene.Notes, head => Assert.True(Math.Abs(mark.Y - head.Y) >= reach, $"The mark is on {head.Label}."));
        Assert.Equal(isAboveBoth, mark.Y > upperHead.Y);
    }

    [Theory]
    // Beethoven's bars 9 and 16: the left hand's chord drawn on the treble staff, two steps under and over the right hand's.
    [InlineData(ScoreStemDirection.Down, NoteLetter.D, 5, NoteLetter.F, 5)]
    [InlineData(ScoreStemDirection.Up, NoteLetter.F, 4, NoteLetter.D, 4)]
    public void BuildScore_StaccatoBesideAnotherVoicesHead_StandsOutsideThatHead(
        ScoreStemDirection stemDirection, NoteLetter letter, int octave, NoteLetter otherLetter, int otherOctave)
    {
        ScoreNote[] notes =
        [
            new(new Pitch(letter, 0, octave), new NoteValue(4), 0, 0, Staff.Treble,
                Articulation: ScoreArticulation.Staccato, StemDirection: stemDirection) { Voice = "1" },
            new(new Pitch(otherLetter, 0, otherOctave), new NoteValue(4), 0, 0, Staff.Treble,
                StemDirection: stemDirection) { Voice = "2" },
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        GrandStaffGlyph dot = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Articulation);
        double distance = (dot.Y - scene.Notes[1].Y) / GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble);
        Assert.InRange(stemDirection == ScoreStemDirection.Down ? distance : -distance, 0.99, 1.51);
    }

    [Fact]
    public void BuildScore_MarkOverAWholeNote_StandsWhereItDoesOverNoStem()
    {
        GrandStaffGlyph AccentOver(int denominator) => Assert.Single(
            GrandStaffSceneBuilder.BuildScore(
                ScoreWithNotes([new(
                    new Pitch(NoteLetter.G, 0, 4), new NoteValue(denominator), 0, 0, Staff.Treble, Articulation: ScoreArticulation.Accent)]),
                firstVisibleMeasure: 0).Glyphs,
            glyph => glyph.Kind == GrandStaffGlyphKind.Articulation);

        // A half G4 has its stem up past the top line's reach of the accent; a whole one has none.
        Assert.True(AccentOver(1).Y < AccentOver(2).Y);
    }

    [Fact]
    public void BuildScore_TenutoAndAccent_StandClearOfEachOther()
    {
        var scene = GrandStaffSceneBuilder.BuildScore(
            ScoreWithNotes([NoteAt(0, articulation: ScoreArticulation.Tenuto | ScoreArticulation.Accent)]), firstVisibleMeasure: 0);

        GrandStaffGlyph tenuto = scene.Glyphs.Single(glyph => glyph.Text == "–");
        GrandStaffGlyph accent = scene.Glyphs.Single(glyph => glyph.Text == ">");
        Assert.True(Math.Abs(accent.Y - tenuto.Y) > (accent.Height!.Value + tenuto.Height!.Value) / 2);
    }
}
