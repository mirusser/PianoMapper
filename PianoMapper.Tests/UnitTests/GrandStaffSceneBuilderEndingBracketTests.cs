using PianoMapper.Music;
using PianoMapper.Rendering;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

// The brackets over a score's first and second endings: where each row puts its part of them, how high, and that the
// window still fits its canvas. Heights are in staff spaces (sp) above the treble staff's top line, as measured on the
// engraved reference score: the line at 4.2, hooks 1.8 long.
public sealed partial class GrandStaffSceneBuilderTests
{
    private const double BracketHeightInStaffSpaces = 4.2;
    private const double BracketHookInStaffSpaces = 1.8;

    private static readonly ScoreBarline firstEndingStart = new(Ending: new ScoreEnding("1", ScoreEndingType.Start));
    private static readonly ScoreBarline firstEndingStop =
        new(Repeat: ScoreRepeatDirection.Backward, Ending: new ScoreEnding("1", ScoreEndingType.Stop));
    private static readonly ScoreBarline secondEndingStart = new(Ending: new ScoreEnding("2", ScoreEndingType.Start));
    private static readonly ScoreBarline secondEndingStop = new(Ending: new ScoreEnding("2", ScoreEndingType.Discontinue));

    /// <summary>Four measures, "|: m [1 m :|] [2 m] m", with the given notes in the two endings.</summary>
    private static Score TwoEndingsScore(
        IReadOnlyList<ScoreNote>? firstEnding = null,
        IReadOnlyList<ScoreNote>? secondEnding = null,
        IReadOnlyList<ScoreNote>? before = null,
        IReadOnlyList<ScoreNote>? after = null) =>
        BarlineScore(
            BarlineMeasure(0, left: forwardRepeat, notes: before),
            BarlineMeasure(1, firstEndingStart, firstEndingStop, firstEnding),
            BarlineMeasure(2, secondEndingStart, secondEndingStop, secondEnding),
            BarlineMeasure(3, notes: after));

    private static Score WithoutBarlines(Score score) => score with
    {
        Measures = [.. score.Measures.Select(measure => measure with { LeftBarline = null, RightBarline = null })],
    };

    private static Score WithoutEndings(Score score) => score with
    {
        Measures =
        [
            .. score.Measures.Select(measure => measure with
            {
                LeftBarline = measure.LeftBarline is { } left ? left with { Ending = null } : null,
                RightBarline = measure.RightBarline is { } right ? right with { Ending = null } : null,
            }),
        ],
    };

    private static double TrebleTopY(GrandStaffScene scene) => StaffLineYsOf(scene, Staff.Treble).Max();

    private static double HeightInStaffSpaces(GrandStaffScene scene, double y) => (y - TrebleTopY(scene)) / StaffSpaceOf(scene);

    private static double HookEndY(GrandStaffScene scene, GrandStaffEndingBracket bracket) =>
        bracket.Y - (BracketHookInStaffSpaces * StaffSpaceOf(scene));

    private static void AssertAllBracketsAtTheirUsualHeight(GrandStaffScene scene, int count)
    {
        Assert.Equal(count, scene.EndingBrackets.Count);
        Assert.All(scene.EndingBrackets, bracket =>
            Assert.Equal(BracketHeightInStaffSpaces, HeightInStaffSpaces(scene, bracket.Y), precision: 6));
    }

    private static void AssertStaysOnTheCanvas(GrandStaffScene scene)
    {
        foreach (double canvasHeight in new[] { ScoreCanvasMinimumHeightPixels, ScoreCanvasMaximumHeightPixels })
        {
            double top = scene.EndingBrackets.Select(bracket => CanvasPixelY(bracket.Y, canvasHeight)).Min();
            Assert.True(top >= 1.5, $"The bracket is {top:F1} px from the top of a {canvasHeight} px canvas.");
            Assert.True(TopmostInkPixelY(scene, canvasHeight) >= 0);
            Assert.True(BottommostInkPixelY(scene, canvasHeight) <= canvasHeight);
        }
    }

