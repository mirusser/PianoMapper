using Pianoer.Music;
using Pianoer.Rendering;
using Pianoer.Web.Input;
using Pianoer.Web.Rendering;

namespace Pianoer.Tests.UnitTests;

public sealed partial class GrandStaffSceneBuilderTests
{
    private static readonly TimeSignature LiveRowsSignature = new(4, new NoteValue(4));
    private static readonly Tempo LiveRowsTempo = new(120);

    // The octaves the computer keyboard can play from (BrowserKeyboardState clamps the current octave to 1-8).
    private const int LowestKeyboardOctave = 1;
    private const int HighestKeyboardOctave = 8;
    private const double StaffSpaceTolerance = 1e-9;
    // The air kept between the ink and the canvas edge.
    private const double LiveCanvasClearancePixels = 4;

    public enum LiveRowsContent
    {
        Empty,
        KeyboardRange,
        PianoEnds,
        PianoEndsWithAccidentals,
    }

    [Fact]
    public void BuildLivePair_EmptyTimeline_ShowsTheFirstTwoPagesWithTheCursorOnlyInTheUpperRow()
    {
        var (upper, lower) = GrandStaffSceneBuilder.BuildLivePair(
            [],
            TimeSpan.Zero,
            LiveRowsSignature,
            LiveRowsTempo);

        var cursor = Assert.Single(upper.Lines, line => line.Kind == GrandStaffLineKind.Cursor);
        Assert.Equal(GrandStaffLayout.ScoreX0, cursor.X0, 6);
        Assert.DoesNotContain(lower.Lines, line => line.Kind == GrandStaffLineKind.Cursor);
        Assert.Equal(10, upper.Lines.Count(line => line.Kind == GrandStaffLineKind.Staff));
        Assert.Equal(10, lower.Lines.Count(line => line.Kind == GrandStaffLineKind.Staff));
        Assert.Equal(2, lower.Glyphs.Count(glyph => glyph.Kind == GrandStaffGlyphKind.Clef));
        Assert.Equal(
            upper.Lines.Count(line => line.Kind == GrandStaffLineKind.Barline),
            lower.Lines.Count(line => line.Kind == GrandStaffLineKind.Barline));
    }

    [Fact]
    public void BuildLivePair_CursorInSecondPage_KeepsTheFirstPageAboveAndPutsTheCursorInTheLowerRow()
    {
        PerformedNote firstPageNote = LiveRowsNote(NoteLetter.C, startBeat: 2, endBeat: 3);
        PerformedNote secondPageNote = LiveRowsNote(NoteLetter.D, startBeat: 22, endBeat: 23);

        var (upper, lower) = GrandStaffSceneBuilder.BuildLivePair(
            [firstPageNote, secondPageNote],
            LiveRowsTime(22.5),
            LiveRowsSignature,
            LiveRowsTempo);

        Assert.Equal(["C4"], upper.Notes.Select(note => note.Label));
        Assert.Equal(["D4"], lower.Notes.Select(note => note.Label));
        Assert.DoesNotContain(upper.Lines, line => line.Kind == GrandStaffLineKind.Cursor);
        var cursor = Assert.Single(lower.Lines, line => line.Kind == GrandStaffLineKind.Cursor);
        Assert.Equal(
            GrandStaffLayout.MapAbsoluteBeatToScoreX(22.5, LiveRowsSignature, firstVisibleMeasure: 5),
            cursor.X0,
            5);
    }

    [Fact]
    public void BuildLivePair_CursorInThirdPage_ReplacesTheUpperRowAndKeepsTheSecondPageBelow()
    {
        PerformedNote firstPageNote = LiveRowsNote(NoteLetter.C, startBeat: 2, endBeat: 3);
        PerformedNote secondPageNote = LiveRowsNote(NoteLetter.D, startBeat: 22, endBeat: 23);
        PerformedNote thirdPageNote = LiveRowsNote(NoteLetter.E, startBeat: 42, endBeat: 43);

        var (upper, lower) = GrandStaffSceneBuilder.BuildLivePair(
            [firstPageNote, secondPageNote, thirdPageNote],
            LiveRowsTime(43.5),
            LiveRowsSignature,
            LiveRowsTempo);

        Assert.Equal(["E4"], upper.Notes.Select(note => note.Label));
        Assert.Equal(["D4"], lower.Notes.Select(note => note.Label));
        Assert.Single(upper.Lines, line => line.Kind == GrandStaffLineKind.Cursor);
        Assert.DoesNotContain(lower.Lines, line => line.Kind == GrandStaffLineKind.Cursor);
    }

