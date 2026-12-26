using PianoMapper.Music;
using PianoMapper.Rendering;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

// Where a measure's heads stand beside its even time axis.
public sealed partial class GrandStaffSceneBuilderTests
{
    private const double HeadInset = 0.0146;

    private static ScoreNote TimedNote(
        double beat, Staff staff = Staff.Treble, NoteValue? value = null, NoteLetter letter = NoteLetter.B, int alter = 0, int? octave = null) =>
        new(new Pitch(letter, alter, octave ?? (staff == Staff.Treble ? 4 : 2)), value ?? new NoteValue(4), 0, beat, staff);

    private static Score TimedScore(params ScoreMeasure[] measures) =>
        new(
            "time axis",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                .. measures.Select((measure, index) => measure with
                {
                    Notes = [.. measure.Notes.Select(note => note with { MeasureIndex = index })],
                }),
            ]);

    private static double[] HeadXs(GrandStaffScene scene, int measureIndex) =>
        [.. scene.Notes.Where(note => note.Address!.Value.MeasureIndex == measureIndex).Select(note => note.X)];

    private static void AssertHeads(double[] expected, double[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (int index = 0; index < expected.Length; index++)
        {
            Assert.Equal(expected[index], actual[index], precision: 6);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(12)]
    public void BuildScore_MeasuresOfQuarters_StandJustRightOfTheirQuartersOfTheMeasure(int perRow)
    {
        ScoreMeasure measure = new([.. Enumerable.Range(0, 4).Select(beat => TimedNote(beat))], []);

        var scene = GrandStaffSceneBuilder.BuildScore(
            TimedScore([.. Enumerable.Repeat(measure, perRow + 1)]), firstVisibleMeasure: 0, visibleMeasureCount: perRow);

        double width = (GrandStaffLayout.ScoreX1 - GrandStaffLayout.ScoreX0) / perRow;
        for (int index = 0; index < perRow; index++)
        {
            AssertHeads(
                [.. Enumerable.Range(0, 4).Select(beat => GrandStaffLayout.ScoreX0 + (width * (index + (beat / 4.0))) + HeadInset)],
                HeadXs(scene, index));
        }
    }

    [Fact]
    public void BuildScore_OneBeatPickup_SpreadsItsHeadsOverItsOwnLength()
    {
        ScoreMeasure pickup = new(
            [TimedNote(0), TimedNote(0.5)],
            [],
            LengthInBeats: 1);
        ScoreMeasure full = new([.. Enumerable.Range(0, 4).Select(beat => TimedNote(beat))], []);

        var scene = GrandStaffSceneBuilder.BuildScore(TimedScore(pickup, full), firstVisibleMeasure: 0);

        // A beat is 0.085 wide in a row of five, and the pickup takes one.
        AssertHeads([-0.74 + HeadInset, -0.6975 + HeadInset], HeadXs(scene, 0));
        AssertHeads([.. Enumerable.Range(0, 4).Select(beat => -0.655 + (beat * 0.085) + HeadInset)], HeadXs(scene, 1));
    }

    [Fact]
    public void BuildScore_FiveBeatMeasureInFourFour_SpreadsItsHeadsOverItsOwnLength()
    {
        ScoreMeasure five = new([.. Enumerable.Range(0, 5).Select(beat => TimedNote(beat))], [], LengthInBeats: 5);

        var scene = GrandStaffSceneBuilder.BuildScore(TimedScore(five), firstVisibleMeasure: 0);

        // It takes one measure of the row, 0.34, so a beat of it is 0.068.
        AssertHeads([.. Enumerable.Range(0, 5).Select(beat => -0.74 + (beat * 0.068) + HeadInset)], HeadXs(scene, 0));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(12)]
    public void BuildScore_MeasureWithAKeyChangeAndRepeatSigns_KeepsItsHeadsOnTheAxisBetweenThem(int perRow)
    {
        ScoreNote[] quarters = [.. Enumerable.Range(0, 4).Select(beat => TimedNote(beat, letter: NoteLetter.G))];
        ScoreMeasure plain = new(quarters, []);
        Score score = TimedScore(
            plain,
            new ScoreMeasure(quarters, [], KeyFifths: 1, LeftBarline: forwardRepeat, RightBarline: backwardRepeat),
            plain);

        var parts = GrandStaffSceneBuilder.BuildStaticScoreParts(
            score, firstVisibleMeasure: perRow == 1 ? 1 : 0, visibleMeasureCount: perRow);

        ScoreNotationMeasureLayout layout = parts.NotationMeasureLayouts[1];
        double[] signs = [.. parts.Lines.Where(IsRepeatSign).Select(line => line.X0).Order()];
        double[] xs = [.. parts.Notes.Where(note => note.Address!.Value.MeasureIndex == 1).Select(note => note.X)];
        Assert.True(layout.StartX > signs[0] && layout.EndX < signs[1]);
        Assert.True(xs[0] > layout.StartX && xs[^1] < layout.EndX);
        // In a row of twelve the last head would be past the axis, so all of them stand a little closer.
        double beatWidth = (layout.EndX - layout.StartX) / 4;
        double leastGap = beatWidth * (perRow == 12 ? 0.75 : 1);
        Assert.All(xs.Zip(xs.Skip(1)), pair => Assert.InRange(pair.Second - pair.First, leastGap - 1e-6, beatWidth + 1e-6));
        double[] keyXs =
        [
            .. parts.Glyphs
                .Where(glyph => glyph.Kind == GrandStaffGlyphKind.KeySignature && glyph.X > signs[0])
                .Select(glyph => glyph.X),
        ];
        Assert.Equal(perRow > 1, keyXs.Length > 0);
        Assert.All(keyXs, x => Assert.True(x < layout.StartX));
    }

    [Fact]
    public void BuildScore_AccidentalOnOneStaff_LeavesTheNotesOfTheOtherStaffWhereTheyAre()
    {
        ScoreNote[] Notes(int alter) =>
        [
            TimedNote(0, value: new NoteValue(2, 1)),
            TimedNote(3, letter: NoteLetter.F, alter: alter),
            .. Enumerable.Range(0, 8).Select(index => TimedNote(index / 2.0, Staff.Bass, new NoteValue(8))),
        ];

        var plain = GrandStaffSceneBuilder.BuildScore(TimedScore(new ScoreMeasure(Notes(0), [])), firstVisibleMeasure: 0);
        var sharp = GrandStaffSceneBuilder.BuildScore(TimedScore(new ScoreMeasure(Notes(1), [])), firstVisibleMeasure: 0);

        Assert.Single(sharp.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Accidental);
        Assert.Equal(HeadXs(plain, 0), HeadXs(sharp, 0));
    }

    [Fact]
    public void BuildScore_AccidentalCloseToTheNoteBeforeItOnItsStaff_KeepsItsRoomFromThatNote()
    {
        ScoreNote[] notes =
        [
            .. Enumerable.Range(0, 8).Select(index => TimedNote(
                index / 2.0, letter: index == 4 ? NoteLetter.F : NoteLetter.B, alter: index == 4 ? 1 : 0)),
        ];

        double[] xs = HeadXs(
            GrandStaffSceneBuilder.BuildScore(
                TimedScore(new ScoreMeasure(notes, []), new ScoreMeasure([], [])), firstVisibleMeasure: 0),
            0);

        // An eighth is 0.0425 wide; the missing 0.0025 comes from both sides and from nobody else.
        double[] expected = [.. Enumerable.Range(0, 8).Select(index => -0.74 + (index * 0.0425) + HeadInset)];
        expected[3] -= 0.00125;
        expected[4] += 0.00125;
        AssertHeads(expected, xs);
    }

    [Fact]
    public void BuildScore_SecondInTwoVoices_KeepsItsRoomFromBothNeighboursOnItsStaff()
    {
        ScoreNote[] notes =
        [
            .. Enumerable.Range(0, 8).Select(index => TimedNote(index / 2.0, value: new NoteValue(8))),
            TimedNote(2, letter: NoteLetter.A, value: new NoteValue(2)),
        ];

        double[] xs = [.. GrandStaffSceneBuilder
            .BuildScore(TimedScore(new ScoreMeasure(notes, [])), firstVisibleMeasure: 0, visibleMeasureCount: 8)
            .Notes.Where(note => note.Label == "B4").Select(note => note.X).Order()];

        // At eight per row an eighth is 0.02375; a head and its displaced neighbour need 0.0362. The moved head of beat 2
        // is drawn 0.0165, a half note's second, right of its place.
        Assert.Equal(8, xs.Length);
        Assert.Equal(0.0362, xs[4] - 0.0165 - xs[3], precision: 4);
        Assert.Equal(0.0362, xs[5] - (xs[4] - 0.0165), precision: 4);
    }

    [Fact]
    public void BuildScore_RestThatIsDrawn_KeepsItsRoomFromTheNotesBesideIt()
    {
        ScoreMeasure measure = new(
            [.. Enumerable.Range(0, 16).Where(index => index != 6).Select(index => TimedNote(index / 4.0, value: new NoteValue(16)))],
            [new ScoreRest(new NoteValue(16), 0, 1.5, Staff.Treble)]);

        var scene = GrandStaffSceneBuilder.BuildScore(
            TimedScore(measure), firstVisibleMeasure: 0, visibleMeasureCount: 6, drawRests: true);
        var without = GrandStaffSceneBuilder.BuildScore(TimedScore(measure), firstVisibleMeasure: 0, visibleMeasureCount: 6);

        double restX = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Rest).X;
        // Two half heads and half a pixel, where an even sixteenth at six per row is 0.0177.
        Assert.Equal(0.0212, restX - scene.Notes[5].X, precision: 5);
        Assert.Equal(0.0212, scene.Notes[6].X - restX, precision: 5);
        Assert.Equal(1.70 / 6 / 8, without.Notes[6].X - without.Notes[5].X, precision: 5);
    }

    [Fact]
    public void BuildScore_WholeMeasureRestBesideAKeyChange_IsCentredInTheMeasuresTime()
    {
        ScoreMeasure plain = new([TimedNote(0)], []);
        Score score = TimedScore(
            plain,
            new ScoreMeasure([], [new ScoreRest(new NoteValue(1), 1, 0, Staff.Treble, IsMeasureRest: true)], KeyFifths: 3));

        var parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0, drawRests: true);

        ScoreNotationMeasureLayout layout = parts.NotationMeasureLayouts[1];
        Assert.Equal(
            (layout.StartX + layout.EndX) / 2,
            Assert.Single(parts.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Rest).X,
            precision: 6);
    }

    // The two canvases a score is drawn on, 240 and 304 px high: pixels per scene-X unit, and a staff space in pixels.
    public static TheoryData<double, double, int> Canvases() => new()
    {
        { 446, 7.53, 0 },
        { 446, 7.53, 1 },
        { 887, 9.89, 0 },
        { 887, 9.89, 1 },
    };

    // canvas.js draws a flag right of its stem whichever way the stem points, as engraved, so the flag of a down stem stays
    // over its own head and keeps the note no further from the barline than the same note without a flag.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void BuildScore_FirstNoteWithADownStemFlag_StandsWhereTheSameNoteWithoutAFlagStands(int measureIndex)
    {
        ScoreMeasure plain = new([TimedNote(0)], []);
        ScoreMeasure flagged = new([TimedNote(0, value: new NoteValue(8), letter: NoteLetter.D, octave: 5)], []);
        ScoreMeasure unflagged = new([TimedNote(0, letter: NoteLetter.D, octave: 5)], []);

        var scene = GrandStaffSceneBuilder.BuildScore(
            TimedScore(measureIndex == 0 ? [flagged, plain] : [plain, flagged]), firstVisibleMeasure: 0);
        var unflaggedScene = GrandStaffSceneBuilder.BuildScore(
            TimedScore(measureIndex == 0 ? [unflagged, plain] : [plain, unflagged]), firstVisibleMeasure: 0);

        GrandStaffNote note = scene.Notes[measureIndex];
        Assert.Equal((StemDirection.Down, 1), (note.StemDirection, note.FlagCount));
        Assert.Equal(unflaggedScene.Notes[measureIndex].X, note.X, precision: 6);
    }

    [Theory]
    [MemberData(nameof(Canvases))]
    public void BuildScore_FirstChordWithAHeadLeftOfItsFlaggedStem_KeepsThatHeadOffTheBarline(
        double pixelsPerUnit, double staffSpace, int measureIndex)
    {
        ScoreMeasure plain = new([TimedNote(0)], []);
        ScoreMeasure second = new(Chord(ScoreStemDirection.Down, isBeamed: false, NoteLetter.C, NoteLetter.D), []);

        var scene = GrandStaffSceneBuilder.BuildScore(
            TimedScore(measureIndex == 0 ? [second, plain] : [plain, second]), firstVisibleMeasure: 0);

        double headX = HeadXs(scene, measureIndex).Min();
        double headLeft = (headX * pixelsPerUnit) - (0.6 * staffSpace);
        Assert.True(headLeft - BarlineBeforePixels(scene, headX, pixelsPerUnit) >= 1);
    }

    [Theory]
    [MemberData(nameof(Canvases))]
    public void BuildScore_FirstNoteWithAnAccidentalAndADownStem_KeepsTheAccidentalOffTheBarline(
        double pixelsPerUnit, double staffSpace, int measureIndex)
    {
        ScoreMeasure plain = new([TimedNote(0)], []);
        ScoreMeasure sharp = new([TimedNote(0, letter: NoteLetter.D, alter: 1, octave: 5)], []);

        var scene = GrandStaffSceneBuilder.BuildScore(
            TimedScore(measureIndex == 0 ? [sharp, plain] : [plain, sharp]), firstVisibleMeasure: 0);

        // A sharp's ink reaches 0.476 staff space left of its centre (3.6 px on the smaller canvas).
        double x = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Accidental).X;
        double inkLeft = (x * pixelsPerUnit) - (0.476 * staffSpace);
        Assert.True(inkLeft - BarlineBeforePixels(scene, x, pixelsPerUnit) >= 1);
    }

    [Fact]
    public void BuildScore_LastMeasureOfTheScore_KeepsItsLastHeadOffTheThinLineOfTheFinalBarline()
    {
        ScoreMeasure sixteenths = new([.. Enumerable.Range(0, 16).Select(index => TimedNote(index / 4.0))], []);

        var scene = GrandStaffSceneBuilder.BuildScore(TimedScore(sixteenths, sixteenths), firstVisibleMeasure: 0);

        double thinLineX = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Barline).Max(line => line.X0);
        Assert.Equal(thinLineX, scene.Lines.Single(line => line.Kind == GrandStaffLineKind.FinalBarline).X0, precision: 6);
        // Half a head is 0.0101 wide, and 0.0045 is the 2 px of air that a head keeps from any barline.
        Assert.Equal(thinLineX - 0.0146, HeadXs(scene, 1)[^1], precision: 6);
        // The other measure ends at a plain barline.
        Assert.Equal(-0.40 - 0.0146, HeadXs(scene, 0)[^1], precision: 6);
    }

    private static double BarlineBeforePixels(GrandStaffScene scene, double x, double pixelsPerUnit) =>
        pixelsPerUnit * scene.Lines
            .Where(line => line.Kind is GrandStaffLineKind.Barline or GrandStaffLineKind.FinalBarline && line.X0 <= x)
            .Max(line => line.X0);

    public static TheoryData<int> RowLengths() => new(Enumerable.Range(1, 12));

    [Theory]
    [MemberData(nameof(RowLengths))]
    public void BuildScore_DenseMeasureAtAnyRowLength_KeepsItsHeadsInOrderInsideTheMeasure(int perRow)
    {
        // Measure 51 of "I Hope You Die": a sharp on the last of four sixteenths; and a run with an accidental on every beat.
        ScoreMeasure sharpAtTheEnd = new(
            [
                TimedNote(0, value: new NoteValue(2), letter: NoteLetter.G),
                TimedNote(2.5, value: new NoteValue(8), letter: NoteLetter.G),
                TimedNote(3, value: new NoteValue(16), letter: NoteLetter.G),
                TimedNote(3.25, value: new NoteValue(16), letter: NoteLetter.G),
                TimedNote(3.5, value: new NoteValue(16), letter: NoteLetter.G),
                TimedNote(3.75, value: new NoteValue(16), letter: NoteLetter.F, alter: 1),
                .. Enumerable.Range(0, 4).Select(beat => TimedNote(beat, Staff.Bass)),
            ],
            [new ScoreRest(new NoteValue(8), 0, 2, Staff.Treble)]);
        ScoreMeasure accidentals = new(
            [.. Enumerable.Range(0, 16).Select(index => TimedNote(index / 4.0, value: new NoteValue(16), alter: index % 4 == 0 ? -1 : 0))],
            []);
        Score score = TimedScore([.. Enumerable.Range(0, perRow).Select(index => index % 2 == 0 ? sharpAtTheEnd : accidentals)]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: perRow, drawRests: true);

        double width = (GrandStaffLayout.ScoreX1 - GrandStaffLayout.ScoreX0) / perRow;
        for (int index = 0; index < perRow; index++)
        {
            double[] xs =
            [
                .. scene.Notes
                    .Where(note => note.Address!.Value.MeasureIndex == index)
                    .GroupBy(note => note.ScoreOnsetBeats)
                    .OrderBy(onset => onset.Key)
                    .Select(onset => onset.First().X),
            ];
            Assert.Equal(xs.Order().Distinct(), xs);
            Assert.InRange(xs[0], GrandStaffLayout.ScoreX0 + (width * index) + 0.01, double.PositiveInfinity);
            Assert.InRange(xs[^1], xs[0], GrandStaffLayout.ScoreX0 + (width * (index + 1)) - 0.01);
        }
    }
}
