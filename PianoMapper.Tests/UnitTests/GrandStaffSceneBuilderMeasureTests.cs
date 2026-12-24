using PianoMapper.Music;
using PianoMapper.Rendering;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

// What a measure's own state (a key change first) does to the grand staff.
public sealed partial class GrandStaffSceneBuilderTests
{
    private static ScoreNote QuarterAt(NoteLetter letter, int alter, int measureIndex, double beatOffset = 0, Staff staff = Staff.Treble) =>
        new(new Pitch(letter, alter, 4), new NoteValue(4), measureIndex, beatOffset, staff);

    private static Score KeyChangeScore(int initialKey, int changedKey, int changeMeasure, int measureCount = 3)
    {
        var measures = Enumerable.Range(0, measureCount)
            .Select(index => new ScoreMeasure(
                [QuarterAt(NoteLetter.F, 1, index)],
                [],
                index == changeMeasure ? changedKey : null))
            .ToArray();
        return new Score("keys", new TimeSignature(4, new NoteValue(4)), new Tempo(120), initialKey, measures);
    }

    private static GrandStaffGlyph[] KeySignatureGlyphs(GrandStaffScene scene) =>
        scene.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.KeySignature).ToArray();

    [Fact]
    public void BuildScore_KeyChangeInALaterMeasure_DerivesAccidentalsFromTheKeyInEffect()
    {
        var score = KeyChangeScore(initialKey: 0, changedKey: 1, changeMeasure: 1, measureCount: 2);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var sharps = scene.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.Accidental).ToArray();
        var onlySharp = Assert.Single(sharps);
        Assert.Equal("♯", onlySharp.Text);
        Assert.True(onlySharp.X < scene.Notes[1].X, "The sharp belongs to the first measure's F sharp, not the second's.");
    }

    [Fact]
    public void BuildScore_NaturalAgainstTheNewKey_DrawsANatural()
    {
        var score = new Score(
            "keys",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure([QuarterAt(NoteLetter.C, 0, 0)], []),
                new ScoreMeasure([QuarterAt(NoteLetter.F, 0, 1)], [], KeyFifths: 1),
            ]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var natural = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Accidental);
        Assert.Equal("♮", natural.Text);
    }

    [Fact]
    public void BuildScore_NoteThatPrintsAnAccidental_GivesTheSignItsHeadsX()
    {
        var score = KeyChangeScore(initialKey: 0, changedKey: 1, changeMeasure: 1, measureCount: 2);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        // canvas.js draws the sign a distance in staff spaces left of this head, as it draws the head in staff spaces.
        var sharp = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Accidental);
        Assert.Single(scene.Notes, note => note.X == sharp.NoteX && note.Y == sharp.Y);
    }

    [Fact]
    public void BuildScore_WindowOpeningAfterAKeyChange_ShowsTheKeyInEffectAtTheClef()
    {
        var score = KeyChangeScore(initialKey: 0, changedKey: 2, changeMeasure: 1, measureCount: 4);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 2);

        var keyGlyphs = KeySignatureGlyphs(scene);
        Assert.Equal(4, keyGlyphs.Length);
        Assert.All(keyGlyphs, glyph => Assert.True(glyph.X < GrandStaffLayout.ScoreX0));
    }

    [Fact]
    public void BuildScore_WindowOpeningOnTheKeyChange_ShowsTheNewKeyAtTheClefOnly()
    {
        var score = KeyChangeScore(initialKey: 0, changedKey: 2, changeMeasure: 2, measureCount: 4);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 2);

        var keyGlyphs = KeySignatureGlyphs(scene);
        Assert.Equal(4, keyGlyphs.Length);
        Assert.All(keyGlyphs, glyph => Assert.True(glyph.X < GrandStaffLayout.ScoreX0));
    }

    [Fact]
    public void BuildScore_KeyChangeInsideTheWindow_DrawsTheNewSignatureAtTheStartOfItsMeasure()
    {
        var score = KeyChangeScore(initialKey: 0, changedKey: 2, changeMeasure: 1);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var keyGlyphs = KeySignatureGlyphs(scene);
        Assert.Equal(4, keyGlyphs.Length);
        double measureStartX = GrandStaffLayout.MapScoreOnsetToX(1, 0, score.TimeSignature, 0);
        double measureEndX = GrandStaffLayout.MapScoreOnsetToX(2, 0, score.TimeSignature, 0);
        Assert.All(keyGlyphs, glyph => Assert.InRange(glyph.X, measureStartX, measureEndX));
        double firstNoteX = scene.Notes.Single(note => note.Address?.MeasureIndex == 1).X;
        Assert.All(keyGlyphs, glyph => Assert.True(glyph.X < firstNoteX));
    }

    [Fact]
    public void BuildScore_KeyChangeToCMajor_CancelsTheOldAccidentalsWithNaturals()
    {
        var score = KeyChangeScore(initialKey: 3, changedKey: 0, changeMeasure: 1);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        // Three sharps are cancelled on each staff, and the old key's own glyphs open the system.
        Assert.Equal(6, KeySignatureGlyphs(scene).Count(glyph => glyph.Text == "♮"));
        Assert.Equal(6, KeySignatureGlyphs(scene).Count(glyph => glyph.Text == "♯"));
    }

    [Fact]
    public void BuildScore_KeyChangeToFewerSharps_CancelsOnlyTheDroppedOnes()
    {
        var score = KeyChangeScore(initialKey: 3, changedKey: 1, changeMeasure: 1);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var changeGlyphs = KeySignatureGlyphs(scene).Where(glyph => glyph.X > GrandStaffLayout.ScoreX0).ToArray();
        Assert.Equal(4, changeGlyphs.Count(glyph => glyph.Text == "♮"));
        Assert.Equal(2, changeGlyphs.Count(glyph => glyph.Text == "♯"));
    }

    [Fact]
    public void BuildScore_KeyChangeFromSharpsToFlats_CancelsEverySharpFirst()
    {
        var score = KeyChangeScore(initialKey: 2, changedKey: -2, changeMeasure: 1);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var changeGlyphs = KeySignatureGlyphs(scene).Where(glyph => glyph.X > GrandStaffLayout.ScoreX0).ToArray();
        Assert.Equal(4, changeGlyphs.Count(glyph => glyph.Text == "♮"));
        Assert.Equal(4, changeGlyphs.Count(glyph => glyph.Text == "♭"));
    }

    [Fact]
    public void BuildScore_KeyChangeMeasure_PlacesCursorOnTheAxisPastTheKey()
    {
        var measures = new[]
        {
            new ScoreMeasure([QuarterAt(NoteLetter.C, 0, 0)], []),
            new ScoreMeasure(
                [QuarterAt(NoteLetter.C, 0, 1, 1)],
                [new ScoreRest(new NoteValue(4), 1, 0, Staff.Treble)],
                KeyFifths: 3),
        };
        var score = new Score("keys", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0, measures);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, cursorBeats: 5, drawRests: true);

        var rest = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Rest);
        var cursor = Assert.Single(scene.Lines, line => line.Kind == GrandStaffLineKind.Cursor);
        double noteX = scene.Notes.Single(note => note.Address?.MeasureIndex == 1).X;
        var parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0, drawRests: true);
        var layout = parts.NotationMeasureLayouts[1];
        Assert.Equal(layout.StartX + (layout.EndX - layout.StartX) / 4, cursor.X0, 6);
        Assert.True(noteX > cursor.X0);
        Assert.True(rest.X < noteX);
        var lastKeyGlyph = KeySignatureGlyphs(scene).Where(glyph => glyph.X > GrandStaffLayout.ScoreX0).MaxBy(glyph => glyph.X)!;
        Assert.True(rest.X > lastKeyGlyph.X);
    }

    [Fact]
    public void BuildScore_ImplicitPickup_PlacesTheNextBarlineAtItsActualLength()
    {
        var score = new Score(
            "pickup",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure([QuarterAt(NoteLetter.C, 0, 0)], [], LengthInBeats: 1),
                new ScoreMeasure([QuarterAt(NoteLetter.D, 0, 1)], []),
            ]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 2);
        float pickupEndX = GrandStaffLayout.MapScoreOnsetToX(score, 1, 0, firstVisibleMeasure: 0, visibleMeasureCount: 2);

        Assert.Contains(scene.Lines, line =>
            line.Kind == GrandStaffLineKind.Barline && Math.Abs(line.X0 - pickupEndX) < 1e-6);
    }

    [Fact]
    public void BuildScore_ExtendedMeasure_FitsItsOneMeasureWindow()
    {
        var score = new Score(
            "extended",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure(
                    [
                        new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(8), 0, 0, Staff.Treble),
                        new ScoreNote(new Pitch(NoteLetter.D, 0, 4), new NoteValue(8), 0, 13.5, Staff.Treble),
                    ],
                    [],
                    LengthInBeats: 14),
            ]);

        var scene = GrandStaffSceneBuilder.BuildScore(
            score,
            firstVisibleMeasure: 0,
            cursorBeats: 13.5,
            visibleMeasureCount: 1);

        GrandStaffNote finalNote = scene.Notes.MaxBy(note => note.X)!;
        GrandStaffLine cursor = Assert.Single(scene.Lines, line => line.Kind == GrandStaffLineKind.Cursor);

        Assert.InRange(finalNote.X, GrandStaffLayout.ScoreX0, GrandStaffLayout.ScoreX1);
        Assert.Equal(GrandStaffLayout.MapScoreOnsetToX(score, 0, 13.5, 0, visibleMeasureCount: 1), cursor.X0, 6);
        Assert.True(finalNote.X > cursor.X0);
        Assert.Equal(GrandStaffLayout.ScoreX1, GrandStaffLayout.GetScoreBarlineXs(score, 0, visibleMeasureCount: 1)[^1], 6);
    }

    [Theory]
    [InlineData(3, 8, 5)]
    [InlineData(2, 2, 5)]
    [InlineData(12, 8, 5)]
    [InlineData(3, 8, 12)]
    public void BuildScore_ChangedTimeSignature_ClearsItsBarlineAndTheFirstHeadOnTheSmallestCanvas(
        int beats, int beatValue, int visibleMeasureCount)
    {
        // The 1011 px window's score canvas is 937 px wide. A digit two staff spaces tall is about 12 px wide there.
        const double pixelsPerSceneX = (937 - 36) / 2.0;
        const double digitWidthPixels = 12;
        var meter = new TimeSignature(beats, new NoteValue(beatValue));
        var score = new Score("change", new TimeSignature(4, new NoteValue(4)), new Tempo(60), 0,
        [
            new ScoreMeasure([new(new Pitch(NoteLetter.C, 0, 5), new NoteValue(1), 0, 0, Staff.Treble)], []),
            new ScoreMeasure(
                [new(new Pitch(NoteLetter.C, 0, 5), new NoteValue(beatValue), 1, 0, Staff.Treble)],
                [],
                LengthInBeats: beats * 4.0 / beatValue,
                TimeSignature: meter),
        ]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: visibleMeasureCount);

        double signatureX = scene.Glyphs.Last(glyph => glyph.Kind == GrandStaffGlyphKind.TimeSignature).X;
        double barlineX = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Barline && line.X0 < signatureX).Max(line => line.X0);
        double reach = digitWidthPixels * beats.ToString().Length / 2;
        Assert.True((signatureX - barlineX) * pixelsPerSceneX > reach + 1.5, "The signature touches its barline.");
        double headReach = 0.65 * 7.4;
        Assert.True((scene.Notes[1].X - signatureX) * pixelsPerSceneX > reach + headReach, "The signature touches the first head.");
    }

    [Fact]
    public void BuildScore_CursorFromAPickupAcrossMeterChanges_RunsEvenlyThroughEachMeasureAndMeetsTheNext()
    {
        // A pickup, 4/4, 3/8 and 4/4 again, on the one clock of the opening quarter beat.
        double[] lengths = [1, 4, 1.5, 4];
        TimeSignature?[] meters = [null, null, new TimeSignature(3, new NoteValue(8)), new TimeSignature(4, new NoteValue(4))];
        var score = new Score("meters", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0,
        [
            .. lengths.Select((length, index) => new ScoreMeasure(
                [QuarterAt(NoteLetter.C, 0, index)], [], LengthInBeats: length, TimeSignature: meters[index])),
        ]);
        var parts = GrandStaffSceneBuilder.BuildStaticScoreParts(score, firstVisibleMeasure: 0);

        IReadOnlyList<ScoreCursorMeasureLayout> cursorLayouts =
            GrandStaffSceneBuilder.CreateScoreCursorMeasureLayouts(parts, firstVisibleMeasure: 0, visibleMeasureCount: 5);

        Assert.Equal([(0, 1), (1, 5), (5, 6.5), (6.5, 10.5)], cursorLayouts.Select(layout => (layout.StartBeat, layout.EndBeat)));
        double previousEndX = GrandStaffLayout.ScoreX0;
        foreach (ScoreCursorMeasureLayout layout in cursorLayouts)
        {
            // A changed signature stands between the barline and the measure's first moment.
            Assert.InRange(layout.NoteAreaStartX, previousEndX - 1e-6, previousEndX + 0.06);
            previousEndX = layout.NoteAreaEndX;
            foreach (double fraction in new[] { 0, 0.25, 0.5, 0.75 })
            {
                var scene = GrandStaffSceneBuilder.BuildScore(
                    score, firstVisibleMeasure: 0, cursorBeats: double.Lerp(layout.StartBeat, layout.EndBeat, fraction));
                var cursor = Assert.Single(scene.Lines, line => line.Kind == GrandStaffLineKind.Cursor);
                Assert.Equal(double.Lerp(layout.NoteAreaStartX, layout.NoteAreaEndX, fraction), cursor.X0, precision: 5);
            }
        }
    }
}