    [Fact]
    public void BuildLivePair_HeldNoteCrossingIntoTheLowerRow_ContinuesAsATiedActiveNote()
    {
        var heldNote = new PerformedNote
        {
            Pitch = new Pitch(NoteLetter.C, 0, 4),
            StartTime = LiveRowsTime(18),
        };

        var (upper, lower) = GrandStaffSceneBuilder.BuildLivePair(
            [heldNote],
            LiveRowsTime(22),
            LiveRowsSignature,
            LiveRowsTempo);

        var upperNote = Assert.Single(upper.Notes);
        var lowerNote = Assert.Single(lower.Notes);
        Assert.False(upperNote.IsActive);
        Assert.True(lowerNote.IsActive);
        var outgoingTie = Assert.Single(upper.Ties);
        Assert.Equal(GrandStaffLayout.ScoreX1, outgoingTie.X1, 6);
        var incomingTie = Assert.Single(lower.Ties);
        Assert.Equal(GrandStaffLayout.ScoreX0, incomingTie.X0, 6);
    }

    [Fact]
    public void BuildLivePair_LowNoteInOneRow_FitsBothRowsToTheSameVerticalRange()
    {
        PerformedNote lowNoteInLowerRow = LiveRowsNote(NoteLetter.A, startBeat: 22, endBeat: 23, octave: 0);

        var (emptyUpper, _) = GrandStaffSceneBuilder.BuildLivePair(
            [],
            LiveRowsTime(22.5),
            LiveRowsSignature,
            LiveRowsTempo);
        var (upper, lower) = GrandStaffSceneBuilder.BuildLivePair(
            [lowNoteInLowerRow],
            LiveRowsTime(22.5),
            LiveRowsSignature,
            LiveRowsTempo);

        double[] StaffLineYs(GrandStaffScene scene) =>
            scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).Select(line => line.Y0).ToArray();

