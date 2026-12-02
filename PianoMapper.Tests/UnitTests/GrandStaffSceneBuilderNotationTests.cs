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
        Assert.InRange(mark.Height!.Value, 0.2 * staffSpace, 0.4 * staffSpace);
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

    // A narrow row whose measure starts with the flag of a down stem: its room pushes the dotted note towards the note after
    // it, and three quarters of their even gap (what any two heads keep) would leave the dot no place between them.
    [Theory]
    [InlineData(NoteLetter.G, 4, true)] // the dotted note's own pitch
    [InlineData(NoteLetter.B, 4, true)] // half a space above its dot
    [InlineData(NoteLetter.D, 5, false)] // far above its dot, so there is nothing to make room for
    public void BuildScore_CrowdedNarrowMeasure_KeepsRoomForADotOnlyBeforeAHeadItCouldMeet(
        NoteLetter nextLetter, int nextOctave, bool keepsRoom)
    {
        var scene = GrandStaffSceneBuilder.BuildScore(
            ScoreWithNotes(CrowdedMeasure(StemDown(DottedEighth(NoteLetter.G, 4)), At(nextLetter, nextOctave, 0.75))),
            firstVisibleMeasure: 0,
            visibleMeasureCount: 10);

        Assert.Equal(keepsRoom, scene.Notes[1].X - scene.Notes[0].X > 0.0269);
    }

    // The other notes of a very narrow measure need what is left, so the dotted one is held to its own part of the time.
    [Theory]
    [InlineData(8)]
    [InlineData(10)]
    [InlineData(12)]
    public void BuildScore_CrowdedNarrowMeasure_GivesADottedNoteNoMoreThanItsShareOfTheMeasure(int visibleMeasureCount)
    {
        var parts = GrandStaffSceneBuilder.BuildStaticScoreParts(
            ScoreWithNotes(CrowdedMeasure(StemDown(DottedEighth(NoteLetter.G, 4)), At(NoteLetter.G, 4, 0.75))),
            firstVisibleMeasure: 0,
            visibleMeasureCount: visibleMeasureCount);

        double measureWidth = 1.52 / visibleMeasureCount;
        double share = measureWidth * 0.75 / 4;
        Assert.Equal(Math.Min(0.027, share), parts.Notes[1].X - parts.Notes[0].X, tolerance: 0.00001);
        Assert.InRange(parts.Notes.Max(note => note.X), -0.56, -0.56 + measureWidth - 0.0146 + 1e-6);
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

    private static ScoreNote StemDown(ScoreNote note) => note with { StemDirection = ScoreStemDirection.Down };

    private static ScoreNote DottedEighth(NoteLetter letter, int octave) =>
        new(new Pitch(letter, 0, octave), new NoteValue(8, dots: 1), 0, 0, Staff.Treble);

    private static ScoreNote At(NoteLetter letter, int octave, double beatOffset, int alter = 0) =>
        new(new Pitch(letter, alter, octave), new NoteValue(16), 0, beatOffset, Staff.Treble);

    // A stem-down 2nd has its lower head left of the stem. On the first beat it used to land on the barline.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void BuildScore_MeasureStartingWithAHeadLeftOfItsStem_KeepsThatHeadAsFarFromTheBarlineAsAnyFirstHead(int measureIndex)
    {
        var plain = BuildTwoMeasures(measureIndex, Chord(ScoreStemDirection.Down, isBeamed: false, NoteLetter.C, NoteLetter.E));
        var second = BuildTwoMeasures(measureIndex, Chord(ScoreStemDirection.Down, isBeamed: false, NoteLetter.C, NoteLetter.D));

        double FirstHeadX(GrandStaffScene scene) =>
            scene.Notes.Where(note => note.Address!.Value.MeasureIndex == measureIndex).Min(note => note.X);
        Assert.Equal(FirstHeadX(plain), FirstHeadX(second), precision: 5);
        // Only that measure makes room: the other one is where it was.
        Assert.Equal(
            plain.Notes.Where(note => note.Address!.Value.MeasureIndex != measureIndex).Select(note => note.X),
            second.Notes.Where(note => note.Address!.Value.MeasureIndex != measureIndex).Select(note => note.X));
    }

    // Nothing is left of the stem here, so nothing moves: a stem-up 2nd has its upper head on the right, a beamed chord's
    // heads stay together, and a 2nd later in the measure has no barline to land on.
    [Theory]
    [InlineData(ScoreStemDirection.Up, false, 0)]
    [InlineData(ScoreStemDirection.Down, true, 0)]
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
}