    [Fact]
    public void BuildScore_FirstAndSecondEnding_PlacesABracketOverEach()
    {
        var scene = GrandStaffSceneBuilder.BuildScore(TwoEndingsScore(), firstVisibleMeasure: 0, visibleMeasureCount: 4);

        double[] boundaryXs =
        [
            .. scene.Lines
                .Where(line => line.X0 > -0.9 &&
                    (line.Kind is GrandStaffLineKind.Barline or GrandStaffLineKind.FinalBarline || IsRepeatSign(line)))
                .OrderBy(line => line.X0)
                .Select(line => line.X0),
        ];
        double y = TrebleTopY(scene) + (BracketHeightInStaffSpaces * StaffSpaceOf(scene));
        Assert.Collection(
            scene.EndingBrackets,
            first =>
            {
                Assert.Equal((boundaryXs[1], boundaryXs[2]), (first.X0, first.X1));
                Assert.Equal(y, first.Y, precision: 9);
                Assert.Equal(("1.", true, true), (first.Label, first.HasLeftHook, first.HasRightHook));
            },
            second =>
            {
                Assert.Equal((boundaryXs[2], boundaryXs[3]), (second.X0, second.X1));
                Assert.Equal(y, second.Y, precision: 9);
                Assert.Equal(("2.", true, false), (second.Label, second.HasLeftHook, second.HasRightHook));
            });
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1.0)]
    public void BuildScore_WithOrWithoutACursor_CarriesTheBrackets(double? cursorBeats)
    {
        var scene = GrandStaffSceneBuilder.BuildScore(
            TwoEndingsScore(), firstVisibleMeasure: 0, cursorBeats, visibleMeasureCount: 4);

        Assert.Equal(2, scene.EndingBrackets.Count);
    }

    [Fact]
    public void BuildScore_NoEndings_HasNoBrackets()
    {
        var scene = GrandStaffSceneBuilder.BuildScore(WithoutEndings(TwoEndingsScore()), firstVisibleMeasure: 0);

        Assert.Empty(scene.EndingBrackets);
    }

    [Fact]
    public void BuildScore_BracketThatFits_LeavesTheWindowWhereTheLayoutPutsIt()
    {
        var scene = GrandStaffSceneBuilder.BuildScore(TwoEndingsScore(), firstVisibleMeasure: 0, visibleMeasureCount: 4);

        AssertStaffLines(scene, Staff.Treble);
        AssertStaffLines(scene, Staff.Bass);
        Assert.Equal(1, scene.VerticalFitScale);
        AssertStaysOnTheCanvas(scene);
    }

    [Fact]
    public void BuildScore_ReferenceEndings_NeedNoVerticalFitWithoutFingering()
    {
        // The treble of measures 14 and 15: a half note tied to the first of four beamed eighths, then a dotted half and a chord.
        ScoreNote[] first =
        [
            new(new Pitch(NoteLetter.B, 0, 4), new NoteValue(2), 0, 0, Staff.Treble, TiesToNext: true),
            .. new[] { NoteLetter.B, NoteLetter.G, NoteLetter.A, NoteLetter.B }.Select((letter, index) =>
                new ScoreNote(new Pitch(letter, 0, 4), new NoteValue(8), 0, 2 + (index / 2.0), Staff.Treble)
                {
                    Beams = [new ScoreBeam(1, index switch { 0 => ScoreBeamKind.Begin, 3 => ScoreBeamKind.End, _ => ScoreBeamKind.Continue })],
                }),
        ];
        ScoreNote[] second =
        [
            new(new Pitch(NoteLetter.B, 0, 4), new NoteValue(2, 1), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.A, 0, 4), new NoteValue(4), 0, 3, Staff.Treble),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(
            TwoEndingsScore(first, second), firstVisibleMeasure: 0, visibleMeasureCount: 4, showFingerings: false, drawTies: true);

        AssertStaffLines(scene, Staff.Treble);
        AssertAllBracketsAtTheirUsualHeight(scene, count: 2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BuildScore_NotationReachesUpToTheBracket_RaisesItAboveThatNotation(bool showFingerings)
    {
        // E6 is three ledger lines above the staff; no note has a fingering.
        ScoreNote[] high = [QuarterAt(NoteLetter.E, 0, 0) with { Pitch = new Pitch(NoteLetter.E, 0, 6) }];

        var scene = GrandStaffSceneBuilder.BuildScore(
            TwoEndingsScore(firstEnding: high), firstVisibleMeasure: 0, visibleMeasureCount: 4, showFingerings: showFingerings);

        GrandStaffNote note = scene.Notes.Single(item => item.Label == "E6");
        double noteTop = note.Y + (GrandStaffLayout.NoteHeadHalfHeightInStaffSpaces * StaffSpaceOf(scene));
        GrandStaffEndingBracket bracket = scene.EndingBrackets[0];
        Assert.True(HeightInStaffSpaces(scene, bracket.Y) > BracketHeightInStaffSpaces);
        double air = (HookEndY(scene, bracket) - noteTop) / StaffSpaceOf(scene);
        Assert.InRange(air, 0.1, 0.5);
        AssertStaysOnTheCanvas(scene);
    }

    [Fact]
    public void BuildScore_TieAboveTheStaffUnderABracket_RaisesItAboveTheTie()
    {
        ScoreNote High(int measureIndex, double beatOffset, bool tiesToNext) =>
            new(new Pitch(NoteLetter.C, 0, 6), new NoteValue(2), measureIndex, beatOffset, Staff.Treble, TiesToNext: tiesToNext);
        ScoreNote[] tied = [High(0, 0, true), High(0, 2, false)];

        var scene = GrandStaffSceneBuilder.BuildScore(
            TwoEndingsScore(firstEnding: tied), firstVisibleMeasure: 0, visibleMeasureCount: 4, drawTies: true);

        GrandStaffTie tie = Assert.Single(scene.Ties);
        Assert.Equal(StemDirection.Up, tie.CurveDirection);
        // canvas.js: a tie's arc is at most 0.45 staff space higher than its tips.
        double arcTop = tie.Y0 + ((tie.TipOffsetInStaffSpaces + 0.45) * StaffSpaceOf(scene));
        Assert.True(HookEndY(scene, scene.EndingBrackets[0]) > arcTop);
    }

    [Fact]
    public void BuildScore_OctaveShiftGuideUnderABracket_RaisesItAboveTheGuide()
    {
        ScoreNote shifted = QuarterAt(NoteLetter.C, 0, 0) with { Pitch = new Pitch(NoteLetter.C, 0, 6), SoundingOctavesAboveNotated = 1 };

        var scene = GrandStaffSceneBuilder.BuildScore(
            TwoEndingsScore(firstEnding: [shifted, shifted with { BeatOffset = 1 }]), firstVisibleMeasure: 0, visibleMeasureCount: 4);

        double guideTop = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.OctaveShift).Max(line => Math.Max(line.Y0, line.Y1));
        Assert.True(HookEndY(scene, scene.EndingBrackets[0]) > guideTop);
        AssertStaysOnTheCanvas(scene);
    }

    [Fact]
    public void BuildScore_C7UnderABracket_StaysOnTheCanvasUnderTheBracket()
    {
        var scene = GrandStaffSceneBuilder.BuildScore(
            TwoEndingsScore(firstEnding: HighTrebleOverBassNotes()), firstVisibleMeasure: 0, visibleMeasureCount: 4);

        GrandStaffNote highest = scene.Notes.MaxBy(note => note.Y)!;
        Assert.Equal("C7", highest.Label);
        Assert.True(HookEndY(scene, scene.EndingBrackets[0]) >
            highest.Y + (GrandStaffLayout.NoteHeadHalfHeightInStaffSpaces * StaffSpaceOf(scene)));
        AssertStaysOnTheCanvas(scene);
    }

    [Fact]
    public void BuildScore_FingeringUnderABracket_StaysWhereItIsAndTheBracketGoesAboveIt()
    {
        ScoreNote[] fingered = [FingeredNote(new Pitch(NoteLetter.F, 0, 5), Staff.Treble)];
        Score score = TwoEndingsScore(fingered, fingered, fingered, fingered);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 4);

        var withoutEndings = GrandStaffSceneBuilder.BuildScore(WithoutEndings(score), firstVisibleMeasure: 0, visibleMeasureCount: 4);
        Assert.Equal(
            withoutEndings.Notes.Select(note => Math.Round(HeightInStaffSpaces(withoutEndings, note.FingeringY!.Value), 6)),
            scene.Notes.Select(note => Math.Round(HeightInStaffSpaces(scene, note.FingeringY!.Value), 6)));
        foreach (double canvasHeight in new[] { ScoreCanvasMinimumHeightPixels, ScoreCanvasMaximumHeightPixels })
        {
            double fingeringTop = CanvasPixelY(scene.Notes[1].FingeringY!.Value, canvasHeight) - FingeringInkReachPixels;
            Assert.Equal(2, scene.EndingBrackets.Count);
            foreach (GrandStaffEndingBracket bracket in scene.EndingBrackets)
            {
                double hookEnd = CanvasPixelY(HookEndY(scene, bracket), canvasHeight);
                Assert.True(hookEnd <= fingeringTop - 1, $"The hooks end {fingeringTop - hookEnd:F1} px above the fingering.");
            }
        }
    }

    [Fact]
    public void BuildScore_FingeringUnderABracket_MovesTheRowDownOnlyAsFarAsNeededAndWithoutShrinkingIt()
    {
        ScoreNote[] fingered = [FingeredNote(new Pitch(NoteLetter.A, 0, 5), Staff.Treble)];

        var scene = GrandStaffSceneBuilder.BuildScore(
            TwoEndingsScore(fingered, fingered), firstVisibleMeasure: 0, visibleMeasureCount: 4);

        var withoutFingering = GrandStaffSceneBuilder.BuildScore(
            TwoEndingsScore(fingered, fingered), firstVisibleMeasure: 0, visibleMeasureCount: 4, showFingerings: false);
        Assert.Equal(1, scene.VerticalFitScale);
        Assert.Equal(StaffSpaceOf(withoutFingering), StaffSpaceOf(scene), precision: 9);
        double movedBy = TrebleTopY(withoutFingering) - TrebleTopY(scene);
        Assert.InRange(movedBy, 0.02, 0.15);
        Assert.Equal(
            movedBy,
            StaffLineYsOf(withoutFingering, Staff.Bass).Min() - StaffLineYsOf(scene, Staff.Bass).Min(),
            precision: 9);
        AssertStaysOnTheCanvas(scene);
        // Only as far as needed: on the tallest canvas the bracket's line ends next to the edge.
        Assert.InRange(CanvasPixelY(scene.EndingBrackets[0].Y, ScoreCanvasMaximumHeightPixels), 3, 8);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BuildScore_BracketsMeet_ShareTheHigherOnesHeight(bool isFirstHigher)
    {
        ScoreNote[] high = [QuarterAt(NoteLetter.C, 0, 0) with { Pitch = new Pitch(NoteLetter.C, 0, 6) }];

        var scene = GrandStaffSceneBuilder.BuildScore(
            isFirstHigher ? TwoEndingsScore(firstEnding: high) : TwoEndingsScore(secondEnding: high),
            firstVisibleMeasure: 0,
            visibleMeasureCount: 4,
            showFingerings: false);

        Assert.True(HeightInStaffSpaces(scene, scene.EndingBrackets[0].Y) > BracketHeightInStaffSpaces);
        Assert.Equal(scene.EndingBrackets[0].Y, scene.EndingBrackets[1].Y);
    }

    [Fact]
    public void BuildScore_BracketsApart_KeepTheirOwnHeights()
    {
        ScoreNote[] high = [QuarterAt(NoteLetter.C, 0, 0) with { Pitch = new Pitch(NoteLetter.C, 0, 6) }];
        var score = BarlineScore(
            BarlineMeasure(0, firstEndingStart, firstEndingStop, high),
            BarlineMeasure(1),
            BarlineMeasure(2, secondEndingStart, secondEndingStop),
            BarlineMeasure(3));

        var scene = GrandStaffSceneBuilder.BuildScore(
            score, firstVisibleMeasure: 0, visibleMeasureCount: 4, showFingerings: false);

        Assert.True(scene.EndingBrackets[0].Y > scene.EndingBrackets[1].Y);
        Assert.Equal(BracketHeightInStaffSpaces, HeightInStaffSpaces(scene, scene.EndingBrackets[1].Y), precision: 6);
    }

    [Fact]
    public void BuildScore_NeighboursFingeringReachesUnderTheBracket_CountsAsItsOwn()
    {
        // Five fingers of the measure after the bracket stand on its first beat, a label wider than the room before it.
        ScoreNote[] wide =
        [
            .. new[] { (NoteLetter.C, 5), (NoteLetter.E, 5), (NoteLetter.G, 5), (NoteLetter.B, 5), (NoteLetter.D, 6) }
                .Select((pitch, index) => FingeredNote(
                    new Pitch(pitch.Item1, 0, pitch.Item2), Staff.Treble, finger: index + 1, isChordContinuation: index > 0)),
        ];
        ScoreNote[] narrow = [FingeredNote(new Pitch(NoteLetter.D, 0, 6), Staff.Treble, beatOffset: 1)];

        GrandStaffScene Build(ScoreNote[] before, ScoreNote[] after) => GrandStaffSceneBuilder.BuildScore(
            TwoEndingsScore(before: before, after: after), firstVisibleMeasure: 0, visibleMeasureCount: 4);

        GrandStaffScene raised = Build(narrow, wide);
        Assert.True(HeightInStaffSpaces(raised, raised.EndingBrackets[1].Y) > BracketHeightInStaffSpaces + 0.5);
        AssertAllBracketsAtTheirUsualHeight(Build(narrow, narrow), count: 2);
    }

    [Fact]
    public void BuildScore_BracketCrossesARowBreak_SplitsIntoAPartPerRow()
    {
        // Three measures per row, one ending over measures 2 to 7 (from 0): it starts on the first row and ends on the third.
        var score = BarlineScore([
            .. Enumerable.Range(0, 9).Select(index => BarlineMeasure(
                index,
                left: index == 2 ? firstEndingStart : null,
                right: index == 7 ? firstEndingStop : null)),
        ]);

        GrandStaffScene[] rows =
        [
            .. new[] { 0, 3, 6 }.Select(first =>
                GrandStaffSceneBuilder.BuildScore(score, first, visibleMeasureCount: 3)),
        ];

        GrandStaffEndingBracket[] parts = [.. rows.Select(row => Assert.Single(row.EndingBrackets))];
        Assert.Equal(("1.", true, false), (parts[0].Label, parts[0].HasLeftHook, parts[0].HasRightHook));
        Assert.Equal(("", false, false), (parts[1].Label, parts[1].HasLeftHook, parts[1].HasRightHook));
        Assert.Equal(("", false, true), (parts[2].Label, parts[2].HasLeftHook, parts[2].HasRightHook));
        (double Opening, double End) BoundsOf(GrandStaffScene row)
        {
            double[] xs =
            [
                .. row.Lines
                    .Where(line => line.X0 > -0.9 &&
                        (line.Kind is GrandStaffLineKind.Barline or GrandStaffLineKind.FinalBarline || IsRepeatSign(line)))
                    .Select(line => line.X0),
            ];
            return (xs.Min(), xs.Max());
        }

        Assert.Equal(BoundsOf(rows[0]).End, parts[0].X1);
        Assert.Equal(BoundsOf(rows[1]), (parts[1].X0, parts[1].X1));
        Assert.Equal(BoundsOf(rows[2]).Opening, parts[2].X0);
        Assert.True(parts[2].X1 < BoundsOf(rows[2]).End);
    }

    [Fact]
    public void BuildScore_TallMeasureOfABracketIsOnAnotherRow_DoesNotRaiseThisRowsPart()
    {
        ScoreNote[] high = [QuarterAt(NoteLetter.C, 0, 0) with { Pitch = new Pitch(NoteLetter.C, 0, 6) }];
        var score = BarlineScore(
            BarlineMeasure(0, left: firstEndingStart),
            BarlineMeasure(1, right: firstEndingStop, notes: high));

        var firstRow = GrandStaffSceneBuilder.BuildScore(score, 0, visibleMeasureCount: 1, showFingerings: false);
        var secondRow = GrandStaffSceneBuilder.BuildScore(score, 1, visibleMeasureCount: 1, showFingerings: false);

        Assert.Equal(
            BracketHeightInStaffSpaces, HeightInStaffSpaces(firstRow, Assert.Single(firstRow.EndingBrackets).Y), precision: 6);
        Assert.True(
            HeightInStaffSpaces(secondRow, Assert.Single(secondRow.EndingBrackets).Y) > BracketHeightInStaffSpaces);
    }

    [Fact]
    public void BuildScore_TallMeasureBesideABracket_DoesNotRaiseIt()
    {
        ScoreNote[] high = [QuarterAt(NoteLetter.C, 0, 0) with { Pitch = new Pitch(NoteLetter.C, 0, 6) }];

        var scene = GrandStaffSceneBuilder.BuildScore(
            TwoEndingsScore(before: high, after: high), firstVisibleMeasure: 0, visibleMeasureCount: 4, showFingerings: false);

        AssertAllBracketsAtTheirUsualHeight(scene, count: 2);
    }

    [Fact]
    public void BuildScore_FingeringOfTheBassStaff_DoesNotRaiseABracket()
    {
        ScoreNote[] bass = [FingeredNote(new Pitch(NoteLetter.C, 0, 3), Staff.Bass), QuarterAt(NoteLetter.C, 0, 0)];

        var scene = GrandStaffSceneBuilder.BuildScore(
            TwoEndingsScore(bass, bass), firstVisibleMeasure: 0, visibleMeasureCount: 4);

        Assert.Contains(scene.Notes, note => note.FingeringY is not null);
        AssertAllBracketsAtTheirUsualHeight(scene, count: 2);
    }

    [Fact]
    public void BuildScore_ScoreWithBarlineMarks_KeepsEveryNoteYOfTheSameScoreWithoutThem()
    {
        Score score = TwoEndingsScore();

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 4);

        var plain = GrandStaffSceneBuilder.BuildScore(WithoutBarlines(score), firstVisibleMeasure: 0, visibleMeasureCount: 4);
        Assert.Equal(plain.Notes.Select(note => (note.Y, note.StemEndY, note.LabelY)), scene.Notes.Select(note => (note.Y, note.StemEndY, note.LabelY)));
    }
}