        Assert.Equal(StaffLineYs(upper), StaffLineYs(lower));
        Assert.NotEqual(StaffLineYs(emptyUpper), StaffLineYs(upper));
        AssertNotationOnTheCanvas(lower);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BuildLivePair_BothRowsEmpty_KeepsTheSingleRowFit(bool fixedStaffHeight)
    {
        var (upper, _) = GrandStaffSceneBuilder.BuildLivePair([], TimeSpan.Zero, fixedStaffHeight: fixedStaffHeight);

        var singleRow = GrandStaffSceneBuilder.Build([], TimeSpan.Zero, fixedStaffHeight: fixedStaffHeight);

        Assert.Equal(
            singleRow.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).Select(line => line.Y0),
            upper.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).Select(line => line.Y0));
    }

    [Theory]
    [InlineData(NoteLetter.C, 1)]
    [InlineData(NoteLetter.C, 2)]
    [InlineData(NoteLetter.C, 4)]
    [InlineData(NoteLetter.C, 6)]
    [InlineData(NoteLetter.C, 7)]
    public void BuildLivePair_PlayedNoteWithRoomToSpare_LeavesTheStavesWhereTheyAre(NoteLetter letter, int octave)
    {
        var (empty, _) = GrandStaffSceneBuilder.BuildLivePair([], TimeSpan.Zero);

        var (upper, lower) = GrandStaffSceneBuilder.BuildLivePair(
            [LiveRowsNote(letter, startBeat: 1, endBeat: 2, octave)],
            LiveRowsTime(1.5),
            LiveRowsSignature,
            LiveRowsTempo);

        Assert.Equal(GetStaffLineYs(empty), GetStaffLineYs(upper));
        Assert.Equal(GetStaffLineYs(empty), GetStaffLineYs(lower));
        Assert.Equal(1, upper.VerticalFitScale);
    }

    [Fact]
    public void BuildLivePair_DefaultFit_StartsCompactAndExpandsForExtremeNotes()
    {
        var (empty, _) = GrandStaffSceneBuilder.BuildLivePair([], TimeSpan.Zero);
        var (upper, lower) = BuildLiveRowsFor(octave: 4, LiveRowsContent.PianoEnds);

        Assert.Equal(1, empty.VerticalFitScale);
        Assert.True(upper.VerticalFitScale < 1);
        Assert.Equal(upper.VerticalFitScale, lower.VerticalFitScale);
        AssertNotationOnTheCanvas(upper);
        AssertNotationOnTheCanvas(lower);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(21)]
    [InlineData(108)]
    [InlineData(122)]
    [InlineData(126)]
    [InlineData(127)]
    public void BuildLivePair_ExtremePitch_KeepsTheEmptyStaffFitWhileHeldReleasedAndPaged(int midiNumber)
    {
        var (empty, _) = GrandStaffSceneBuilder.BuildLivePair([], TimeSpan.Zero, fixedStaffHeight: true);
        var cache = new LiveGrandStaffMeasureCache();
        var timeline = new NoteTimeline();
        PerformedNote held = timeline.Start(MidiPitchMapping.CreatePitch(midiNumber), LiveRowsTime(18));

        void CheckFit(double beats, int expectedNoteCount)
        {
            var (upper, lower) = GrandStaffSceneBuilder.BuildLivePair(
                [held], LiveRowsTime(beats), LiveRowsSignature, LiveRowsTempo,
                growsActiveNotesInBrowser: true, measureCache: cache, fixedStaffHeight: true);
            Assert.Equal(expectedNoteCount, upper.Notes.Count + lower.Notes.Count);
            foreach (GrandStaffScene row in new[] { upper, lower })
            {
                Assert.Equal(GetStaffLineYs(empty), GetStaffLineYs(row));
                Assert.Equal(empty.VerticalFitScale, row.VerticalFitScale);
                AssertNotationOnTheCanvas(row);
            }
        }

        CheckFit(19, expectedNoteCount: 1);
        CheckFit(21, expectedNoteCount: 2);
        timeline.Complete(held, LiveRowsTime(22));
        CheckFit(23, expectedNoteCount: 2);
        CheckFit(61, expectedNoteCount: 0);
    }

    [Theory]
    [MemberData(nameof(LiveRowsOctavesAndContent))]
    public void BuildLivePair_AnyContent_NeverDrawsTheStavesLargerThanAScoreRow(
        int octave,
        LiveRowsContent content)
    {
        var (upper, lower) = BuildLiveRowsFor(octave, content);

        double scoreStaffSpace = GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble);
        Assert.True(GetStaffSpace(upper) <= scoreStaffSpace + StaffSpaceTolerance);
        Assert.True(GetStaffSpace(lower) <= scoreStaffSpace + StaffSpaceTolerance);
    }

    [Fact]
    public void BuildLivePair_FixedStaffHeight_ReservesCanvasHeightWithoutChangingPixelStaffSpacing()
    {
        var (upper, lower) = GrandStaffSceneBuilder.BuildLivePair([], TimeSpan.Zero, fixedStaffHeight: true);

        double scoreStaffSpace = GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble);
        Assert.True(upper.VerticalFitScale < 1);
        Assert.Equal(scoreStaffSpace, GetStaffSpace(upper) / upper.VerticalFitScale, StaffSpaceTolerance);
        Assert.Equal(scoreStaffSpace, GetStaffSpace(lower) / lower.VerticalFitScale, StaffSpaceTolerance);
    }

    [Fact]
    public void BuildLivePair_NotesTooFarApartForTheScoreScale_RecordsTheCanvasExpansionFactor()
    {
        var (upper, lower) = BuildLiveRowsFor(octave: 4, LiveRowsContent.PianoEnds);

        Assert.True(GetStaffSpace(upper) < GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble) - StaffSpaceTolerance);
        Assert.True(upper.VerticalFitScale < 1);
        Assert.Equal(upper.VerticalFitScale, lower.VerticalFitScale, StaffSpaceTolerance);
    }

    [Theory]
    [MemberData(nameof(LiveRowsOctavesAndContent))]
    public void BuildLivePair_AnyContent_KeepsEveryNoteLedgerLineAndAccidentalOnTheCanvas(
        int octave,
        LiveRowsContent content)
    {
        var (upper, lower) = BuildLiveRowsFor(octave, content);

        Assert.Equal(GetLiveRowsNotes(octave, content).Length, upper.Notes.Count + lower.Notes.Count);
        AssertNotationOnTheCanvas(upper);
        AssertNotationOnTheCanvas(lower);
    }

    [Fact]
    public void BuildLivePair_PlayedNoteThatPrintsAnAccidental_GivesTheSignItsHeadsX()
    {
        var (upper, lower) = BuildLiveRowsFor(octave: 4, LiveRowsContent.PianoEndsWithAccidentals);

        GrandStaffScene[] rows = [upper, lower];
        var accidentals = rows.SelectMany(row => row.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.Accidental)
            .Select(glyph => (Row: row, Glyph: glyph))).ToArray();
        Assert.NotEmpty(accidentals);
        Assert.All(accidentals, item => Assert.Single(
            item.Row.Notes,
            note => note.X == item.Glyph.NoteX && note.Y == item.Glyph.Y));
    }

    [Theory]
    [MemberData(nameof(LiveRowsOctavesAndContent))]
    public void BuildLivePair_AnyContent_KeepsBothRowsTheSameSizeAndPosition(
        int octave,
        LiveRowsContent content)
    {
        var (upper, lower) = BuildLiveRowsFor(octave, content);
        Assert.Equal(GetStaffSpace(upper), GetStaffSpace(lower), StaffSpaceTolerance);
        Assert.Equal(GetStaffLineYs(upper), GetStaffLineYs(lower));
    }

    [Fact]
    public void BuildLivePair_EmptyRows_CentersTheStavesInTheScene()
    {
        var (upper, _) = GrandStaffSceneBuilder.BuildLivePair([], TimeSpan.Zero);

        double[] staffLineYs = GetStaffLineYs(upper);
        Assert.Equal(0, (staffLineYs.Min() + staffLineYs.Max()) / 2, 6);
    }

    // The octave places the notes of the keyboard's range; the other contents don't depend on it.
    public static TheoryData<int, LiveRowsContent> LiveRowsOctavesAndContent()
    {
        var data = new TheoryData<int, LiveRowsContent>
        {
            { 4, LiveRowsContent.Empty },
            { 4, LiveRowsContent.PianoEnds },
            { 4, LiveRowsContent.PianoEndsWithAccidentals },
        };
        for (int octave = LowestKeyboardOctave; octave <= HighestKeyboardOctave; octave++)
        {
            data.Add(octave, LiveRowsContent.KeyboardRange);
        }

        return data;
    }

    private static TimeSpan LiveRowsTime(double beats) => MusicalTime.BeatsToDuration(beats, LiveRowsTempo);

    private static PerformedNote LiveRowsNote(NoteLetter letter, double startBeat, double endBeat, int octave = 4) =>
        LiveRowsNote(new Pitch(letter, 0, octave), startBeat, endBeat);

    private static PerformedNote LiveRowsNote(Pitch pitch, double startBeat, double endBeat) =>
        new()
        {
            Pitch = pitch,
            StartTime = LiveRowsTime(startBeat),
            ReleaseTime = LiveRowsTime(endBeat),
        };

    // The first note falls in the upper row's page (measures 1-5) and the second in the lower row's (measures 6-10).
    private static PerformedNote[] GetLiveRowsNotes(int octave, LiveRowsContent content) => content switch
    {
        LiveRowsContent.Empty => [],
        LiveRowsContent.KeyboardRange =>
        [
            LiveRowsNote(new Pitch(NoteLetter.C, 0, octave), startBeat: 1, endBeat: 2),
            LiveRowsNote(new Pitch(NoteLetter.C, 0, octave + 1), startBeat: 22, endBeat: 23),
        ],
        LiveRowsContent.PianoEnds =>
        [
            LiveRowsNote(new Pitch(NoteLetter.A, 0, 0), startBeat: 1, endBeat: 2),
            LiveRowsNote(new Pitch(NoteLetter.C, 0, 8), startBeat: 22, endBeat: 23),
        ],
        LiveRowsContent.PianoEndsWithAccidentals =>
        [
            LiveRowsNote(new Pitch(NoteLetter.A, 1, 0), startBeat: 1, endBeat: 2),
            LiveRowsNote(new Pitch(NoteLetter.B, -1, 7), startBeat: 22, endBeat: 23),
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(content), content, message: null),
    };

    private static (GrandStaffScene Upper, GrandStaffScene Lower) BuildLiveRowsFor(
        int octave,
        LiveRowsContent content) =>
        GrandStaffSceneBuilder.BuildLivePair(
            GetLiveRowsNotes(octave, content),
            LiveRowsTime(22.5),
            LiveRowsSignature,
            LiveRowsTempo);

    private static double[] GetStaffLineYs(GrandStaffScene scene) =>
        scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).Select(line => line.Y0).ToArray();

    private static double GetStaffSpace(GrandStaffScene scene)
    {
        double[] staffLineYs = GetStaffLineYs(scene);
        return staffLineYs[1] - staffLineYs[0];
    }

    // canvas.js makes the canvas of a shrunk scene taller, all but its margins.
    private static double LiveCanvasHeight(GrandStaffScene scene) =>
        ((ScoreCanvasMaximumHeightPixels - (2 * CanvasMarginPixels)) / scene.VerticalFitScale) + (2 * CanvasMarginPixels);

    /// <summary>
    /// Every note head, stem, ledger line, accidental, tie and note name must stay clear of the canvas edge.
    /// </summary>
    private static void AssertNotationOnTheCanvas(GrandStaffScene scene)
    {
        double staffSpace = GetStaffSpace(scene);
        double stemLength = GrandStaffLayout.StemLength / GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble) * staffSpace;
        double noteHeadHalfHeight = GrandStaffLayout.NoteHeadHalfHeightInStaffSpaces * staffSpace;
        double canvasHeight = LiveCanvasHeight(scene);
        var extents = new List<(string What, double PixelY)>();
        void Add(string what, double y) => extents.Add((what, CanvasPixelY(y, canvasHeight)));
        foreach (var note in scene.Notes)
        {
            Add($"{note.Label} head top", note.Y + noteHeadHalfHeight);
            Add($"{note.Label} head bottom", note.Y - noteHeadHalfHeight);
            if (note.HasStem)
            {
                Add($"{note.Label} stem end", note.StemEndY ??
                    note.Y + (note.StemDirection == StemDirection.Up ? stemLength : -stemLength));
            }

            if (note.LabelY is { } labelY)
            {
                Add($"{note.Label} name top", labelY);
                extents.Add(($"{note.Label} name bottom", CanvasPixelY(labelY, canvasHeight) + NoteNameInkReachPixels));
            }
        }

        foreach (var ledgerLine in scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Ledger))
        {
            Add("ledger line", ledgerLine.Y0);
        }

        foreach (var accidental in scene.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.Accidental))
        {
            var ink = GrandStaffSceneBuilder.GetAccidentalInk(accidental.Text);
            Add($"{accidental.Text} top", accidental.Y + (ink.Above * staffSpace));
            Add($"{accidental.Text} bottom", accidental.Y - (ink.Below * staffSpace));
        }

        foreach (var tie in scene.Ties)
        {
            double reach = GrandStaffTiePlacement.GetReachInStaffSpaces(tie) * staffSpace;
            Add("tie edge", tie.CurveDirection == StemDirection.Up
                ? Math.Max(tie.Y0, tie.Y1) + reach
                : Math.Min(tie.Y0, tie.Y1) - reach);
        }

        const double tolerance = 1e-6;
        foreach (var (what, pixelY) in extents)
        {
            Assert.True(
                pixelY >= LiveCanvasClearancePixels - tolerance && pixelY <= canvasHeight - LiveCanvasClearancePixels + tolerance,
                $"{what} is at {pixelY:F1} px of a {canvasHeight:F1} px canvas.");
        }
    }
}
