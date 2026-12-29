using Pianoer.Web.Rendering;
using Pianoer.Music;
using Pianoer.Rendering;
using Pianoer.Practice;

namespace Pianoer.Tests.UnitTests;

public sealed partial class GrandStaffSceneBuilderTests
{
    [Fact]
    public void BuildScore_ChordEarlyInMeasureFollowedByMoreNotes_DoesNotCrowdUnrelatedNotes()
    {
        // Regression test for a real imported score: a single dense (chord) onset must not force
        // the rescale-to-fit step to crush every *unrelated* eighth note elsewhere in a busy
        // measure — the extra spacing budget for chords/accidentals is capped precisely so a busy
        // measure degrades toward plain proportional spacing instead of a collapsed mess.
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(8), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.F, 1, 4), new NoteValue(8), 0, 0.5, Staff.Treble),
            new(new Pitch(NoteLetter.G, 1, 4), new NoteValue(8), 0, 1, Staff.Treble),
            new(new Pitch(NoteLetter.A, 0, 4), new NoteValue(8), 0, 1.5, Staff.Treble),
            new(new Pitch(NoteLetter.G, 1, 4), new NoteValue(8), 0, 2, Staff.Treble),
            new(new Pitch(NoteLetter.F, 1, 4), new NoteValue(8), 0, 2.5, Staff.Treble),
            new(new Pitch(NoteLetter.E, 0, 3), new NoteValue(4), 0, 0, Staff.Bass),
            new(new Pitch(NoteLetter.A, 0, 3), new NoteValue(2), 0, 1, Staff.Bass),
            new(new Pitch(NoteLetter.B, 0, 3), new NoteValue(2), 0, 1, Staff.Bass, IsChordContinuation: true),
        ];
        var timeSignature = new TimeSignature(3, new NoteValue(4));
        var score = ScoreWithNotes(notes, timeSignature: timeSignature);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        // Beat 0 -> 0.5 and beat 2 -> 2.5 are both plain, undisturbed eighth-note intervals of
        // the same natural width, with no dense onset touching either end. A uniform final
        // rescale-to-fit should treat them equally; a crowding regression would instead crush the
        // later one disproportionately while leaving the first (before the chord) unaffected.
        double firstGap = scene.Notes.Single(note => note.ScoreOnsetBeats == 0.5).X -
            scene.Notes.Single(note => note.ScoreOnsetBeats == 0 && note.Label == "D4").X;
        double laterGap = scene.Notes.Single(note => note.ScoreOnsetBeats == 2.5).X -
            scene.Notes.Single(note => note.ScoreOnsetBeats == 2).X;
        Assert.Equal(firstGap, laterGap, 3);
    }

    [Fact]
    public void BuildScore_ChordEarlyInMeasureFollowedByMoreNotes_KeepsLaterOnsetsDistinctAndOrdered()
    {
        // Regression test for a real imported score: a bass 2nd-interval chord at beat 1,
        // followed by several more treble eighth notes through the rest of the measure. The
        // spacing fix that widens the gap around the chord must not "stick" and collapse every
        // later onset in the measure onto the same X.
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(8), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.F, 1, 4), new NoteValue(8), 0, 0.5, Staff.Treble),
            new(new Pitch(NoteLetter.G, 1, 4), new NoteValue(8), 0, 1, Staff.Treble),
            new(new Pitch(NoteLetter.A, 0, 4), new NoteValue(8), 0, 1.5, Staff.Treble),
            new(new Pitch(NoteLetter.G, 1, 4), new NoteValue(8), 0, 2, Staff.Treble),
            new(new Pitch(NoteLetter.F, 1, 4), new NoteValue(8), 0, 2.5, Staff.Treble),
            new(new Pitch(NoteLetter.E, 0, 3), new NoteValue(4), 0, 0, Staff.Bass),
            new(new Pitch(NoteLetter.A, 0, 3), new NoteValue(2), 0, 1, Staff.Bass),
            new(new Pitch(NoteLetter.B, 0, 3), new NoteValue(2), 0, 1, Staff.Bass, IsChordContinuation: true),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        double[] trebleXsInBeatOrder = scene.Notes
            .Where(note => note.Address?.NoteIndex < 6)
            .OrderBy(note => note.ScoreOnsetBeats)
            .Select(note => note.X)
            .ToArray();
        Assert.Equal(6, trebleXsInBeatOrder.Length);
        for (int index = 1; index < trebleXsInBeatOrder.Length; index++)
        {
            Assert.True(
                trebleXsInBeatOrder[index] > trebleXsInBeatOrder[index - 1],
                $"Expected strictly increasing X by onset order, but note {index} ({trebleXsInBeatOrder[index]}) " +
                $"did not advance past note {index - 1} ({trebleXsInBeatOrder[index - 1]}).");
        }
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(2, 2)]
    [InlineData(10, 5)]
    public void ClampFirstVisibleMeasure_RequestedWindow_ClampsToScoreBounds(
        int requestedMeasure,
        int expectedMeasure)
    {
        var score = CreateScore(measureCount: 6);

        int result = GrandStaffSceneBuilder.ClampFirstVisibleMeasure(score, requestedMeasure);

        Assert.Equal(expectedMeasure, result);
    }

    [Fact]
    public void BuildScore_DottedEighthChord_ReturnsNotationPrimitives()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.F, 1, 4), new NoteValue(8, 1), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.A, 0, 4), new NoteValue(8, 1), 0, 0, Staff.Treble),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(2, scene.Notes.Count);
        Assert.Equal(scene.Notes[0].X, scene.Notes[1].X);
        Assert.Equal(
            [new ScoreNoteAddress(0, 0), new ScoreNoteAddress(0, 1)],
            scene.Notes.Select(note => note.Address));
        Assert.All(scene.Notes, note => Assert.True(note.IsFilled));
        Assert.All(scene.Notes, note => Assert.True(note.HasStem));
        Assert.All(scene.Notes, note => Assert.True(note.HasDot));
        Assert.All(scene.Notes, note => Assert.Equal(1, note.FlagCount));
        Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Accidental);
        Assert.Equal(
            4,
            scene.Lines.Count(line => line.Kind is GrandStaffLineKind.Barline or GrandStaffLineKind.FinalBarline));
    }

    [Fact]
    public void BuildScore_ChordNotesASecondApart_DisplacesOneNoteheadAndSharesOneStem()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(4), 0, 0, Staff.Treble, IsChordContinuation: true),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(2, scene.Notes.Count);
        Assert.NotEqual(scene.Notes[0].X, scene.Notes[1].X);
        Assert.Single(scene.Notes, note => note.HasStem);
    }

    [Theory]
    [InlineData(4, NoteLetter.C, 4, 1.15)]
    [InlineData(2, NoteLetter.C, 4, 1.32)]
    [InlineData(1, NoteLetter.C, 4, 1.54)]
    [InlineData(4, NoteLetter.D, 5, -1.15)] // Its stem goes down, so the lower head goes to its left.
    public void BuildScore_ChordNotesASecondApart_SaysHowFarAHeadStandsFromItsColumn(
        int denominator,
        NoteLetter lower,
        int octave,
        double expectedDistance)
    {
        ScoreNote[] notes =
        [
            new(new Pitch(lower, 0, octave), new NoteValue(denominator), 0, 0, Staff.Treble),
            new(new Pitch(lower + 1, 0, octave), new NoteValue(denominator), 0, 0, Staff.Treble, IsChordContinuation: true),
        ];

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        GrandStaffHeadShift shift = Assert.Single(scene.HeadShifts);
        Assert.Equal(expectedDistance, shift.DistanceInStaffSpaces);
        GrandStaffNote moved = scene.Notes[expectedDistance > 0 ? 1 : 0];
        GrandStaffNote inColumn = scene.Notes[expectedDistance > 0 ? 0 : 1];
        Assert.Equal(moved.X, shift.X);
        Assert.Equal(inColumn.X, shift.ColumnX);
        Assert.Equal(Math.Sign(expectedDistance), Math.Sign(shift.LimitX - shift.X));
    }

    [Fact]
    public void BuildScore_SecondNextToAnotherOnset_LimitsItsHeadToThatNote()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 0, 4), new NoteValue(8), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(8), 0, 0, Staff.Treble, IsChordContinuation: true),
            new(new Pitch(NoteLetter.G, 0, 4), new NoteValue(8), 0, 0.5, Staff.Treble),
        ];

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        Assert.Equal(scene.Notes[2].X, Assert.Single(scene.HeadShifts).LimitX);
    }

    [Theory]
    [InlineData(NoteLetter.C, 6, Staff.Treble, 4)] // Two ledger lines over the staff, stem down.
    [InlineData(NoteLetter.C, 6, Staff.Treble, 8)]
    [InlineData(NoteLetter.C, 2, Staff.Bass, 4)] // Two under it, stem up.
    public void BuildScore_NoteFarOffTheStaff_HasAStemToTheMiddleLine(NoteLetter letter, int octave, Staff staff, int denominator)
    {
        ScoreNote[] notes =
        [
            new(new Pitch(letter, 0, octave), new NoteValue(denominator), 0, 0, staff, BeamState: BeamState.Begin),
            new(new Pitch(letter, 0, octave), new NoteValue(denominator), 0, 0.5, staff, BeamState: BeamState.End),
        ];

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(
            ScoreWithNotes(denominator == 8 ? notes : [notes[0] with { BeamState = BeamState.None }]), firstVisibleMeasure: 0);

        double[] staffLines = [.. scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Staff)
            .Select(line => line.Y0)
            .OrderDescending()];
        double middleY = staffLines[staff == Staff.Treble ? 2 : 7];
        Assert.All(scene.Notes, note => Assert.Equal(middleY, note.StemEndY!.Value, 6));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)] // The upper head of a half note chord draws no stem either, but it is no whole note.
    [InlineData(4, false)]
    public void BuildScore_ChordOnLedgerLines_SaysWhichHeadsAndLedgerLinesAreAWholeNotes(int denominator, bool isWhole)
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.A, 0, 3), new NoteValue(denominator), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.C, 0, 4), new NoteValue(denominator), 0, 0, Staff.Treble, IsChordContinuation: true),
        ];

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        Assert.Equal([isWhole, isWhole], scene.Notes.Select(note => note.IsWhole));
        GrandStaffLine[] ledgerLines = [.. scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Ledger)];
        Assert.NotEmpty(ledgerLines);
        Assert.All(ledgerLines, line => Assert.Equal(isWhole, line.IsWholeNoteLedger));
    }

    [Theory]
    [InlineData(NoteLetter.F, 4)] // Low, as if its stem went up: the upper head goes right.
    [InlineData(NoteLetter.D, 5)] // High, as if its stem went down: the lower head goes left.
    public void BuildScore_WholeNotesASecondApart_StandFurtherApartThanHalfNotesAndClearOfTheBarline(NoteLetter lower, int octave)
    {
        double[] GetHeadXs(int denominator, params NoteLetter[] letters) =>
        [
            .. GrandStaffSceneBuilder.BuildScore(
                    ScoreWithNotes([.. letters.Select((letter, index) => new ScoreNote(
                        new Pitch(letter, 0, octave), new NoteValue(denominator), 0, 0, Staff.Treble, IsChordContinuation: index > 0))]),
                    firstVisibleMeasure: 0)
                .Notes.Select(note => note.X),
        ];

        double[] whole = GetHeadXs(1, lower, lower + 1);
        double[] half = GetHeadXs(2, lower, lower + 1);

        Assert.True(whole[1] - whole[0] > (half[1] - half[0]) * 1.2);
        Assert.True(whole[0] >= GetHeadXs(1, lower)[0] - 1e-5);
    }

    [Theory]
    [InlineData(NoteLetter.G, NoteLetter.A, true)] // The whole note below stays, and the other voice's head clears its wider one.
    [InlineData(NoteLetter.A, NoteLetter.G, false)] // The whole note above moves, and only its left side meets the other head.
    public void BuildScore_WholeNoteASecondFromAnotherVoice_IsClearedOnItsWideSide(
        NoteLetter whole,
        NoteLetter other,
        bool isFurtherApart)
    {
        double GetDistance(NoteValue value)
        {
            ScoreNote[] notes =
            [
                new(new Pitch(whole, 0, 4), value, 0, 0, Staff.Treble),
                new(new Pitch(other, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
            ];
            IReadOnlyList<GrandStaffNote> heads = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0).Notes;
            return Math.Abs(heads[1].X - heads[0].X);
        }

        Assert.Equal(isFurtherApart, GetDistance(new NoteValue(1)) > GetDistance(new NoteValue(2)) + 1e-9);
    }

    [Fact]
    public void BuildScore_ChordNotesAThirdApart_KeepsSameXButStillSharesOneStem()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 0, Staff.Treble, IsChordContinuation: true),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(2, scene.Notes.Count);
        Assert.Equal(scene.Notes[0].X, scene.Notes[1].X);
        Assert.Single(scene.Notes, note => note.HasStem);
    }

    [Fact]
    public void BuildScore_DenseChordWithAccidental_WidensGapToNextOnsetWithoutMovingBarlines()
    {
        ScoreNote[] denseNotes =
        [
            new(new Pitch(NoteLetter.C, 1, 4), new NoteValue(4), 0, 2, Staff.Treble, Accidental: ScoreAccidental.Sharp),
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(4), 0, 2, Staff.Treble, IsChordContinuation: true),
            new(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 2.25, Staff.Treble),
        ];
        ScoreNote[] sparseNotes =
        [
            new(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 2, Staff.Treble),
            new(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 2.25, Staff.Treble),
        ];

        var denseScene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(denseNotes), firstVisibleMeasure: 0);
        var sparseScene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(sparseNotes), firstVisibleMeasure: 0);

        // Compare against the chord's undisplaced (stem-owning) member, C#4 — the displaced D4
        // moves for a different reason (Phase 2's notehead displacement) and would conflate the
        // two effects.
        double denseGap = denseScene.Notes.Single(note => note.Label == "E4").X -
            denseScene.Notes.Single(note => note.Label == "C#4").X;
        double sparseGap = sparseScene.Notes.Single(note => note.Label == "E4").X -
            sparseScene.Notes.Single(note => note.Label == "C4").X;
        Assert.True(
            denseGap > sparseGap,
            $"Expected the dense onset to reserve more room before its neighbor (dense: {denseGap}, sparse: {sparseGap}).");

        var denseBarlines = denseScene.Lines.Where(line => line.Kind == GrandStaffLineKind.Barline).Select(line => line.X0);
        var sparseBarlines = sparseScene.Lines.Where(line => line.Kind == GrandStaffLineKind.Barline).Select(line => line.X0);
        Assert.Equal(sparseBarlines, denseBarlines);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void BuildScore_MeasureLedByAnAccidental_KeepsTheGlyphClearOfTheBarlineBeforeIt(int measureIndex)
    {
        // A sharp is drawn 0.95 staff space wide, 7.2 px on a 916 x 240 canvas (440 px per scene-X unit), so with half of
        // that, the barline's own half and 1 px of air its centre has to be at least 0.012 right of the barline.
        ScoreMeasure[] measures = Enumerable.Range(0, 2)
            .Select(index => new ScoreMeasure(
                [
                    new ScoreNote(
                        new Pitch(NoteLetter.F, index == measureIndex ? 1 : 0, 4),
                        new NoteValue(4),
                        index,
                        0,
                        Staff.Treble,
                        Accidental: index == measureIndex ? ScoreAccidental.Sharp : null),
                    new ScoreNote(new Pitch(NoteLetter.G, 0, 4), new NoteValue(4), index, 1, Staff.Treble),
                ],
                []))
            .ToArray();
        var score = new Score("test", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0, measures);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        GrandStaffGlyph accidental = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Accidental);
        double barlineBefore = scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Barline && line.X0 < accidental.X)
            .Max(line => line.X0);
        Assert.True(
            accidental.X - barlineBefore >= 0.012,
            $"The accidental (X={accidental.X}) sits on the barline before it (X={barlineBefore}).");
    }

    [Fact]
    public void BuildScore_MeasureWithoutALeadingAccidental_KeepsItsNotesWhereTheyWere()
    {
        ScoreNote[] withLaterAccidental =
        [
            new(new Pitch(NoteLetter.G, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.F, 1, 4), new NoteValue(4), 0, 1, Staff.Treble, Accidental: ScoreAccidental.Sharp),
        ];
        ScoreNote[] withNone =
        [
            new(new Pitch(NoteLetter.G, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.F, 0, 4), new NoteValue(4), 0, 1, Staff.Treble),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(withLaterAccidental), firstVisibleMeasure: 0);
        var plain = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(withNone), firstVisibleMeasure: 0);

        Assert.Equal(plain.Notes[0].X, scene.Notes[0].X);
    }

    // Measured on a real 916 x 240 canvas (440 px per scene-X unit across the staff): the previous note's stem stands half a
    // notehead (4.5 px) right of its centre, and a sharp's ink reaches 3.6 px left of the glyph's centre. Both plus 1 px of
    // air are 0.0207 scene-X (9.1 px); the glyph's centre sits 0.024 scene-X left of its note, so the note needs to sit at
    // least that much plus 0.0207 right of the one before it.
    private const double ReachLeftOfAnAccidentalGlyph = 0.0207;

    [Fact]
    public void BuildScore_AccidentalsOnCrowdedEighths_KeepEachGlyphClearOfThePreviousNote()
    {
        // The shape of a real generated Accidentals exercise (Basic rhythm, seed 1, measure 3): two accidentals on
        // beamed eighths, then more accidentals on the quarters after them. Four accidental onsets in one measure used
        // to exhaust the spacing budget, which left the second eighth's sharp drawn on the first eighth's stem.
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 1, 4), new NoteValue(8), 0, 0, Staff.Treble, Accidental: ScoreAccidental.Sharp),
            new(new Pitch(NoteLetter.F, 1, 4), new NoteValue(8), 0, 0.5, Staff.Treble, Accidental: ScoreAccidental.Sharp),
            new(new Pitch(NoteLetter.B, -1, 4), new NoteValue(4), 0, 1, Staff.Treble, Accidental: ScoreAccidental.Flat),
            new(new Pitch(NoteLetter.A, 0, 4), new NoteValue(4), 0, 2, Staff.Treble),
            new(new Pitch(NoteLetter.E, -1, 4), new NoteValue(4), 0, 3, Staff.Treble, Accidental: ScoreAccidental.Flat),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        AssertAccidentalsClearOfPreviousNote(scene);
    }

    [Fact]
    public void BuildScore_AccidentalsOnCrowdedEighths_KeepEveryNoteInsideItsMeasure()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 1, 4), new NoteValue(8), 0, 0, Staff.Treble, Accidental: ScoreAccidental.Sharp),
            new(new Pitch(NoteLetter.F, 1, 4), new NoteValue(8), 0, 0.5, Staff.Treble, Accidental: ScoreAccidental.Sharp),
            new(new Pitch(NoteLetter.B, -1, 4), new NoteValue(4), 0, 1, Staff.Treble, Accidental: ScoreAccidental.Flat),
            new(new Pitch(NoteLetter.A, 0, 4), new NoteValue(4), 0, 2, Staff.Treble),
            new(new Pitch(NoteLetter.E, -1, 4), new NoteValue(4), 0, 3, Staff.Treble, Accidental: ScoreAccidental.Flat),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        double[] barlines = scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Barline)
            .Select(line => line.X0)
            .Order()
            .ToArray();
        double measureStart = barlines.First(barline => barline < scene.Notes.Min(note => note.X) - 0.0001);
        double measureEnd = barlines.First(barline => barline > scene.Notes.Max(note => note.X));
        Assert.All(scene.Notes, note => Assert.InRange(note.X, measureStart, measureEnd - 0.02 + 0.000001));
    }

    [Theory]
    [InlineData(SightReadingRhythmPreset.Basic, Staff.Treble)]
    [InlineData(SightReadingRhythmPreset.Basic, Staff.Bass)]
    [InlineData(SightReadingRhythmPreset.Extended, Staff.Treble)]
    [InlineData(SightReadingRhythmPreset.Syncopated, Staff.Treble)]
    [InlineData(SightReadingRhythmPreset.Syncopated, Staff.Bass)]
    [InlineData(SightReadingRhythmPreset.Compound, Staff.Treble)]
    public void BuildScore_AccidentalsExercisesWithEighths_KeepEveryGlyphClearOfThePreviousNote(
        SightReadingRhythmPreset rhythmPreset,
        Staff staff)
    {
        for (int seed = 1; seed <= 25; seed++)
        {
            var options = new SightReadingExerciseOptions(
                staff,
                SightReadingPresetId.Accidentals,
                16,
                NoteReadingMode.PitchAndRhythm,
                RhythmPreset: rhythmPreset);
            Score score = ScoreFingeringGenerator.Generate(
                SightReadingExerciseComposer.Compose(options, new Random(seed)));

            for (int firstMeasure = 0; firstMeasure < score.Measures.Count; firstMeasure += 5)
            {
                var scene = GrandStaffSceneBuilder.BuildScore(
                    score,
                    firstMeasure,
                    showNoteLabels: false,
                    showFingerings: false,
                    drawRests: true,
                    drawTies: true);

                AssertAccidentalsClearOfPreviousNote(scene, $"{rhythmPreset} {staff} seed {seed} from measure {firstMeasure}");
            }
        }
    }

    private static void AssertAccidentalsClearOfPreviousNote(GrandStaffScene scene, string context = "scene")
    {
        GrandStaffNote[] notes = scene.Notes.OrderBy(note => note.X).ToArray();
        foreach (GrandStaffGlyph accidental in scene.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.Accidental))
        {
            GrandStaffNote owner = FindAccidentalOwner(scene, accidental);
            GrandStaffNote? previous = notes.LastOrDefault(note => note.X < owner.X - 0.0001);
            if (previous is null || scene.Lines.Any(line =>
                    line.Kind == GrandStaffLineKind.Barline && line.X0 > previous.X && line.X0 < owner.X))
            {
                continue;
            }

            Assert.True(
                owner.X - previous.X >= (owner.X - accidental.X) + ReachLeftOfAnAccidentalGlyph - 0.000001,
                $"{context}: the {accidental.Text} before {owner.Label} (X={owner.X}) is {owner.X - previous.X} right of " +
                $"{previous.Label}, which would draw it on that note's stem or head.");
        }
    }

    // Measured on a real 916 x 240 canvas (440 px per scene-X unit, 7.5 px staff space): a note's stem stands half a
    // notehead (4.5 px) from its head's centre and is drawn 2 px wide, and every accidental's ink ends where a sharp's does,
    // 3.58 px right of the glyph's X. A stem-down stem is left of the head, in the accidental's way.
    private const double PixelsPerSceneX = 440;
    private const double StemOffsetFromHeadPx = 4.5;
    private const double StemHalfWidthPx = 1;
    private const double AirBetweenAccidentalAndStemPx = 1;
    private const double AccidentalInkReachPx = 3.58;

    [Theory]
    [InlineData(ScoreAccidental.Sharp)]
    [InlineData(ScoreAccidental.Flat)]
    public void BuildScore_StemDownNoteWithAnAccidental_KeepsTheGlyphClearOfItsOwnStem(ScoreAccidental accidental)
    {
        // C5 is above the middle line, so its stem points down: the stem stands on the left of the head, where the
        // accidental goes. At 0.019 scene-X the sharp's ink overlapped the stem and the flat's touched it (0.14 px).
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, accidental == ScoreAccidental.Sharp ? 1 : -1, 5), new NoteValue(4), 0, 0, Staff.Treble, Accidental: accidental),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        GrandStaffNote note = Assert.Single(scene.Notes);
        Assert.True(note.HasStem);
        Assert.Equal(StemDirection.Down, note.StemDirection);
        GrandStaffGlyph glyph = Assert.Single(scene.Glyphs, candidate => candidate.Kind == GrandStaffGlyphKind.Accidental);
        AssertGlyphClearOfOwnDownStem(glyph, note, "a single stem-down note");
    }

    [Fact]
    public void BuildScore_DoubleSharp_IsOneStaffSpaceTall()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.F, 2, 5), new NoteValue(4), 0, 0, Staff.Treble, Accidental: ScoreAccidental.DoubleSharp),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        GrandStaffGlyph glyph = Assert.Single(scene.Glyphs, candidate => candidate.Kind == GrandStaffGlyphKind.Accidental);
        Assert.Equal(1.0, glyph.Height!.Value / GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble), tolerance: 0.02);
    }

    [Theory]
    [InlineData(ScoreAccidental.DoubleFlat, -2)]
    [InlineData(ScoreAccidental.SharpSharp, 2)]
    public void BuildScore_WideAccidental_KeepsClearOfTheNoteAndTheBarlineBeforeIt(ScoreAccidental accidental, int alter)
    {
        // The wide sign stands between two eighths in one measure and first in the next.
        ScoreNote At(int measureIndex, int index, bool isAltered) => new(
            new Pitch(NoteLetter.B, isAltered ? alter : 0, 4), new NoteValue(8), measureIndex, index / 2.0, Staff.Treble,
            Accidental: isAltered ? accidental : null);
        ScoreMeasure[] measures =
        [
            new([.. Enumerable.Range(0, 8).Select(index => At(0, index, isAltered: index == 5))], []),
            new([.. Enumerable.Range(0, 8).Select(index => At(1, index, isAltered: index == 0))], []),
        ];
        var score = new Score("test", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0, measures);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 5);

        // The sign ends where a sharp would and reaches as far left as it is wide.
        double width = (accidental == ScoreAccidental.DoubleFlat ? 1.74 : 2.044) * 7.5276;
        GrandStaffGlyph[] signs = [.. scene.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.Accidental)];
        Assert.Equal(2, signs.Length);
        Assert.All(signs, sign =>
        {
            double inkLeft = (sign.X * PixelsPerSceneX) + AccidentalInkReachPx - width;
            double noteBefore = scene.Notes.Where(note => note.X < sign.X).Select(note => note.X).DefaultIfEmpty(-1).Max();
            double barlineBefore = scene.Lines
                .Where(line => line.Kind == GrandStaffLineKind.Barline && line.X0 < sign.X).Max(line => line.X0);
            Assert.True(inkLeft > (noteBefore * PixelsPerSceneX) + StemOffsetFromHeadPx + StemHalfWidthPx, "the note before it");
            Assert.True(inkLeft > (barlineBefore * PixelsPerSceneX) + StemHalfWidthPx, "the barline before it");
        });
    }

    [Fact]
    public void BuildScore_BeamedStemDownPairWithAccidentals_KeepsEachGlyphClearOfItsOwnStem()
    {
        // The stem direction of a beamed pair comes from the beam, not from the note, so the clearance has to follow it.
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.F, 1, 5), new NoteValue(8), 0, 0, Staff.Treble, BeamState: BeamState.Begin, Accidental: ScoreAccidental.Sharp),
            new(new Pitch(NoteLetter.E, -1, 5), new NoteValue(8), 0, 0.5, Staff.Treble, BeamState: BeamState.End, Accidental: ScoreAccidental.Flat),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        Assert.All(scene.Notes, note => Assert.Equal(StemDirection.Down, note.StemDirection));
        GrandStaffNote[] byX = scene.Notes.OrderBy(note => note.X).ToArray();
        GrandStaffGlyph[] glyphs = scene.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.Accidental).OrderBy(glyph => glyph.X).ToArray();
        AssertGlyphClearOfOwnDownStem(glyphs[0], byX[0], "the beamed sharp");
        AssertGlyphClearOfOwnDownStem(glyphs[1], byX[1], "the beamed flat");
    }

    [Fact]
    public void BuildScore_StemUpNoteWithAnAccidental_KeepsTheGlyphAsFarFromTheHeadAsAStemDownOne()
    {
        // The book sets every sign the same third of a staff space from its head, wherever the stem points.
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.F, 1, 4), new NoteValue(4), 0, 0, Staff.Treble, Accidental: ScoreAccidental.Sharp),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        GrandStaffNote note = Assert.Single(scene.Notes);
        Assert.Equal(StemDirection.Up, note.StemDirection);
        GrandStaffGlyph glyph = Assert.Single(scene.Glyphs, candidate => candidate.Kind == GrandStaffGlyphKind.Accidental);
        Assert.Equal(0.024, note.X - glyph.X, precision: 5);
    }

    [Theory]
    [InlineData(SightReadingRhythmPreset.Fixed, Staff.Treble)]
    [InlineData(SightReadingRhythmPreset.Fixed, Staff.Bass)]
    [InlineData(SightReadingRhythmPreset.Basic, Staff.Treble)]
    [InlineData(SightReadingRhythmPreset.Basic, Staff.Bass)]
    [InlineData(SightReadingRhythmPreset.Extended, Staff.Treble)]
    [InlineData(SightReadingRhythmPreset.Syncopated, Staff.Bass)]
    [InlineData(SightReadingRhythmPreset.Compound, Staff.Treble)]
    public void BuildScore_AccidentalsExercises_KeepEveryGlyphClearOfItsOwnStemDownStem(
        SightReadingRhythmPreset rhythmPreset,
        Staff staff)
    {
        int checkedGlyphs = 0;
        for (int seed = 1; seed <= 25; seed++)
        {
            var options = new SightReadingExerciseOptions(
                staff,
                SightReadingPresetId.Accidentals,
                16,
                rhythmPreset == SightReadingRhythmPreset.Fixed ? NoteReadingMode.PitchAndOrder : NoteReadingMode.PitchAndRhythm,
                RhythmPreset: rhythmPreset);
            Score score = ScoreFingeringGenerator.Generate(
                SightReadingExerciseComposer.Compose(options, new Random(seed)));

            for (int firstMeasure = 0; firstMeasure < score.Measures.Count; firstMeasure += 5)
            {
                var scene = GrandStaffSceneBuilder.BuildScore(
                    score,
                    firstMeasure,
                    showNoteLabels: false,
                    showFingerings: false,
                    drawRests: true,
                    drawTies: true);

                foreach (GrandStaffGlyph glyph in scene.Glyphs.Where(candidate => candidate.Kind == GrandStaffGlyphKind.Accidental))
                {
                    GrandStaffNote owner = FindAccidentalOwner(scene, glyph);
                    if (owner.HasStem && owner.StemDirection == StemDirection.Down)
                    {
                        AssertGlyphClearOfOwnDownStem(
                            glyph,
                            owner,
                            $"{rhythmPreset} {staff} seed {seed} from measure {firstMeasure}");
                        checkedGlyphs++;
                    }
                }
            }
        }

        Assert.True(checkedGlyphs >= 10, $"Only {checkedGlyphs} stem-down accidentals were examined.");
    }

    /// <summary>The accidental's note: the nearest note at the glyph's height a little to its right.</summary>
    private static GrandStaffNote FindAccidentalOwner(GrandStaffScene scene, GrandStaffGlyph accidental) =>
        scene.Notes
            .Where(note => note.X > accidental.X && note.X - accidental.X < 0.035)
            .MinBy(note => Math.Abs(note.Y - accidental.Y) + (note.X - accidental.X))!;

    private static void AssertGlyphClearOfOwnDownStem(
        GrandStaffGlyph glyph,
        GrandStaffNote note,
        string context)
    {
        double stemLeftEdgeX = note.X - ((StemOffsetFromHeadPx + StemHalfWidthPx) / PixelsPerSceneX);
        double inkRightEdgeX = glyph.X + (AccidentalInkReachPx / PixelsPerSceneX);
        double gapPx = (stemLeftEdgeX - inkRightEdgeX) * PixelsPerSceneX;
        Assert.True(
            gapPx >= AirBetweenAccidentalAndStemPx - 0.01,
            $"{context}: the {glyph.Text} before {note.Label} leaves {gapPx:F2} px to its own stem, " +
            $"wanted at least {AirBetweenAccidentalAndStemPx} px.");
    }

    [Fact]
    public void BuildScore_AccidentalsDerivedFromTheKeySignature_ReserveTheSameRoomAsExplicitOnes()
    {
        // The renderer draws a glyph for a note whose alteration differs from the key signature even when the score states
        // no accidental for it (MusicXML omits the element for a repeated accidental, and a hand-built score may never
        // state one). Those glyphs landed on the previous note's stem because only explicit accidentals got spacing room.
        Pitch[] pitches = [new(NoteLetter.C, 1, 4), new(NoteLetter.F, 1, 4), new(NoteLetter.B, -1, 4), new(NoteLetter.A, 0, 4), new(NoteLetter.E, -1, 4)];
        NoteValue[] values = [new(8), new(8), new(4), new(4), new(4)];
        double[] beats = [0, 0.5, 1, 2, 3];
        ScoreAccidental?[] explicitAccidentals = [ScoreAccidental.Sharp, ScoreAccidental.Sharp, ScoreAccidental.Flat, null, ScoreAccidental.Flat];

        ScoreNote[] Notes(bool stateAccidentals) => pitches
            .Select((pitch, index) => new ScoreNote(
                pitch, values[index], 0, beats[index], Staff.Treble,
                Accidental: stateAccidentals ? explicitAccidentals[index] : null))
            .ToArray();
        var explicitScene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(Notes(stateAccidentals: true)), firstVisibleMeasure: 0);
        var derivedScene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(Notes(stateAccidentals: false)), firstVisibleMeasure: 0);

        Assert.Equal(
            explicitScene.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.Accidental).Select(glyph => glyph.Text),
            derivedScene.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.Accidental).Select(glyph => glyph.Text));
        Assert.Equal(explicitScene.Notes.Select(note => note.X), derivedScene.Notes.Select(note => note.X));
        AssertAccidentalsClearOfPreviousNote(derivedScene, "derived accidentals in C major");
    }

    [Fact]
    public void BuildScore_DerivedNaturalInASharpKey_ReservesRoomLikeAnExplicitNatural()
    {
        // In G major (one sharp) a plain F is a natural against the key signature and is drawn with a natural sign.
        Pitch[] pitches = [new(NoteLetter.D, 0, 5), new(NoteLetter.F, 0, 5), new(NoteLetter.G, 0, 5), new(NoteLetter.F, 0, 5)];
        NoteValue[] values = [new(8), new(8), new(4), new(4)];
        double[] beats = [0, 0.5, 1, 2];

        ScoreNote[] Notes(bool stateAccidentals) => pitches
            .Select((pitch, index) => new ScoreNote(
                pitch, values[index], 0, beats[index], Staff.Treble,
                Accidental: stateAccidentals && pitch.Letter == NoteLetter.F ? ScoreAccidental.Natural : null))
            .ToArray();
        var explicitScene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(Notes(true), keyFifths: 1), firstVisibleMeasure: 0);
        var derivedScene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(Notes(false), keyFifths: 1), firstVisibleMeasure: 0);

        Assert.Equal(2, derivedScene.Glyphs.Count(glyph => glyph.Kind == GrandStaffGlyphKind.Accidental && glyph.Text == "♮"));
        Assert.Equal(explicitScene.Notes.Select(note => note.X), derivedScene.Notes.Select(note => note.X));
    }

    [Fact]
    public void BuildScore_NoteThatMatchesTheKeySignature_ReservesNoExtraRoom()
    {
        // Guard: in G major an F sharp prints no glyph, so it must be spaced exactly like a plain note with no glyph.
        Pitch[] sharpPitches = [new(NoteLetter.G, 0, 4), new(NoteLetter.F, 1, 4), new(NoteLetter.A, 0, 4), new(NoteLetter.F, 1, 4)];
        Pitch[] plainPitches = [new(NoteLetter.G, 0, 4), new(NoteLetter.E, 0, 4), new(NoteLetter.A, 0, 4), new(NoteLetter.E, 0, 4)];
        NoteValue[] values = [new(8), new(8), new(4), new(4)];
        double[] beats = [0, 0.5, 1, 2];

        ScoreNote[] Notes(Pitch[] pitches) => pitches
            .Select((pitch, index) => new ScoreNote(pitch, values[index], 0, beats[index], Staff.Treble))
            .ToArray();
        var inKey = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(Notes(sharpPitches), keyFifths: 1), firstVisibleMeasure: 0);
        var plain = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(Notes(plainPitches), keyFifths: 1), firstVisibleMeasure: 0);

        Assert.DoesNotContain(inKey.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Accidental);
        Assert.Equal(plain.Notes.Select(note => note.X), inKey.Notes.Select(note => note.X));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void BuildScore_MeasureLedByADerivedAccidental_KeepsTheGlyphClearOfTheBarlineBeforeIt(int measureIndex)
    {
        // Same as the explicit-accidental case above, for a first note whose sharp comes from the key signature (C major).
        ScoreMeasure[] measures = Enumerable.Range(0, 2)
            .Select(index => new ScoreMeasure(
                [
                    new ScoreNote(new Pitch(NoteLetter.F, index == measureIndex ? 1 : 0, 4), new NoteValue(4), index, 0, Staff.Treble),
                    new ScoreNote(new Pitch(NoteLetter.G, 0, 4), new NoteValue(4), index, 1, Staff.Treble),
                ],
                []))
            .ToArray();
        var score = new Score("test", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0, measures);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        GrandStaffGlyph accidental = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Accidental);
        double barlineBefore = scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Barline && line.X0 < accidental.X)
            .Max(line => line.X0);
        Assert.True(
            accidental.X - barlineBefore >= 0.012,
            $"The derived accidental (X={accidental.X}) sits on the barline before it (X={barlineBefore}).");
    }

    [Fact]
    public void BuildScore_CursorAtDenseChordOnset_FollowsTheAxis()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 1, 4), new NoteValue(4), 0, 2, Staff.Treble, Accidental: ScoreAccidental.Sharp),
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(4), 0, 2, Staff.Treble, IsChordContinuation: true),
            new(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 2.25, Staff.Treble),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, cursorBeats: 2);

        var cursorLine = Assert.Single(scene.Lines, line => line.Kind == GrandStaffLineKind.Cursor);
        double stemOwnerX = scene.Notes.Single(note => note.HasStem && note.ScoreOnsetBeats == 2).X;
        Assert.Equal(GrandStaffLayout.MapScoreOnsetToX(score, 0, 2, 0), cursorLine.X0, 6);
        Assert.True(stemOwnerX > cursorLine.X0);
    }

    [Fact]
    public void BuildScore_ChordFillsRestOfMeasureAfterLeadingNote_DisplacedMemberStaysAheadOfLeadingNote()
    {
        // Regression test for a real imported score: a single leading note followed immediately
        // by a 2nd-interval chord that fills the rest of the measure (nothing after it). The
        // chord's displaced member moves toward the leading note, so the reserved spacing gap
        // must be strictly more than the displacement itself, or floating-point rounding alone
        // can push the displaced notehead behind the leading note.
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.E, 0, 3), new NoteValue(4), 0, 0, Staff.Bass),
            new(new Pitch(NoteLetter.A, 0, 3), new NoteValue(2), 0, 1, Staff.Bass),
            new(new Pitch(NoteLetter.B, 0, 3), new NoteValue(2), 0, 1, Staff.Bass, IsChordContinuation: true),
        ];
        var score = ScoreWithNotes(notes, timeSignature: new TimeSignature(3, new NoteValue(4)));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        double leadingNoteX = scene.Notes.Single(note => note.Label == "E3").X;
        double displacedChordMemberX = scene.Notes.Where(note => !note.HasStem).Select(note => note.X).Single();
        Assert.True(
            displacedChordMemberX > leadingNoteX,
            $"Displaced chord member (X={displacedChordMemberX}) should stay ahead of the leading note (X={leadingNoteX}).");
    }

    [Fact]
    public void BuildScore_IndependentVoicesAtSharedOnset_DisplaceApartButKeepSeparateStems()
    {
        // Not a chord: neither note carries IsChordContinuation, matching two voices reached via
        // MusicXML <backup> rather than a real <chord/> — see MusicXmlScoreReaderTests for the
        // parser-level distinction this relies on. They're still a 2nd apart and simultaneous, so
        // they must be pulled apart just like a real chord would be — see
        // BuildScore_TwoIndependentVoicesDifferentDurations_DisplaceApartWithSeparateStems for the
        // real-world shape (different durations) this generalizes from.
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(2, scene.Notes.Count);
        Assert.NotEqual(scene.Notes[0].X, scene.Notes[1].X);
        Assert.All(scene.Notes, note => Assert.True(note.HasStem));
    }

    [Fact]
    public void BuildScore_TwoIndependentVoicesDifferentDurations_DisplaceApartWithSeparateStems()
    {
        // Regression test for a real imported score ("foo1", tact 12): a dotted-half A4 and a
        // quarter G#4 share an onset on the treble staff, a 2nd apart, with neither carrying
        // IsChordContinuation. Different durations prove they can never be one real chord (a
        // chord shares a single stem and duration across every member) — they're two independent
        // voices that happen to start together. They still need to be visually pulled apart, or
        // they render on top of each other, but each must keep its own independently-shaped stem.
        // Two-voice notation convention: the upper voice (A4) always stems up and the lower voice
        // (G#4) always stems down, regardless of where either sits relative to the middle line —
        // NOT the single-note automatic rule, which would have put both notes' stems up here.
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.A, 0, 4), new NoteValue(2, dots: 1), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.G, 1, 4), new NoteValue(4), 0, 0, Staff.Treble),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(2, scene.Notes.Count);
        GrandStaffNote a4 = scene.Notes.Single(note => note.Label == "A4");
        GrandStaffNote gSharp4 = scene.Notes.Single(note => note.Label == "G#4");
        Assert.NotEqual(a4.X, gSharp4.X);
        Assert.True(a4.HasStem);
        Assert.True(gSharp4.HasStem);
        Assert.True(a4.HasDot);
        Assert.False(gSharp4.HasDot);
        Assert.Equal(StemDirection.Up, a4.StemDirection);
        Assert.Equal(StemDirection.Down, gSharp4.StemDirection);
    }

    [Fact]
    public void BuildScore_TwoIndependentVoicesFarApart_KeepsIndependentStemDirectionsUnchanged()
    {
        // Two voices sharing an onset but far enough apart (a 5th, not a 2nd) that they never
        // visually collide must NOT be forced into the top-up/bottom-down two-voice convention —
        // that convention exists only to disambiguate notes that would otherwise overlap. Each
        // keeps whatever direction its own explicit MusicXML <stem> specified.
        ScoreNote[] notes =
        [
            new(
                new Pitch(NoteLetter.G, 0, 4),
                new NoteValue(4),
                0,
                0,
                Staff.Treble,
                StemDirection: ScoreStemDirection.Down),
            new(
                new Pitch(NoteLetter.C, 0, 4),
                new NoteValue(4),
                0,
                0,
                Staff.Treble,
                StemDirection: ScoreStemDirection.Up),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        GrandStaffNote g4 = scene.Notes.Single(note => note.Label == "G4");
        GrandStaffNote c4 = scene.Notes.Single(note => note.Label == "C4");
        Assert.Equal(StemDirection.Down, g4.StemDirection);
        Assert.Equal(StemDirection.Up, c4.StemDirection);
    }

    [Fact]
    public void BuildScore_IvanovskayaOpeningCSharp_RendersOnTrebleLedgerLine()
    {
        string fixture = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "mia_sebastians_theme_ivanovskaya_transcription.musicxml");
        var score = new MusicXmlScoreReader().Read(fixture);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var openingNote = Assert.Single(
            scene.Notes,
            note => note.Address == new ScoreNoteAddress(0, 0));
        Assert.Equal("C#4", openingNote.Label);

        GrandStaffLine[] trebleStaffLines = scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Staff)
            .Take(5)
            .ToArray();
        double staffSpace = trebleStaffLines[1].Y0 - trebleStaffLines[0].Y0;
        Assert.Equal(trebleStaffLines[0].Y0 - staffSpace, openingNote.Y, 6);

        var ledgerLine = Assert.Single(
            scene.Lines,
            line => line.Kind == GrandStaffLineKind.Ledger
                && Math.Abs(line.Y0 - openingNote.Y) < 0.000001
                && line.X0 < openingNote.X
                && line.X1 > openingNote.X);
        Assert.Equal(openingNote.Y, ledgerLine.Y1, 6);
    }

    [Fact]
    public void BuildScore_TrebleNoteWellBelowMiddleC_StaysOnTrebleStaffWithLedgerLines()
    {
        // Regression test: a treble-only exercise (e.g. the "ledger lines" preset, which deliberately
        // requires at least one prompt below the staff) can legitimately compose a note as low as A3 —
        // still Staff.Treble throughout, notated with ledger lines below the staff, never Staff.Bass.
        // GrandStaffLayout.GetLivePosition (MIDI < 60 => Bass) exists for *live*, un-scored pitches with
        // no authored staff at all; it must not override an explicitly authored Staff.Treble note just
        // because the pitch alone would read as "bass register" in isolation.
        var lowNote = new ScoreNote(new Pitch(NoteLetter.A, 0, 3), new NoteValue(4), 0, 0, Staff.Treble);
        var higherNote = new ScoreNote(new Pitch(NoteLetter.G, 0, 4), new NoteValue(4), 0, 1, Staff.Treble);
        var score = new Score(
            "test",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [new ScoreMeasure([lowNote, higherNote], [])]);

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        GrandStaffNote renderedLowNote = scene.Notes.Single(note => note.Address == new ScoreNoteAddress(0, 0));

        // GetPosition's raw Y is staff-independent by design (both staves share one continuous diatonic
        // pitch axis) — only GrandStaffLayout.SeparateStaffY's staff-specific push actually splits the two
        // staff systems apart on screen. So the visible symptom of this bug isn't a slightly-off Y among
        // extra ledger lines: a misclassified note gets yanked by a full 2 * StaffSeparationOffset into the
        // other staff's block, exactly matching the reported screenshot (a note sitting on the bass staff,
        // not just under-ledgered on the treble staff).
        double expectedTrebleY = GrandStaffLayout.SeparateStaffY(
            GrandStaffLayout.GetPosition(lowNote.Pitch, Staff.Treble).Y,
            Staff.Treble);
        double bassY = GrandStaffLayout.SeparateStaffY(
            GrandStaffLayout.GetPosition(lowNote.Pitch, Staff.Bass).Y,
            Staff.Bass);
        Assert.NotEqual(bassY, expectedTrebleY); // sanity: the two staves really do render this pitch differently
        Assert.Equal(expectedTrebleY, renderedLowNote.Y, 6);
    }

    [Fact]
    public void Build_LivePerformedNote_HasNoScoreNoteAddress()
    {
        var note = new PerformedNote
        {
            Pitch = new Pitch(NoteLetter.C, 0, 4),
            StartTime = TimeSpan.Zero,
        };

        var scene = GrandStaffSceneBuilder.Build([note], TimeSpan.FromSeconds(0.5));

        Assert.Null(Assert.Single(scene.Notes).Address);
    }

    [Fact]
    public void BuildScore_VisibleNote_ReturnsPlaybackBeatInterval()
    {
        var note = new ScoreNote(
            new Pitch(NoteLetter.C, 0, 4),
            new NoteValue(8),
            MeasureIndex: 2,
            BeatOffset: 1,
            Staff.Treble);
        var score = new Score(
            "test",
            new TimeSignature(6, new NoteValue(8)),
            new Tempo(120),
            0,
            [new ScoreMeasure([], []), new ScoreMeasure([], []), new ScoreMeasure([note], [])]);

        var renderedNote = Assert.Single(
            GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0).Notes);

        Assert.Equal(13, renderedNote.ScoreOnsetBeats);
        Assert.Equal(14, renderedNote.ScoreEndBeats);
    }

    [Fact]
    public void BuildScore_DifferentPitchesOnEachStaff_UsesSeparateLabelRowsBelowEachStaff()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.A, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.F, 1, 5), new NoteValue(4), 0, 1, Staff.Treble),
            new(new Pitch(NoteLetter.C, 0, 3), new NoteValue(4), 0, 2, Staff.Bass),
            new(new Pitch(NoteLetter.A, 0, 2), new NoteValue(4), 0, 3, Staff.Bass),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);
        var renderedNotes = scene.Notes
            .ToDictionary(note => note.Label);
        var staffLines = scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Staff)
            .ToArray();
        double trebleBottomLineY = staffLines.Take(5).Min(line => line.Y0);
        double bassBottomLineY = staffLines.Skip(5).Min(line => line.Y0);

        Assert.Equal(renderedNotes["A4"].LabelY, renderedNotes["F#5"].LabelY);
        Assert.Equal(renderedNotes["C3"].LabelY, renderedNotes["A2"].LabelY);
        Assert.NotEqual(renderedNotes["A4"].LabelY, renderedNotes["C3"].LabelY);
        Assert.True(renderedNotes["A4"].LabelY < trebleBottomLineY);
        Assert.True(renderedNotes["C3"].LabelY < bassBottomLineY);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void BuildScore_SimultaneousNotesOnSameStaff_StacksLabels(int noteCount)
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 0, 3), new NoteValue(4), 0, 2, Staff.Bass),
            new(new Pitch(NoteLetter.E, 0, 3), new NoteValue(4), 0, 2, Staff.Bass),
            new(
                new Pitch(NoteLetter.G, 0, 3),
                new NoteValue(4),
                0,
                2,
                Staff.Bass,
                Fingering: new ScoreFingering(5)),
        ];
        var score = ScoreWithNotes(notes.Take(noteCount).ToArray());

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);
        GrandStaffNote[] renderedNotes = scene.Notes.ToArray();
        var annotationLane = Assert.Single(scene.Bands);
        double[] bassStaffLineYs = scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Staff)
            .Skip(5)
            .Take(2)
            .Select(line => line.Y0)
            .ToArray();
        double renderedStaffSpace = bassStaffLineYs[1] - bassStaffLineYs[0];
        double[] labelYs = renderedNotes
            .Select(note => note.LabelY!.Value)
            .OrderDescending()
            .ToArray();

        Assert.Single(renderedNotes.Select(note => note.X).Distinct());
        Assert.Equal(noteCount, labelYs.Distinct().Count());
        Assert.All(
            labelYs.Zip(labelYs.Skip(1)),
            pair => Assert.True(pair.First - pair.Second >= 2 * renderedStaffSpace));
        Assert.All(
            renderedNotes,
            note => Assert.InRange(note.LabelY!.Value, annotationLane.Y0, annotationLane.Y1));
        if (noteCount == 3)
        {
            // The fingering shares no lane with the note names: it sits above the bass staff, not in the strip below it.
            double fingeringY = Assert.Single(renderedNotes, note => note.Fingering is not null).FingeringY!.Value;
            double bassTopLineY = scene.Lines
                .Where(line => line.Kind == GrandStaffLineKind.Staff)
                .Skip(5)
                .Max(line => line.Y0);
            Assert.True(fingeringY > bassTopLineY);
            Assert.True(fingeringY > annotationLane.Y1);
        }
    }

    [Fact]
    public void BuildScore_IvanovskayaThirdMeasureBassChord_StacksLabelsAndDisplacesNoteheads()
    {
        string fixture = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "mia_sebastians_theme_ivanovskaya_transcription.musicxml");
        var score = new MusicXmlScoreReader().Read(fixture);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);
        GrandStaffNote[] chordNotes = scene.Notes
            .Where(note => note.Address?.MeasureIndex == 2 && note.Label is "A3" or "B3")
            .ToArray();

        Assert.Equal(2, chordNotes.Length);
        // A3 and B3 are a 2nd apart, so the shared-stem chord displaces one notehead to the side.
        Assert.Equal(2, chordNotes.Select(note => note.X).Distinct().Count());
        Assert.Equal(2, chordNotes.Select(note => note.LabelY).Distinct().Count());
        Assert.Single(chordNotes, note => note.HasStem);
    }

    [Theory]
    [InlineData(Staff.Treble, "R3")]
    [InlineData(Staff.Bass, "L3")]
    public void BuildScore_Fingering_LabelsWhichHandPlaysTheNote(Staff staff, string expectedLabel)
    {
        var sourceNote = new ScoreNote(
            new Pitch(NoteLetter.C, 0, staff == Staff.Treble ? 4 : 3),
            new NoteValue(4),
            0,
            0,
            staff,
            Fingering: new ScoreFingering(3));
        var score = SingleNoteScore(sourceNote);

        var renderedNote = Assert.Single(
            GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0).Notes);

        Assert.Equal(expectedLabel, renderedNote.Fingering);
    }

    [Fact]
    public void BuildScore_Fingering_YPositionIgnoresMusicXmlPlacement()
    {
        double? GetFingeringY(ScoreFingeringPlacement? placement)
        {
            var sourceNote = new ScoreNote(
                new Pitch(NoteLetter.C, 0, 4),
                new NoteValue(4),
                0,
                0,
                Staff.Treble,
                Fingering: new ScoreFingering(3, placement));
            var score = SingleNoteScore(sourceNote);
            return GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0).Notes.Single().FingeringY;
        }

        double? aboveY = GetFingeringY(ScoreFingeringPlacement.Above);
        double? belowY = GetFingeringY(ScoreFingeringPlacement.Below);
        double? unspecifiedY = GetFingeringY(null);

        Assert.NotNull(aboveY);
        Assert.Equal(aboveY, belowY);
        Assert.Equal(aboveY, unspecifiedY);
    }

    [Theory]
    [InlineData(Staff.Treble)]
    [InlineData(Staff.Bass)]
    public void BuildScore_Fingering_PositionedAboveNotationStaff(Staff staff)
    {
        var sourceNote = new ScoreNote(
            new Pitch(NoteLetter.C, 0, staff == Staff.Treble ? 4 : 3),
            new NoteValue(4),
            0,
            0,
            staff,
            Fingering: new ScoreFingering(3));
        var score = SingleNoteScore(sourceNote);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);
        var renderedNote = Assert.Single(scene.Notes);
        var staffLines = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).ToArray();
        double staffTopLineY = staff == Staff.Treble
            ? staffLines.Take(5).Max(line => line.Y0)
            : staffLines.Skip(5).Max(line => line.Y0);

        Assert.NotNull(renderedNote.FingeringY);
        Assert.True(renderedNote.FingeringY > staffTopLineY);
    }

    [Theory]
    [InlineData(Staff.Treble)]
    [InlineData(Staff.Bass)]
    public void BuildScore_Fingering_SitsOnTheOppositeSideOfTheStaffFromItsNoteName(Staff staff)
    {
        var sourceNote = new ScoreNote(
            new Pitch(NoteLetter.C, 0, staff == Staff.Treble ? 4 : 3),
            new NoteValue(4),
            0,
            0,
            staff,
            Fingering: new ScoreFingering(5));
        var score = SingleNoteScore(sourceNote);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);
        var renderedNote = Assert.Single(scene.Notes);
        var staffLines = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).ToArray();
        double staffSpace = staffLines[1].Y0 - staffLines[0].Y0;
        double staffTopLineY = staff == Staff.Treble
            ? staffLines.Take(5).Max(line => line.Y0)
            : staffLines.Skip(5).Max(line => line.Y0);

        Assert.NotNull(renderedNote.LabelY);
        Assert.NotNull(renderedNote.FingeringY);
        Assert.True(renderedNote.FingeringY > staffTopLineY);
        Assert.True(renderedNote.FingeringY - renderedNote.LabelY >= 4 * staffSpace);
    }

    [Theory]
    [InlineData(NoteLetter.C, 4)] // five-note preset's lowest possible note: one ledger line below the staff
    [InlineData(NoteLetter.A, 3)] // ledger-lines preset's lowest possible note: two ledger lines below the staff
    public void BuildScore_LowTrebleNoteWithBothLabelAndFingering_FingeringStaysAboveTheTrebleStaff(
        NoteLetter letter,
        int octave)
    {
        // A low treble note drags its note name down toward the bass staff, but its fingering no longer follows it
        // there: the fingering lane is above the treble staff, so the bass staff and the name strip stay clear of it.
        var sourceNote = new ScoreNote(
            new Pitch(letter, 0, octave),
            new NoteValue(4),
            0,
            0,
            Staff.Treble,
            Fingering: new ScoreFingering(3));
        var score = SingleNoteScore(sourceNote);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);
        var renderedNote = Assert.Single(scene.Notes);
        var staffLines = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).ToArray();
        double trebleTopLineY = staffLines.Take(5).Max(line => line.Y0);
        double staffSpace = staffLines[1].Y0 - staffLines[0].Y0;

        Assert.NotNull(renderedNote.FingeringY);
        Assert.True(
            renderedNote.FingeringY!.Value - trebleTopLineY >= staffSpace / 2,
            "Fingering must clear the treble staff's top line by a real margin, not just barely avoid touching it.");
        Assert.True(renderedNote.LabelY < renderedNote.Y);
    }

    [Fact]
    public void BuildScore_FourNoteTrebleChordWithLabelsAndFingering_ShrinksLabelFontAndKeepsTheFingering()
    {
        // Regression test for a reported bug, worst-case variant: a chord stacks one label row per note, which spilled
        // directly onto the bass staff's lines when a fingering row had to share the strip, and merely
        // clamping/compressing all the rows' *positions* to fit still left the label *text* illegibly overlapping
        // (16px-tall text squeezed into much less than 16px of row separation). The label font shrinks in lockstep
        // with the compressed row spacing (see GrandStaffSceneBuilder's LabelFontScale comment) so the
        // row-gap-to-text-height ratio — and so legibility — stays the same as an uncompressed row, just smaller.
        // A triad (the "Chords" exercise preset) only compresses mildly now that the staves are one diatonic step
        // further apart, so this uses four notes. Fingering no longer shares that strip (it sits above the treble
        // staff), so it is not dropped any more: the numbers share one label above the staff instead. An earlier attempt
        // combined all the names into one row on the highest note instead; that was abandoned after visual testing
        // showed it just traded vertical crowding for horizontal crowding between adjacent chords (the "Chords"
        // preset puts one chord on every beat).
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble, Fingering: new ScoreFingering(5)),
            new(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 0, Staff.Treble, Fingering: new ScoreFingering(3)),
            new(new Pitch(NoteLetter.G, 0, 4), new NoteValue(4), 0, 0, Staff.Treble, Fingering: new ScoreFingering(2)),
            new(new Pitch(NoteLetter.B, 0, 4), new NoteValue(4), 0, 0, Staff.Treble, Fingering: new ScoreFingering(1)),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);
        var staffLines = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).ToArray();
        double bassTopLineY = staffLines.Skip(5).Max(line => line.Y0);
        double trebleTopLineY = staffLines.Take(5).Max(line => line.Y0);

        // One combined fingering label for the chord, above the staff, carried by the highest note.
        var fingered = Assert.Single(scene.Notes, note => note.Fingering is not null);
        Assert.Equal("R5321", fingered.Fingering);
        Assert.True(fingered.FingeringY > trebleTopLineY);

        // Still one stacked row per note (not combined) — each clears the bass staff.
        Assert.All(scene.Notes, note => Assert.NotNull(note.LabelY));
        Assert.All(scene.Notes, note => Assert.True(note.LabelY!.Value >= bassTopLineY));
        Assert.Equal(4, scene.Notes.Select(note => note.LabelY).Distinct().Count());

        // All share this staff's one compressed row separation, so they all shrink by the same amount —
        // meaningfully smaller than full size, but not scaled down to nothing.
        double fontScale = Assert.Single(scene.Notes.Select(note => note.LabelFontScale).Distinct());
        Assert.InRange(fontScale, 0.3, 0.99);
    }

    [Theory]
    [InlineData(Staff.Treble)]
    [InlineData(Staff.Bass)]
    public void BuildScore_PitchSelectedNotationStaff_KeepsNoteAboveItsAnnotationLane(Staff staff)
    {
        // C4 on treble and C3 on bass both sit one ledger line below their own staff.
        var sourceNote = new ScoreNote(
            new Pitch(NoteLetter.C, 0, staff == Staff.Treble ? 4 : 3),
            new NoteValue(4),
            0,
            0,
            staff,
            Fingering: new ScoreFingering(3));
        var score = SingleNoteScore(sourceNote);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);
        var renderedNote = Assert.Single(scene.Notes);
        var annotationLane = Assert.Single(scene.Bands);

        Assert.NotNull(renderedNote.LabelY);
        Assert.NotNull(renderedNote.FingeringY);
        Assert.InRange(renderedNote.LabelY.Value, annotationLane.Y0, annotationLane.Y1);
        // The fingering is not in that lane: it is above the staff, well clear of the ledger-line note below it.
        Assert.True(renderedNote.FingeringY.Value > renderedNote.Y);
        Assert.True(renderedNote.Y > annotationLane.Y1);
    }

    [Fact]
    public void BuildScore_DifferentPitches_StayInSameDedicatedStaffLane()
    {
        ScoreNote[] notes =
        [
            new(
                new Pitch(NoteLetter.C, 0, 4),
                new NoteValue(4),
                0,
                0,
                Staff.Treble,
                Fingering: new ScoreFingering(1)),
            new(
                new Pitch(NoteLetter.A, 0, 4),
                new NoteValue(4),
                0,
                1,
                Staff.Treble,
                Fingering: new ScoreFingering(5)),
        ];
        var score = ScoreWithNotes(notes);

        var renderedNotes = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0).Notes
            .ToDictionary(note => note.Label);

        Assert.Equal(renderedNotes["C4"].LabelY, renderedNotes["A4"].LabelY);
        Assert.Equal(renderedNotes["C4"].FingeringY, renderedNotes["A4"].FingeringY);
        Assert.True(renderedNotes["C4"].LabelY < renderedNotes["C4"].Y);
        Assert.True(renderedNotes["A4"].LabelY < renderedNotes["A4"].Y);
    }

    [Fact]
    public void BuildScore_NoteBelowTrebleStaff_DoesNotMoveBassAnnotationLane()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.C, 0, 3), new NoteValue(4), 0, 1, Staff.Bass),
        ];
        var scoreWithLowTreble = ScoreWithNotes(notes);
        var scoreWithoutLowTreble = SingleNoteScore(notes[1]);

        var bassLabelYWithLowTreble = GrandStaffSceneBuilder.BuildScore(scoreWithLowTreble, firstVisibleMeasure: 0)
            .Notes.Single(note => note.Label == "C3").LabelY;
        var bassLabelYAlone = GrandStaffSceneBuilder.BuildScore(scoreWithoutLowTreble, firstVisibleMeasure: 0)
            .Notes.Single(note => note.Label == "C3").LabelY;

        Assert.Equal(bassLabelYAlone, bassLabelYWithLowTreble);
    }

    [Fact]
    public void BuildScore_NoteBelowTrebleStaff_FingeringStaysAboveTheTrebleStaff()
    {
        var sourceNote = new ScoreNote(
            new Pitch(NoteLetter.C, 0, 4),
            new NoteValue(4),
            0,
            0,
            Staff.Treble,
            Fingering: new ScoreFingering(1));
        var score = SingleNoteScore(sourceNote);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);
        var renderedNote = Assert.Single(scene.Notes);
        GrandStaffLine[] staffLines = scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Staff)
            .ToArray();
        double trebleTopLineY = staffLines.Take(5).Max(line => line.Y0);

        Assert.NotNull(renderedNote.FingeringY);
        Assert.True(renderedNote.FingeringY.Value > trebleTopLineY);
    }

    [Theory]
    [InlineData(NoteLetter.F, 3)]
    [InlineData(NoteLetter.D, 3)]
    public void BuildScore_LowPitchMarkedTreble_UsesBassNotationAndAnnotationLane(
        NoteLetter letter,
        int octave)
    {
        var sourceNote = new ScoreNote(
            new Pitch(letter, 0, octave),
            new NoteValue(4),
            0,
            0,
            Staff.Treble,
            Fingering: new ScoreFingering(4));
        var score = SingleNoteScore(sourceNote);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);
        var renderedNote = Assert.Single(scene.Notes);
        var annotationLane = Assert.Single(scene.Bands);

        Assert.Equal("R4", renderedNote.Fingering);
        Assert.NotNull(renderedNote.LabelY);
        Assert.NotNull(renderedNote.FingeringY);
        Assert.InRange(renderedNote.LabelY.Value, annotationLane.Y0, annotationLane.Y1);
        Assert.True(renderedNote.FingeringY.Value > renderedNote.Y);
        Assert.True(renderedNote.Y > annotationLane.Y1);
    }

    [Fact]
    public void BuildScore_OctaveShiftedNote_AutoSelectsStaffFromNotatedPitch()
    {
        var sourceNote = new ScoreNote(
            new Pitch(NoteLetter.B, 0, 4),
            new NoteValue(4),
            0,
            0,
            Staff.Treble,
            SoundingOctavesAboveNotated: 1);
        var score = SingleNoteScore(sourceNote);
        StaffPlacement expectedPosition = GrandStaffLayout.GetPosition(
            new Pitch(NoteLetter.B, 0, 3),
            Staff.Bass);

        var renderedNote = Assert.Single(
            GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0).Notes);

        Assert.Equal(
            GrandStaffLayout.SeparateStaffY(expectedPosition.Y, Staff.Bass),
            renderedNote.Y,
            precision: 6);
    }

    [Fact]
    public void BuildScore_LowBassNote_NoteNameStaysBelowAndFingeringAboveBassStaff()
    {
        var sourceNote = new ScoreNote(
            new Pitch(NoteLetter.F, 0, 1),
            new NoteValue(4),
            0,
            0,
            Staff.Bass,
            Fingering: new ScoreFingering(2));
        var score = SingleNoteScore(sourceNote);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);
        var renderedNote = Assert.Single(scene.Notes);
        GrandStaffLine[] staffLines = scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Staff)
            .ToArray();
        double bassBottomLineY = staffLines.Skip(5).Min(line => line.Y0);
        double bassTopLineY = staffLines.Skip(5).Max(line => line.Y0);
        var annotationLane = Assert.Single(scene.Bands);

        Assert.NotNull(renderedNote.LabelY);
        Assert.NotNull(renderedNote.FingeringY);
        Assert.True(renderedNote.LabelY < bassBottomLineY);
        Assert.True(renderedNote.FingeringY > bassTopLineY);
        Assert.True(renderedNote.Y > annotationLane.Y1);
    }

    [Fact]
    public void BuildScore_HighBassNoteWithLowerBassNote_StaysOnBassStaff()
    {
        var bassNote = new ScoreNote(
            new Pitch(NoteLetter.C, 1, 4),
            new NoteValue(2),
            0,
            1,
            Staff.Bass,
            Fingering: new ScoreFingering(2));
        var score = ScoreWithNotes(
        [
            new ScoreNote(new Pitch(NoteLetter.F, 1, 3), new NoteValue(4), 0, 0, Staff.Bass),
            new ScoreNote(new Pitch(NoteLetter.F, 1, 4), new NoteValue(4), 0, 1, Staff.Treble),
            bassNote,
        ],
        timeSignature: new TimeSignature(3, new NoteValue(4)));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);
        var renderedNote = Assert.Single(scene.Notes, note => note.Label == "C#4");
        GrandStaffLine[] staffLines = scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Staff)
            .ToArray();
        double bassTopLineY = staffLines.Skip(5).Max(line => line.Y0);
        double trebleBottomLineY = staffLines.Take(5).Min(line => line.Y0);

        Assert.Equal("L2", renderedNote.Fingering);
        Assert.True(renderedNote.Y > bassTopLineY);
        Assert.True(renderedNote.Y - bassTopLineY < trebleBottomLineY - renderedNote.Y);
        Assert.Contains(scene.Lines, line =>
            line.Kind == GrandStaffLineKind.Ledger &&
            line.Y0 == renderedNote.Y &&
            line.X0 < renderedNote.X && line.X1 > renderedNote.X);
    }

    [Fact]
    public void BuildScore_SimultaneousTrebleAndMiddleCBass_PreservesSeparateStaves()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 0, 5), new NoteValue(4), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Bass),
        ];
        var score = ScoreWithNotes(notes);
        StaffPlacement expectedTreblePosition = GrandStaffLayout.GetPosition(notes[0].Pitch, Staff.Treble);
        StaffPlacement expectedBassPosition = GrandStaffLayout.GetPosition(notes[1].Pitch, Staff.Bass);

        var renderedNotes = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0).Notes;
        var renderedTrebleNote = Assert.Single(renderedNotes, note => note.Label == "C5");
        var renderedBassNote = Assert.Single(renderedNotes, note => note.Label == "C4");

        Assert.Equal(
            GrandStaffLayout.SeparateStaffY(expectedTreblePosition.Y, Staff.Treble),
            renderedTrebleNote.Y,
            precision: 6);
        Assert.Equal(
            GrandStaffLayout.SeparateStaffY(expectedBassPosition.Y, Staff.Bass),
            renderedBassNote.Y,
            precision: 6);
    }

    /// <summary>
    /// A scale for both hands is written hand by hand: the right hand's G3 stays on the treble staff and the left hand's F4
    /// on the bass staff, where an imported score would route both by pitch.
    /// </summary>
    [Fact]
    public void GetNotationStaff_ScaleForBothHands_KeepsEachHandOnItsOwnStaff()
    {
        Assert.All(ScaleCatalog.Scales, scale =>
        {
            Score score = ScaleExerciseComposer.Compose(scale, ScaleHands.Together, tempoQuarterNotesPerMinute: 60);

            Assert.All(
                score.Measures.SelectMany(measure => measure.Notes),
                note => Assert.Equal(note.Staff, GrandStaffSceneBuilder.GetNotationStaff(score, note)));
        });
    }

    [Fact]
    public void BuildScore_NoteWithoutFingering_LeavesFingeringFieldsNull()
    {
        var sourceNote = new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble);
        var score = SingleNoteScore(sourceNote);

        var renderedNote = Assert.Single(GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0).Notes);

        Assert.Null(renderedNote.Fingering);
        Assert.Null(renderedNote.FingeringY);
    }

    [Theory]
    [InlineData(false, true, false, true)]
    [InlineData(true, false, true, false)]
    public void BuildScore_ShowLabelsOrFingeringsFalse_HidesOnlyThatOneAndKeepsTheOther(
        bool showNoteLabels,
        bool showFingerings,
        bool expectLabel,
        bool expectFingering)
    {
        var sourceNote = new ScoreNote(
            new Pitch(NoteLetter.C, 0, 4),
            new NoteValue(4),
            0,
            0,
            Staff.Treble,
            Fingering: new ScoreFingering(3));
        var score = SingleNoteScore(sourceNote);

        var scene = GrandStaffSceneBuilder.BuildScore(
            score,
            firstVisibleMeasure: 0,
            showNoteLabels: showNoteLabels,
            showFingerings: showFingerings);

        var renderedNote = Assert.Single(scene.Notes);
        Assert.Equal(expectLabel, renderedNote.LabelY is not null);
        Assert.Equal(expectFingering, renderedNote.Fingering is not null);
        Assert.Equal(expectFingering, renderedNote.FingeringY is not null);
    }

    [Fact]
    public void BuildScore_NoteNames_UseSeparateLanesBelowEachPopulatedStaffAndFingeringsAboveIt()
    {
        ScoreNote[] notes =
        [
            new(
                new Pitch(NoteLetter.C, 0, 4),
                new NoteValue(4),
                0,
                0,
                Staff.Treble,
                Fingering: new ScoreFingering(1)),
            new(
                new Pitch(NoteLetter.D, 0, 4),
                new NoteValue(4),
                0,
                1,
                Staff.Treble,
                Fingering: new ScoreFingering(2)),
            new(
                new Pitch(NoteLetter.C, 0, 3),
                new NoteValue(4),
                0,
                2,
                Staff.Bass,
                StemDirection: ScoreStemDirection.Down,
                Fingering: new ScoreFingering(5)),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(2, scene.Bands.Count);
        GrandStaffLine[] staffLines = scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Staff)
            .ToArray();
        double trebleBottomLineY = staffLines.Take(5).Min(line => line.Y0);
        double bassBottomLineY = staffLines.Skip(5).Min(line => line.Y0);
        GrandStaffNote[] trebleNotes = scene.Notes.Where(note => note.Label is "C4" or "D4").ToArray();
        var bassNote = Assert.Single(scene.Notes, note => note.Label == "C3");
        double trebleLabelY = Assert.Single(trebleNotes.Select(note => note.LabelY).Distinct())!.Value;
        double trebleFingeringY = Assert.Single(trebleNotes.Select(note => note.FingeringY).Distinct())!.Value;
        var trebleLane = Assert.Single(
            scene.Bands,
            band => trebleLabelY >= band.Y0 && trebleLabelY <= band.Y1);
        var bassLane = Assert.Single(
            scene.Bands,
            band => bassNote.LabelY >= band.Y0 && bassNote.LabelY <= band.Y1);

        double trebleTopLineY = staffLines.Take(5).Max(line => line.Y0);
        double bassTopLineY = staffLines.Skip(5).Max(line => line.Y0);

        Assert.True(trebleLane.Y1 < trebleBottomLineY);
        Assert.True(bassLane.Y1 < bassBottomLineY);
        Assert.NotEqual(trebleLabelY, bassNote.LabelY);
        // Each fingering lane is above its own staff and outside both name lanes.
        Assert.True(trebleFingeringY > trebleTopLineY);
        Assert.True(bassNote.FingeringY!.Value > bassTopLineY);
        Assert.True(bassNote.FingeringY!.Value < trebleLane.Y0);
        Assert.DoesNotContain(
            scene.Bands,
            band => trebleFingeringY >= band.Y0 && trebleFingeringY <= band.Y1);
        Assert.DoesNotContain(
            scene.Bands,
            band => bassNote.FingeringY!.Value >= band.Y0 && bassNote.FingeringY!.Value <= band.Y1);
    }

    [Fact]
    public void BuildScore_HighLeftHandNotes_UseTrebleNotationAndStackSimultaneousLabels()
    {
        ScoreNote[] notes =
        [
            new(
                new Pitch(NoteLetter.G, 0, 4),
                new NoteValue(4),
                0,
                0,
                Staff.Treble,
                StemDirection: ScoreStemDirection.Down,
                Fingering: new ScoreFingering(3)),
            new(
                new Pitch(NoteLetter.C, 0, 4),
                new NoteValue(4),
                0,
                0,
                Staff.Bass,
                StemDirection: ScoreStemDirection.Up,
                Fingering: new ScoreFingering(4)),
            new(
                new Pitch(NoteLetter.D, 0, 4),
                new NoteValue(4),
                0,
                1,
                Staff.Bass,
                StemDirection: ScoreStemDirection.Up,
                Fingering: new ScoreFingering(3)),
            new(
                new Pitch(NoteLetter.E, 0, 4),
                new NoteValue(4),
                0,
                2,
                Staff.Bass,
                StemDirection: ScoreStemDirection.Up,
                Fingering: new ScoreFingering(2)),
            new(
                new Pitch(NoteLetter.F, 0, 4),
                new NoteValue(4),
                0,
                3,
                Staff.Bass,
                StemDirection: ScoreStemDirection.Up,
                Fingering: new ScoreFingering(1)),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var annotationLane = Assert.Single(scene.Bands);
        GrandStaffNote[] leftHandNotes = scene.Notes.Where(note => note.Label is "C4" or "D4" or "E4" or "F4").ToArray();
        GrandStaffLine[] staffLines = scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Staff)
            .ToArray();
        double renderedStaffSpace = staffLines[1].Y0 - staffLines[0].Y0;
        double trebleBottomLineY = staffLines.Take(5).Min(line => line.Y0);
        var expectedNoteYs = new Dictionary<string, double>
        {
            ["C4"] = trebleBottomLineY - renderedStaffSpace,
            ["D4"] = trebleBottomLineY - (renderedStaffSpace / 2),
            ["E4"] = trebleBottomLineY,
            ["F4"] = trebleBottomLineY + (renderedStaffSpace / 2),
        };
        Assert.All(
            leftHandNotes,
            note => Assert.Equal(expectedNoteYs[note.Label], note.Y, 6));

        double lowestTrebleNotationY = scene.Notes.Min(note =>
        {
            double noteHeadBottomY = note.Y - (renderedStaffSpace * 0.4);
            double stemEndY = note.HasStem
                ? note.StemEndY ?? note.Y + (note.StemDirection == StemDirection.Up
                    ? renderedStaffSpace * 3
                    : -(renderedStaffSpace * 3))
                : note.Y;
            return Math.Min(noteHeadBottomY, stemEndY);
        });
        double lowestLedgerY = scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Ledger)
            .Min(line => line.Y0);
        lowestTrebleNotationY = Math.Min(lowestTrebleNotationY, lowestLedgerY);
        Assert.True(
            lowestTrebleNotationY - annotationLane.Y1 >= (renderedStaffSpace / 2) - 0.000001);

        Assert.Equal(2, scene.Notes.Select(note => note.LabelY).Distinct().Count());
        // The two notes sounding together (right hand G4, left hand C4) share one fingering label on the higher note;
        // every fingering is in one row above the treble staff.
        Assert.Equal("L4R3", Assert.Single(scene.Notes, note => note.Label == "G4").Fingering);
        Assert.Null(Assert.Single(scene.Notes, note => note.Label == "C4").Fingering);
        Assert.Single(scene.Notes.Where(note => note.Fingering is not null).Select(note => note.FingeringY).Distinct());
        Assert.All(scene.Notes, note => Assert.InRange(note.LabelY!.Value, annotationLane.Y0, annotationLane.Y1));
        double trebleTopLineY = staffLines.Take(5).Max(line => line.Y0);
        Assert.All(
            scene.Notes.Where(note => note.Fingering is not null),
            note => Assert.True(note.FingeringY!.Value > trebleTopLineY));
        Assert.All(
            leftHandNotes.Where(note => note.Label == "C4"),
            note => Assert.Contains(
                scene.Lines,
                line => line.Kind == GrandStaffLineKind.Ledger && line.X0 < note.X && line.X1 > note.X));
        Assert.All(
            leftHandNotes.Where(note => note.Label is "D4" or "E4" or "F4"),
            note => Assert.DoesNotContain(
                scene.Lines,
                line => line.Kind == GrandStaffLineKind.Ledger && line.X0 < note.X && line.X1 > note.X));
    }

    [Fact]
    public void BuildScore_VisibleNotes_AddOneInterStaffAnnotationBand()
    {
        var sourceNote = new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble);
        var score = SingleNoteScore(sourceNote);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var band = Assert.Single(scene.Bands);
        GrandStaffLine[] staffLines = scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Staff)
            .ToArray();
        double trebleBottomLineY = staffLines.Take(5).Min(line => line.Y0);
        double bassTopLineY = staffLines.Skip(5).Max(line => line.Y0);
        Assert.True(band.Y1 < trebleBottomLineY);
        Assert.True(band.Y0 > bassTopLineY);
    }

    [Fact]
    public void BuildScore_ShowNoteLabelsAndFingeringsFalse_HasNoBands()
    {
        var sourceNote = new ScoreNote(
            new Pitch(NoteLetter.C, 0, 4),
            new NoteValue(4),
            0,
            0,
            Staff.Treble,
            Fingering: new ScoreFingering(3));
        var score = SingleNoteScore(sourceNote);

        var scene = GrandStaffSceneBuilder.BuildScore(
            score,
            firstVisibleMeasure: 0,
            showNoteLabels: false,
            showFingerings: false);

        Assert.Empty(scene.Bands);
    }

    [Fact]
    public void BuildScore_NoteWithFingering_BandCoversOnlyTheNoteNameRow()
    {
        var sourceNote = new ScoreNote(
            new Pitch(NoteLetter.C, 0, 4),
            new NoteValue(4),
            0,
            0,
            Staff.Treble,
            Fingering: new ScoreFingering(3));
        var score = SingleNoteScore(sourceNote);

        var withFingering = Assert.Single(
            GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0).Bands);
        var labelOnly = Assert.Single(
            GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, showFingerings: false).Bands);

        var renderedNote = Assert.Single(
            GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0).Notes);
        Assert.Equal(labelOnly, withFingering);
        Assert.True(withFingering.Y1 >= renderedNote.LabelY);
        Assert.True(renderedNote.FingeringY > withFingering.Y1);
    }

    [Fact]
    public void BuildScore_NoteNameBand_EnclosesTheNoteNameText()
    {
        // The note name hangs below its row's Y, so the band must reach one text height lower, not stop at the row.
        var sourceNote = new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble);
        var score = SingleNoteScore(sourceNote);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var band = Assert.Single(scene.Bands);
        double nameBottomY = Assert.Single(scene.Notes).LabelY!.Value - (NoteNameFontPixels * SceneUnitsPerPixel);
        Assert.True(band.Y0 <= nameBottomY, $"The band ends at {band.Y0}, inside the note name that ends at {nameBottomY}.");
    }

    [Fact]
    public void BuildScore_Band_SpansFullStaffWidth()
    {
        var sourceNote = new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble);
        var score = SingleNoteScore(sourceNote);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var band = Assert.Single(scene.Bands);
        var staffLine = scene.Lines.First(line => line.Kind == GrandStaffLineKind.Staff);
        Assert.Equal(staffLine.X0, band.X0, 6);
        Assert.Equal(staffLine.X1, band.X1, 6);
    }

    [Fact]
    public void BuildScore_KeyAndTimeSignature_ReturnsGlyphsOnBothStaves()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.F, 1, 4), new NoteValue(4), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.C, 1, 3), new NoteValue(4), 0, 1, Staff.Bass),
        ];
        var score = ScoreWithNotes(notes, keyFifths: 2, timeSignature: new TimeSignature(6, new NoteValue(8)));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var keySignatureGlyphs = scene.Glyphs
            .Where(glyph => glyph.Kind == GrandStaffGlyphKind.KeySignature)
            .ToArray();
        var timeSignatureGlyphs = scene.Glyphs
            .Where(glyph => glyph.Kind == GrandStaffGlyphKind.TimeSignature)
            .ToArray();
        GrandStaffLine[] staffLines = scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Staff)
            .ToArray();
        double renderedStaffSpace = staffLines[1].Y0 - staffLines[0].Y0;
        double expectedKeySignatureHeight = 2.732 * renderedStaffSpace;
        double expectedTimeSignatureHeight = 2 * renderedStaffSpace;
        double expectedTimeSignatureX = keySignatureGlyphs.Max(glyph => glyph.X) + 0.03;

        Assert.Equal(4, keySignatureGlyphs.Length);
        Assert.All(keySignatureGlyphs, glyph =>
        {
            Assert.Equal(keySignatureGlyphs.Min(sign => sign.X), glyph.SignatureX);
            Assert.True(glyph.Height.HasValue);
            Assert.Equal(expectedKeySignatureHeight, glyph.Height.Value, precision: 6);
        });
        Assert.Equal(4, timeSignatureGlyphs.Length);
        Assert.All(timeSignatureGlyphs, glyph =>
        {
            Assert.True(glyph.Height.HasValue);
            Assert.Equal(expectedTimeSignatureHeight, glyph.Height.Value, precision: 6);
            Assert.Equal(expectedTimeSignatureX, glyph.X, precision: 6);
        });
        Assert.DoesNotContain(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Accidental);
    }

    [Fact]
    public void BuildScore_MeterChange_DrawsNewSignatureAndUsesItAtTheNextWindow()
    {
        var score = new Score("Mixed meter", new TimeSignature(4, new NoteValue(4)), new Tempo(100), 0,
        [
            new ScoreMeasure([new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(1), 0, 0, Staff.Treble)], []),
            new ScoreMeasure([new ScoreNote(new Pitch(NoteLetter.D, 0, 4), new NoteValue(4, 1), 1, 0, Staff.Treble)], [],
                LengthInBeats: 1.5, TimeSignature: new TimeSignature(3, new NoteValue(8))),
        ]);

        var first = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);
        var change = first.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.TimeSignature && glyph.X > GrandStaffLayout.ScoreX0).ToArray();
        Assert.Equal(4, change.Length);
        Assert.Equal(["3", "8", "3", "8"], change.Select(glyph => glyph.Text));
        Assert.True(change.Max(glyph => glyph.X) < first.Notes.Max(note => note.X));

        var second = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 1);
        Assert.Equal(["3", "8", "3", "8"], second.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.TimeSignature).Select(glyph => glyph.Text));
    }

    /// <summary>
    /// A phone's 640 px canvas has 302 px per scene-X unit and 7.53 px per staff space. A 4 is 1.59 staff spaces wide there and
    /// a 12 is 2.76, and both keep a quarter of a staff space from the barline or the new key before them and from the notes.
    /// </summary>
    [Theory]
    [InlineData(3, 4, null, 1.59)]
    [InlineData(12, 8, null, 2.76)]
    [InlineData(3, 4, 2, 1.59)]
    [InlineData(12, 8, -3, 2.76)]
    public void BuildScore_MeterChangeInsideARow_HasRoomForItOnAPhone(int numerator, int denominator, int? keyFifths, double meterWidth)
    {
        const double phoneStaffSpacesPerSceneX = 302 / 7.5276;
        const double gap = 0.25;
        const double barlineHalfWidth = 0.1;
        const double halfSign = 0.5;
        var scene = BuildMeterChange(new TimeSignature(numerator, new NoteValue(denominator)), keyFifths, measuresPerRow: 5);

        GrandStaffGlyph[] meter = GetMeterChange(scene);
        Assert.Equal(4, meter.Length);
        double roomEndX = Assert.NotNull(meter[0].RoomEndX);
        double barlineX = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Barline && line.X0 < meter[0].X).Max(line => line.X0);
        double[] keySignXs = [.. scene.Glyphs
            .Where(glyph => glyph.Kind == GrandStaffGlyphKind.KeySignature && glyph.X > barlineX)
            .Select(glyph => glyph.X)];
        Assert.Equal(keyFifths is null, keySignXs.Length == 0);
        double roomStart = keySignXs.Length == 0
            ? (barlineX * phoneStaffSpacesPerSceneX) + barlineHalfWidth
            : (keySignXs.Max() * phoneStaffSpacesPerSceneX) + halfSign;
        Assert.True((roomEndX * phoneStaffSpacesPerSceneX) - roomStart >= meterWidth + (2 * gap));
        // The heads stand on the axis that starts there.
        Assert.Equal(roomEndX + 0.0146, scene.Notes.Where(note => note.X > barlineX).Min(note => note.X), 6);
    }

    /// <summary>Twelve measures in a row: the digits have air beside them only as far as the notes keep half the measure.</summary>
    [Theory]
    [InlineData(3, 4)]
    [InlineData(6, 8)]
    [InlineData(12, 8)]
    public void BuildScore_MeterChangeInADenseRow_LeavesItsNotesHalfOfIt(int numerator, int denominator)
    {
        var scene = BuildMeterChange(new TimeSignature(numerator, new NoteValue(denominator)), keyFifths: null, measuresPerRow: 12);

        Assert.InRange(GetFractionLeftForNotes(scene), 0.499, 1);
    }

    /// <summary>However short a measure and long its new key, a third of it is left for its notes.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(8)]
    [InlineData(12)]
    public void BuildScore_KeyAndMeterChangeInAShortMeasure_LeaveItsNotesAThirdOfIt(int measuresPerRow)
    {
        var scene = BuildMeterChange(new TimeSignature(2, new NoteValue(4)), keyFifths: 2, measuresPerRow, previousKeyFifths: -7);

        Assert.InRange(GetFractionLeftForNotes(scene), 0.33, 1);
    }

    [Fact]
    public void BuildScore_TimeSymbols_DrawOneSignPerStaffOnItsMiddleLine()
    {
        var score = new Score(
            "Signs",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(60),
            0,
            [
                new ScoreMeasure([], []),
                new ScoreMeasure([], [], TimeSignature: new TimeSignature(2, new NoteValue(2))) { TimeSymbol = ScoreTimeSymbol.Cut },
                new ScoreMeasure([], []),
            ])
        {
            TimeSymbol = ScoreTimeSymbol.Common,
        };

        var first = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 2);
        var second = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 2, visibleMeasureCount: 1);

        GrandStaffGlyph[] GetSigns(GrandStaffScene scene) =>
            [.. scene.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.TimeSignature)];
        Assert.Equal(["𝄴", "𝄴", "𝄵", "𝄵"], GetSigns(first).Select(glyph => glyph.Text));
        Assert.All(GetSigns(first)[..2], glyph => Assert.True(glyph.X < GrandStaffLayout.ScoreX0 && glyph.RoomEndX is null));
        Assert.All(GetSigns(first)[2..], glyph => Assert.True(glyph.X > GrandStaffLayout.ScoreX0 && glyph.RoomEndX is not null));
        double[] middleLineYs = [.. StaffLineYsOf(first, Staff.Treble).Order().Skip(2).Take(1), .. StaffLineYsOf(first, Staff.Bass).Order().Skip(2).Take(1)];
        Assert.Equal([.. middleLineYs, .. middleLineYs], GetSigns(first).Select(glyph => glyph.Y));
        // A row that starts after the change opens with the sign still in effect.
        Assert.Equal(["𝄵", "𝄵"], GetSigns(second).Select(glyph => glyph.Text));
    }

    [Fact]
    public void BuildScore_OpeningMeter_HasNoRoomOfItsOwn()
    {
        var scene = BuildMeterChange(new TimeSignature(3, new NoteValue(4)), keyFifths: null, measuresPerRow: 5);

        Assert.All(
            scene.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.TimeSignature && glyph.X < GrandStaffLayout.ScoreX0),
            glyph => Assert.Null(glyph.RoomEndX));
    }

    // The part of the measure with the meter change that comes after its signature.
    private static double GetFractionLeftForNotes(GrandStaffScene scene)
    {
        double roomEndX = Assert.NotNull(GetMeterChange(scene)[0].RoomEndX);
        double[] barlineXs = [.. scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Barline).Select(line => line.X0).Distinct().Order()];
        double startX = barlineXs.Last(x => x < roomEndX);
        double endX = barlineXs.First(x => x > roomEndX);
        return (endX - roomEndX) / (endX - startX);
    }

    private static GrandStaffGlyph[] GetMeterChange(GrandStaffScene scene) =>
    [
        .. scene.Glyphs.Where(glyph => glyph.Kind == GrandStaffGlyphKind.TimeSignature && glyph.X > GrandStaffLayout.ScoreX0),
    ];

    // A 4/4 row whose second measure is in another meter, and in another key if one is given.
    private static GrandStaffScene BuildMeterChange(
        TimeSignature meter,
        int? keyFifths,
        int measuresPerRow,
        int previousKeyFifths = 0)
    {
        // An E flat in E flat major or an E in D major is in the key, and prints no accidental.
        ScoreNote Note(int measureIndex, int fifths) =>
            new(new Pitch(NoteLetter.E, fifths <= -2 ? -1 : 0, 4), new NoteValue(4), measureIndex, 0, Staff.Treble);
        double lengthInBeats = meter.Numerator * 4.0 / meter.BeatNoteValue.Denominator;
        int changedKey = keyFifths ?? previousKeyFifths;
        ScoreMeasure[] measures =
        [
            new([Note(0, previousKeyFifths)], []),
            new([Note(1, changedKey)], [], LengthInBeats: lengthInBeats, KeyFifths: keyFifths, TimeSignature: meter),
            .. Enumerable.Range(2, 10).Select(index => new ScoreMeasure([], [])),
        ];
        return GrandStaffSceneBuilder.BuildScore(
            new Score("Meter change", new TimeSignature(4, new NoteValue(4)), new Tempo(100), previousKeyFifths, measures),
            firstVisibleMeasure: 0,
            visibleMeasureCount: measuresPerRow);
    }

    [Fact]
    public void BuildScore_ExplicitAccidentalInKeySignature_ReturnsCourtesyGlyph()
    {
        var note = new ScoreNote(
            new Pitch(NoteLetter.F, 1, 4),
            new NoteValue(4),
            0,
            0,
            Staff.Treble,
            Accidental: ScoreAccidental.Sharp);
        var score = SingleNoteScore(note, keyFifths: 1);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var renderedNote = Assert.Single(scene.Notes);
        var accidental = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Accidental);
        Assert.Equal("♯", accidental.Text);
        Assert.True(accidental.X < renderedNote.X);
        Assert.Equal(renderedNote.Y, accidental.Y);
    }

    [Theory]
    [InlineData(ScoreFermata.Upright, "𝄐", true)]
    [InlineData(ScoreFermata.Inverted, "𝄑", false)]
    public void BuildScore_Fermata_ReturnsOrientedGlyph(
        ScoreFermata fermata,
        string expectedGlyph,
        bool isAboveNote)
    {
        var note = new ScoreNote(
            new Pitch(NoteLetter.C, 0, 4),
            new NoteValue(4),
            0,
            0,
            Staff.Treble,
            Fermata: fermata);
        var score = SingleNoteScore(note);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var renderedNote = Assert.Single(scene.Notes);
        var renderedFermata = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Fermata);
        Assert.Equal(expectedGlyph, renderedFermata.Text);
        Assert.Equal(renderedNote.X, renderedFermata.X);
        Assert.Equal(isAboveNote, renderedFermata.Y > renderedNote.Y);
    }

    [Theory]
    [InlineData(ScoreArticulation.Tenuto, "–")]
    [InlineData(ScoreArticulation.Accent, ">")]
    [InlineData(ScoreArticulation.Staccatissimo, "▾")]
    public void BuildScore_Articulation_ReturnsGlyphAboveNoteOutsideStem(
        ScoreArticulation articulation,
        string expectedGlyph)
    {
        var note = new ScoreNote(
            new Pitch(NoteLetter.C, 0, 4),
            new NoteValue(4),
            0,
            0,
            Staff.Treble,
            Articulation: articulation);
        var score = SingleNoteScore(note);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var renderedNote = Assert.Single(scene.Notes);
        var renderedGlyph = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Articulation);
        Assert.Equal(expectedGlyph, renderedGlyph.Text);
        Assert.Equal(renderedNote.X, renderedGlyph.X);
        Assert.True(renderedGlyph.Y > renderedNote.Y);
    }

    [Fact]
    public void BuildScore_TrillMarkOrnament_ReturnsTrGlyphAboveNote()
    {
        var note = new ScoreNote(
            new Pitch(NoteLetter.C, 0, 4),
            new NoteValue(4),
            0,
            0,
            Staff.Treble,
            Ornament: ScoreOrnament.TrillMark);
        var score = SingleNoteScore(note);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var renderedNote = Assert.Single(scene.Notes);
        var renderedGlyph = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Ornament);
        Assert.Equal("tr", renderedGlyph.Text);
        Assert.Equal(renderedNote.X, renderedGlyph.X);
        Assert.True(renderedGlyph.Y > renderedNote.Y);
    }

    [Fact]
    public void BuildScore_AccidentalMark_RendersDistinctFromPrintedAccidental()
    {
        var note = new ScoreNote(
            new Pitch(NoteLetter.C, 1, 4),
            new NoteValue(4),
            0,
            0,
            Staff.Treble,
            Accidental: ScoreAccidental.Sharp,
            AccidentalMark: ScoreAccidental.Natural);
        var score = SingleNoteScore(note);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var renderedNote = Assert.Single(scene.Notes);
        var printedAccidental = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Accidental);
        var accidentalMark = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.AccidentalMark);
        Assert.Equal("♯", printedAccidental.Text);
        Assert.Equal("♮", accidentalMark.Text);
        Assert.True(accidentalMark.X.Equals(renderedNote.X));
        Assert.True(accidentalMark.Y > renderedNote.Y);
        Assert.NotEqual(printedAccidental.Y, accidentalMark.Y);
    }

    [Fact]
    public void BuildScore_NoteWithoutNewNotations_RendersNoArticulationOrnamentOrAccidentalMarkGlyphs()
    {
        var note = new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble);
        var score = SingleNoteScore(note);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.DoesNotContain(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Articulation);
        Assert.DoesNotContain(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Ornament);
        Assert.DoesNotContain(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.AccidentalMark);
    }

    [Fact]
    public void BuildScore_SlurSpanningThreeNotes_ReturnsOneArcFromFirstToLastNote()
    {
        ScoreNote[] notes =
        [
            new(
                new Pitch(NoteLetter.C, 0, 4),
                new NoteValue(8),
                0,
                0,
                Staff.Treble,
                Slur: new ScoreSlur(IsStart: true, Number: 1)),
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(8), 0, 0.5, Staff.Treble),
            new(
                new Pitch(NoteLetter.E, 0, 4),
                new NoteValue(8),
                0,
                1,
                Staff.Treble,
                Slur: new ScoreSlur(IsStart: false, Number: 1)),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var slur = Assert.Single(scene.Slurs);
        Assert.Equal(scene.Notes[0].X, slur.X0);
        Assert.Equal(scene.Notes[0].Y, slur.Y0);
        Assert.Equal(scene.Notes[2].X, slur.X1);
        Assert.Equal(scene.Notes[2].Y, slur.Y1);
    }

    [Fact]
    public void BuildScore_OverlappingSlursByNumber_MatchesEachIndependently()
    {
        ScoreNote[] notes =
        [
            new(
                new Pitch(NoteLetter.C, 0, 4),
                new NoteValue(8),
                0,
                0,
                Staff.Treble,
                Slur: new ScoreSlur(true, 1)),
            new(
                new Pitch(NoteLetter.D, 0, 4),
                new NoteValue(8),
                0,
                0.5,
                Staff.Treble,
                Slur: new ScoreSlur(true, 2)),
            new(
                new Pitch(NoteLetter.E, 0, 4),
                new NoteValue(8),
                0,
                1,
                Staff.Treble,
                Slur: new ScoreSlur(false, 1)),
            new(
                new Pitch(NoteLetter.F, 0, 4),
                new NoteValue(8),
                0,
                1.5,
                Staff.Treble,
                Slur: new ScoreSlur(false, 2)),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(2, scene.Slurs.Count);
        var firstSlur = Assert.Single(scene.Slurs, slur => slur.X0 == scene.Notes[0].X);
        Assert.Equal(scene.Notes[2].X, firstSlur.X1);
        var secondSlur = Assert.Single(scene.Slurs, slur => slur.X0 == scene.Notes[1].X);
        Assert.Equal(scene.Notes[3].X, secondSlur.X1);
    }

    [Fact]
    public void BuildScore_NoteWithTieAndSlur_StillRendersSlurCorrectly()
    {
        // The printed grand-staff view does not currently draw a curve for TiesToNext at all (that
        // flag is only used for duration merging and the separate live piano-roll's own tie
        // rendering) — this test proves slur rendering is unaffected by a note also carrying tie
        // data, not that a tie curve and a slur curve visually coexist (there is no tie curve here
        // to coexist with).
        ScoreNote[] notes =
        [
            new(
                new Pitch(NoteLetter.C, 0, 4),
                new NoteValue(8),
                0,
                0,
                Staff.Treble,
                TiesToNext: true,
                Slur: new ScoreSlur(true, 1)),
            new(
                new Pitch(NoteLetter.C, 0, 4),
                new NoteValue(8),
                0,
                0.5,
                Staff.Treble,
                Slur: new ScoreSlur(false, 1)),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var slur = Assert.Single(scene.Slurs);
        Assert.Equal(scene.Notes[0].X, slur.X0);
        Assert.Equal(scene.Notes[1].X, slur.X1);
    }

    [Fact]
    public void BuildScore_UnmatchedSlurStart_RendersNoSlur()
    {
        var note = new ScoreNote(
            new Pitch(NoteLetter.C, 0, 4),
            new NoteValue(4),
            0,
            0,
            Staff.Treble,
            Slur: new ScoreSlur(IsStart: true, Number: 1));
        var score = SingleNoteScore(note);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Empty(scene.Slurs);
    }

    [Fact]
    public void BuildScore_ChordWithArpeggiateMark_ReturnsOneMarkSpanningChordExtent()
    {
        ScoreNote[] notes =
        [
            new(
                new Pitch(NoteLetter.C, 0, 4),
                new NoteValue(4),
                0,
                0,
                Staff.Treble,
                Arpeggio: ScoreArpeggio.Arpeggiate),
            new(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 0, Staff.Treble, IsChordContinuation: true),
            new(new Pitch(NoteLetter.G, 0, 4), new NoteValue(4), 0, 0, Staff.Treble, IsChordContinuation: true),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var mark = Assert.Single(scene.ArpeggioMarks);
        Assert.False(mark.IsNonArpeggiate);
        Assert.True(mark.X < scene.Notes.Min(note => note.X));
        Assert.Equal(scene.Notes.Min(note => note.Y), Math.Min(mark.Y0, mark.Y1));
        Assert.Equal(scene.Notes.Max(note => note.Y), Math.Max(mark.Y0, mark.Y1));
    }

    [Fact]
    public void BuildScore_ChordWithNonArpeggiateMark_ReturnsDistinguishableBracketVariant()
    {
        ScoreNote[] notes =
        [
            new(
                new Pitch(NoteLetter.C, 0, 4),
                new NoteValue(4),
                0,
                0,
                Staff.Treble,
                Arpeggio: ScoreArpeggio.NonArpeggiate),
            new(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 0, Staff.Treble, IsChordContinuation: true),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var mark = Assert.Single(scene.ArpeggioMarks);
        Assert.True(mark.IsNonArpeggiate);
    }

    [Fact]
    public void BuildScore_ChordWithoutArpeggioMark_RendersNoMark()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 0, Staff.Treble, IsChordContinuation: true),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Empty(scene.ArpeggioMarks);
    }

    [Fact]
    public void BuildScore_NonChordNoteWithArpeggioMark_RendersNoMarkAndDoesNotThrow()
    {
        var note = new ScoreNote(
            new Pitch(NoteLetter.C, 0, 4),
            new NoteValue(4),
            0,
            0,
            Staff.Treble,
            Arpeggio: ScoreArpeggio.Arpeggiate);
        var score = SingleNoteScore(note);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Empty(scene.ArpeggioMarks);
    }

    [Theory]
    [InlineData(ScoreGlissandoKind.Glissando)]
    [InlineData(ScoreGlissandoKind.Slide)]
    public void BuildScore_GlissandoOrSlideStartAndStop_ReturnsOneLineConnectingBothNoteheads(
        ScoreGlissandoKind kind)
    {
        ScoreNote[] notes =
        [
            new(
                new Pitch(NoteLetter.C, 0, 4),
                new NoteValue(8),
                0,
                0,
                Staff.Treble,
                Glissando: new ScoreGlissando(true, 1, kind)),
            new(
                new Pitch(NoteLetter.G, 0, 4),
                new NoteValue(8),
                0,
                0.5,
                Staff.Treble,
                Glissando: new ScoreGlissando(false, 1, kind)),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var line = Assert.Single(scene.Lines, candidate => candidate.Kind == GrandStaffLineKind.Glissando);
        Assert.Equal(scene.Notes[0].X, line.X0);
        Assert.Equal(scene.Notes[0].Y, line.Y0);
        Assert.Equal(scene.Notes[1].X, line.X1);
        Assert.Equal(scene.Notes[1].Y, line.Y1);
    }

    [Fact]
    public void BuildScore_OverlappingGlissandiByNumber_MatchesEachIndependently()
    {
        ScoreNote[] notes =
        [
            new(
                new Pitch(NoteLetter.C, 0, 4),
                new NoteValue(8),
                0,
                0,
                Staff.Treble,
                Glissando: new ScoreGlissando(true, 1, ScoreGlissandoKind.Glissando)),
            new(
                new Pitch(NoteLetter.D, 0, 4),
                new NoteValue(8),
                0,
                0.5,
                Staff.Treble,
                Glissando: new ScoreGlissando(true, 2, ScoreGlissandoKind.Glissando)),
            new(
                new Pitch(NoteLetter.E, 0, 4),
                new NoteValue(8),
                0,
                1,
                Staff.Treble,
                Glissando: new ScoreGlissando(false, 1, ScoreGlissandoKind.Glissando)),
            new(
                new Pitch(NoteLetter.F, 0, 4),
                new NoteValue(8),
                0,
                1.5,
                Staff.Treble,
                Glissando: new ScoreGlissando(false, 2, ScoreGlissandoKind.Glissando)),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var glissandoLines = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Glissando).ToArray();
        Assert.Equal(2, glissandoLines.Length);
        var firstLine = Assert.Single(glissandoLines, line => line.X0 == scene.Notes[0].X);
        Assert.Equal(scene.Notes[2].X, firstLine.X1);
        var secondLine = Assert.Single(glissandoLines, line => line.X0 == scene.Notes[1].X);
        Assert.Equal(scene.Notes[3].X, secondLine.X1);
    }

    [Fact]
    public void BuildScore_UnmatchedGlissandoStart_RendersNoLine()
    {
        var note = new ScoreNote(
            new Pitch(NoteLetter.C, 0, 4),
            new NoteValue(4),
            0,
            0,
            Staff.Treble,
            Glissando: new ScoreGlissando(IsStart: true, Number: 1, ScoreGlissandoKind.Glissando));
        var score = SingleNoteScore(note);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.DoesNotContain(scene.Lines, line => line.Kind == GrandStaffLineKind.Glissando);
    }

    [Fact]
    public void BuildScore_OctaveShift8VaFixture_ReturnsBracketAboveShiftedNotes()
    {
        string fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "octave-shift-8va.musicxml");
        var score = new MusicXmlScoreReader().Read(fixture);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        GrandStaffLine[] lines = scene.Lines
            .Where(candidate => candidate.Kind == GrandStaffLineKind.OctaveShift)
            .OrderBy(candidate => candidate.X0)
            .ToArray();
        Assert.Equal(2, lines.Length);
        GrandStaffLine firstSide = lines[0];
        GrandStaffLine secondSide = lines[1];
        var numeral = Assert.Single(
            scene.Glyphs,
            glyph => glyph.Kind == GrandStaffGlyphKind.OctaveShiftNumeral);
        GrandStaffNote firstShiftedNote = Assert.Single(scene.Notes, note => note.Label == "D5");
        GrandStaffNote lastShiftedNote = Assert.Single(scene.Notes, note => note.Label == "F5");
        double[] trebleStaffLineYs = scene.Lines
            .Where(candidate => candidate.Kind == GrandStaffLineKind.Staff)
            .Take(5)
            .Select(candidate => candidate.Y0)
            .Order()
            .ToArray();
        double trebleTopLineY = trebleStaffLineYs[^1];
        double staffSpace = trebleStaffLineYs[1] - trebleStaffLineYs[0];

        Assert.Equal(firstShiftedNote.X, firstSide.X0);
        Assert.Equal(lastShiftedNote.X, secondSide.X1);
        Assert.Equal((firstShiftedNote.X + lastShiftedNote.X) / 2d, firstSide.X1, precision: 10);
        Assert.Equal(firstSide.X1, secondSide.X0);
        Assert.Equal(firstSide.Y0, secondSide.Y1);
        Assert.Equal(firstSide.Y1, secondSide.Y0);
        Assert.True(firstSide.Y1 > firstSide.Y0);
        Assert.True(firstSide.Y0 >= trebleTopLineY + (2.25 * staffSpace));
        Assert.True(firstSide.Y1 < 1);
        Assert.Equal("8", numeral.Text);
        Assert.Equal(firstSide.X0, numeral.X);
        Assert.Equal(firstSide.Y0, numeral.Y);
    }

    [Fact]
    public void BuildScore_OctaveShift8VbFixture_ReturnsBracketBelowShiftedNotes()
    {
        string fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "octave-shift-8vb.musicxml");
        var score = new MusicXmlScoreReader().Read(fixture);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        GrandStaffLine[] lines = scene.Lines
            .Where(candidate => candidate.Kind == GrandStaffLineKind.OctaveShift)
            .OrderBy(candidate => candidate.X0)
            .ToArray();
        Assert.Equal(2, lines.Length);
        GrandStaffLine firstSide = lines[0];
        GrandStaffLine secondSide = lines[1];
        var numeral = Assert.Single(
            scene.Glyphs,
            glyph => glyph.Kind == GrandStaffGlyphKind.OctaveShiftNumeral);
        GrandStaffNote firstShiftedNote = Assert.Single(scene.Notes, note => note.Label == "B2");
        GrandStaffNote lastShiftedNote = Assert.Single(scene.Notes, note => note.Label == "G2");
        double[] bassStaffLineYs = scene.Lines
            .Where(candidate => candidate.Kind == GrandStaffLineKind.Staff)
            .Skip(5)
            .Select(candidate => candidate.Y0)
            .Order()
            .ToArray();
        double bassBottomLineY = bassStaffLineYs[0];
        double staffSpace = bassStaffLineYs[1] - bassStaffLineYs[0];

        Assert.Equal(firstShiftedNote.X, firstSide.X0);
        Assert.Equal(lastShiftedNote.X, secondSide.X1);
        Assert.Equal((firstShiftedNote.X + lastShiftedNote.X) / 2d, firstSide.X1, precision: 10);
        Assert.Equal(firstSide.X1, secondSide.X0);
        Assert.Equal(firstSide.Y0, secondSide.Y1);
        Assert.Equal(firstSide.Y1, secondSide.Y0);
        Assert.True(firstSide.Y1 < firstSide.Y0);
        Assert.True(firstSide.Y0 <= bassBottomLineY - (2.25 * staffSpace));
        Assert.Equal("8", numeral.Text);
        Assert.Equal(firstSide.X0, numeral.X);
        Assert.Equal(firstSide.Y0, numeral.Y);
        double bassLabelY = Assert.IsType<double>(firstShiftedNote.LabelY);
        GrandStaffBand bassAnnotationBand = Assert.Single(
            scene.Bands,
            band => bassLabelY >= band.Y0 && bassLabelY <= band.Y1);
        Assert.True(firstSide.Y1 > bassAnnotationBand.Y1);
    }

    [Fact]
    public void BuildScore_NotesAtMeasureStarts_PositionsAfterBarlines()
    {
        var score = new Score(
            "test",
            new TimeSignature(6, new NoteValue(8)),
            new Tempo(120),
            2,
            [
                new ScoreMeasure(
                    [new ScoreNote(new Pitch(NoteLetter.D, 0, 4), new NoteValue(8), 0, 0, Staff.Treble)],
                    []),
                new ScoreMeasure(
                    [new ScoreNote(new Pitch(NoteLetter.C, 1, 5), new NoteValue(8), 1, 0, Staff.Treble)],
                    []),
            ]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var barlineXs = scene.Lines
            .Where(line => line.Kind is GrandStaffLineKind.Barline or GrandStaffLineKind.FinalBarline)
            .Select(line => line.X0)
            .ToArray();
        double finalBoundaryX = GrandStaffLayout.GetScoreBarlineXs(0, score.Measures.Count)[^1];
        Assert.Equal(2, scene.Notes.Count);
        // Half a head and 2 px of air for both: a flag is drawn right of its stem, so a down stem's flag stays over its head.
        Assert.Equal([StemDirection.Up, StemDirection.Down], scene.Notes.Select(note => note.StemDirection));
        double[] expectedClearances = [0.0146, 0.0146];
        Assert.All(scene.Notes.Zip(expectedClearances), item =>
        {
            double precedingBarlineX = barlineXs.Where(x => x <= item.First.X).Max();
            Assert.Equal(item.Second, item.First.X - precedingBarlineX, precision: 6);
        });
        Assert.Contains(barlineXs, x => Math.Abs(x - finalBoundaryX) < 1e-6);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    public void BuildScore_ConsecutiveEighthNotes_AreSpacedBesideTheCursorAxis(int measureIndex)
    {
        var score = new Score(
            "test",
            new TimeSignature(3, new NoteValue(4)),
            new Tempo(120),
            0,
            Enumerable.Range(0, 5)
                .Select(index => new ScoreMeasure(
                    index == measureIndex
                        ? Enumerable.Range(0, 6)
                            .Select(noteIndex => new ScoreNote(
                                new Pitch(NoteLetter.D, 0, 4),
                                new NoteValue(8),
                                index,
                                noteIndex * 0.5,
                                Staff.Treble))
                            .ToArray()
                        : [],
                    []))
                .ToArray());

        var scene = GrandStaffSceneBuilder.BuildScore(
            score,
            firstVisibleMeasure: 0,
            cursorBeats: (measureIndex * 3) + 0.5);
        double[] noteXs = scene.Notes.Select(note => note.X).ToArray();
        var cursor = Assert.Single(scene.Lines, line => line.Kind == GrandStaffLineKind.Cursor);

        Assert.Equal(6, noteXs.Length);
        Assert.Equal(GrandStaffLayout.MapScoreOnsetToX(score, measureIndex, 0.5, 0), cursor.X0, 6);
        Assert.Equal(cursor.X0 + ScoreHeadPlacement.Inset, noteXs[1], 6);
        for (int index = 2; index < noteXs.Length; index++)
        {
            Assert.Equal(noteXs[1] - noteXs[0], noteXs[index] - noteXs[index - 1], precision: 6);
        }
    }

    [Fact]
    public void BuildScore_BeamEndingNearMeasureBoundary_KeepsNoteAndBeamInsideMeasure()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 0, 4), new NoteValue(8), 0, 0, Staff.Treble, BeamState: BeamState.Begin),
            new(new Pitch(NoteLetter.C, 0, 4), new NoteValue(8), 0, 0.5, Staff.Treble, BeamState: BeamState.Continue),
            new(new Pitch(NoteLetter.C, 0, 4), new NoteValue(8), 0, 1, Staff.Treble, BeamState: BeamState.Continue),
            new(new Pitch(NoteLetter.C, 0, 4), new NoteValue(8), 0, 1.5, Staff.Treble, BeamState: BeamState.Continue),
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(8), 0, 2, Staff.Treble, BeamState: BeamState.Continue),
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(8), 0, 2.5, Staff.Treble, BeamState: BeamState.Continue),
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(8), 0, 3, Staff.Treble, BeamState: BeamState.Continue),
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(8), 0, 3.5, Staff.Treble, BeamState: BeamState.End),
        ];
        var score = new Score(
            "test",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [new ScoreMeasure(notes, []), new ScoreMeasure([], [])]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var beam = Assert.Single(scene.Beams);
        double followingBarlineX = scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Barline && line.X0 > beam.X0)
            .Min(line => line.X0);
        var lastNote = scene.Notes.MaxBy(note => note.X)!;
        Assert.True(followingBarlineX - lastNote.X >= 0.02);
        Assert.True(followingBarlineX - beam.X1 >= 0.02);
    }

    [Fact]
    public void BuildScore_WithoutKeySignature_PreservesTimeSignatureClearanceBeforeOpeningBarline()
    {
        var score = CreateScore(measureCount: 1);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        double timeSignatureX = scene.Glyphs
            .First(glyph => glyph.Kind == GrandStaffGlyphKind.TimeSignature)
            .X;
        // The opening barline stands where the first measure's time starts, and the time signature where it always stood.
        double openingBarlineX = scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Barline && line.X0 <= GrandStaffLayout.ScoreX0)
            .Max(line => line.X0);
        Assert.Equal(GrandStaffLayout.ScoreX0, openingBarlineX);
        Assert.Equal(0.05, openingBarlineX - timeSignatureX, precision: 6);
    }

    [Fact]
    public void BuildScore_OpeningArea_EndsHalfAsFarFromTheStaffStartAsItUsedTo()
    {
        var scene = GrandStaffSceneBuilder.BuildScore(CreateScore(measureCount: 1), firstVisibleMeasure: 0);

        // The clef, key and time signature area ran 0.36 of scene X (163 px on the 240 px score canvas) before the first
        // measure; the user asked for about half of that.
        double staffStartX = scene.Lines.First(line => line.Kind == GrandStaffLineKind.Staff).X0;
        Assert.Equal(0.18, GrandStaffLayout.ScoreX0 - staffStartX, precision: 6);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(-3)]
    public void BuildScore_ThreeAccidentalKey_KeepsTheFullKeySignatureSpacing(int keyFifths)
    {
        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes([], keyFifths: keyFifths), firstVisibleMeasure: 0);

        double[] xs = [.. KeySignatureGlyphs(scene).Select(glyph => glyph.X).Distinct().Order()];
        Assert.Equal(3, xs.Length);
        Assert.All(xs.Zip(xs.Skip(1)), pair => Assert.Equal(0.025, pair.Second - pair.First, precision: 6));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(-7)]
    public void BuildScore_KeyTooWideForTheOpeningArea_SqueezesItSoTheTimeSignatureEndsBeforeTheFirstMeasure(int keyFifths)
    {
        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes([], keyFifths: keyFifths), firstVisibleMeasure: 0);

        double[] xs = [.. KeySignatureGlyphs(scene).Select(glyph => glyph.X).Distinct().Order()];
        double clefX = scene.Glyphs.First(glyph => glyph.Kind == GrandStaffGlyphKind.Clef).X;
        double timeSignatureX = scene.Glyphs.First(glyph => glyph.Kind == GrandStaffGlyphKind.TimeSignature).X;
        Assert.Equal(Math.Abs(keyFifths), xs.Length);
        Assert.True(xs[0] > clefX);
        double spacing = xs[1] - xs[0];
        Assert.True(spacing < 0.025);
        Assert.All(xs.Zip(xs.Skip(1)), pair => Assert.Equal(spacing, pair.Second - pair.First, precision: 6));
        // The time signature's 5 px half width plus 4 px of air, on the 240 px score canvas (451 px per scene-X unit).
        Assert.InRange(timeSignatureX, xs[^1], GrandStaffLayout.ScoreX0 - 0.02 + 1e-9);
    }

    [Fact]
    public void BuildScore_PrimaryBeamGroup_ReturnsConnectedBeamWithoutIndividualFlags()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(8), 0, 0, Staff.Treble, BeamState: BeamState.Begin),
            new(new Pitch(NoteLetter.F, 1, 4), new NoteValue(8), 0, 1, Staff.Treble, BeamState: BeamState.Continue),
            new(new Pitch(NoteLetter.A, 0, 4), new NoteValue(8), 0, 2, Staff.Treble, BeamState: BeamState.End),
        ];
        var score = ScoreWithNotes(notes, keyFifths: 2, timeSignature: new TimeSignature(6, new NoteValue(8)));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var beam = Assert.Single(scene.Beams);
        Assert.Equal(1, beam.Count);
        Assert.Equal(StemDirection.Up, beam.StemDirection);
        Assert.True(beam.X1 > beam.X0);
        Assert.All(scene.Notes, note => Assert.Equal(0, note.FlagCount));
        Assert.All(scene.Notes, note => Assert.NotNull(note.StemEndY));
        Assert.All(scene.Notes, note => Assert.Equal(StemDirection.Up, note.StemDirection));
    }

    [Fact]
    public void BuildScore_BeamedEighthNoteTriplet_ReturnsOneCenteredTupletNumeral()
    {
        var tripletValue = new NoteValue(8, tupletActualNotes: 3, tupletNormalNotes: 2);
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.D, 0, 4), tripletValue, 0, 0, Staff.Treble, BeamState: BeamState.Begin),
            new(new Pitch(NoteLetter.E, 0, 4), tripletValue, 0, 1.0 / 3, Staff.Treble, BeamState: BeamState.Continue),
            new(new Pitch(NoteLetter.F, 0, 4), tripletValue, 0, 2.0 / 3, Staff.Treble, BeamState: BeamState.End),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var beam = Assert.Single(scene.Beams);
        var tuplet = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Tuplet);
        Assert.Equal("3", tuplet.Text);
        Assert.Equal((beam.X0 + beam.X1) / 2, tuplet.X, precision: 6);
        Assert.True(tuplet.Y > Math.Max(beam.Y0, beam.Y1));
    }

    [Fact]
    public void BuildScore_EighthNoteTriplet_OccupiesSameXSpanAsTwoPlainBeats()
    {
        var tripletValue = new NoteValue(8, tupletActualNotes: 3, tupletNormalNotes: 2);
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.D, 0, 4), tripletValue, 0, 1, Staff.Treble, BeamState: BeamState.Begin),
            new(new Pitch(NoteLetter.E, 0, 4), tripletValue, 0, 4.0 / 3, Staff.Treble, BeamState: BeamState.Continue),
            new(new Pitch(NoteLetter.F, 0, 4), tripletValue, 0, 5.0 / 3, Staff.Treble, BeamState: BeamState.End),
            new(new Pitch(NoteLetter.G, 0, 4), new NoteValue(4), 0, 2, Staff.Treble),
            new(new Pitch(NoteLetter.A, 0, 4), new NoteValue(4), 0, 3, Staff.Treble),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        double XOf(NoteLetter letter) => scene.Notes.Single(note => note.Label.StartsWith(letter.ToString())).X;
        double tripletGroupSpan = XOf(NoteLetter.G) - XOf(NoteLetter.C);
        double onePlainBeatSpan = XOf(NoteLetter.A) - XOf(NoteLetter.G);

        // C→G covers a quarter (1 beat) plus the whole triplet group (1 beat, ratio-adjusted) = 2
        // beats; G→A covers exactly 1 plain beat. Rendered X must reflect that 2:1 ratio directly,
        // not just trust MusicalTime's beat math transitively (see lessons.md's axis-trap history
        // in this file).
        Assert.Equal(2 * onePlainBeatSpan, tripletGroupSpan, precision: 3);
    }

    [Fact]
    public void BuildScore_BeamedNonTupletNotes_ReturnsNoTupletNumeral()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(8), 0, 0, Staff.Treble, BeamState: BeamState.Begin),
            new(new Pitch(NoteLetter.F, 1, 4), new NoteValue(8), 0, 1, Staff.Treble, BeamState: BeamState.Continue),
            new(new Pitch(NoteLetter.A, 0, 4), new NoteValue(8), 0, 2, Staff.Treble, BeamState: BeamState.End),
        ];
        var score = ScoreWithNotes(notes, keyFifths: 2, timeSignature: new TimeSignature(6, new NoteValue(8)));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.DoesNotContain(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Tuplet);
    }

    [Fact]
    public void BuildScore_BeamGroupWithExplicitDirection_UsesDirectionForBeamAndStems()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(8), 0, 0, Staff.Treble, BeamState: BeamState.Begin),
            new(
                new Pitch(NoteLetter.F, 0, 4),
                new NoteValue(8),
                0,
                1,
                Staff.Treble,
                BeamState: BeamState.Continue,
                StemDirection: ScoreStemDirection.Down),
            new(new Pitch(NoteLetter.A, 0, 4), new NoteValue(8), 0, 2, Staff.Treble, BeamState: BeamState.End),
        ];
        var score = ScoreWithNotes(notes, timeSignature: new TimeSignature(6, new NoteValue(8)));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        var beam = Assert.Single(scene.Beams);
        Assert.Equal(StemDirection.Down, beam.StemDirection);
        Assert.True(beam.Y0 < scene.Notes[0].Y);
        Assert.True(beam.Y1 < scene.Notes[^1].Y);
        Assert.All(scene.Notes, note =>
        {
            Assert.Equal(StemDirection.Down, note.StemDirection);
            Assert.NotNull(note.StemEndY);
            Assert.True(note.StemEndY.Value < note.Y);
        });
        Assert.All(scene.Notes, note => Assert.Equal(0, note.FlagCount));
    }

    [Fact]
    public void BuildScore_BeamGroupWithConflictingDirections_UsesAutomaticDirection()
    {
        ScoreNote[] notes =
        [
            new(
                new Pitch(NoteLetter.D, 0, 4),
                new NoteValue(8),
                0,
                0,
                Staff.Treble,
                BeamState: BeamState.Begin,
                StemDirection: ScoreStemDirection.Up),
            new(
                new Pitch(NoteLetter.F, 0, 4),
                new NoteValue(8),
                0,
                1,
                Staff.Treble,
                BeamState: BeamState.End,
                StemDirection: ScoreStemDirection.Down),
        ];
        var score = ScoreWithNotes(notes);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(StemDirection.Up, Assert.Single(scene.Beams).StemDirection);
        Assert.All(scene.Notes, note => Assert.Equal(StemDirection.Up, note.StemDirection));
    }

    [Fact]
    public void BuildScore_CustomVisibleMeasureCount_ProducesBarlinesConsistentWithConfiguredWindow()
    {
        var score = CreateScore(measureCount: 6);

        var defaultScene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);
        var narrowedScene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 2);

        // A 6-measure score shows all 5 of the default window's internal/leading barlines, but
        // only 2 of a 2-measure window's — fewer measures fit per page, so fewer barlines are
        // drawn for the same underlying score, directly reflecting the configured window size.
        int defaultBarlineCount = defaultScene.Lines.Count(line => line.Kind == GrandStaffLineKind.Barline);
        int narrowedBarlineCount = narrowedScene.Lines.Count(line => line.Kind == GrandStaffLineKind.Barline);
        Assert.True(
            narrowedBarlineCount < defaultBarlineCount,
            $"Expected fewer barlines in a 2-measure window than the default (default: {defaultBarlineCount}, narrowed: {narrowedBarlineCount}).");

        var expectedBarlineXs = GrandStaffLayout.GetScoreBarlineXs(
            firstVisibleMeasure: 0,
            score.Measures.Count,
            visibleMeasureCount: 2);
        Assert.Equal(2, expectedBarlineXs.Count(x => x < GrandStaffLayout.ScoreX1));
    }

    [Fact]
    public void BuildScore_LowerVisibleMeasureCount_WidensNoteSpacingWithinMeasure()
    {
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
            new(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 2, Staff.Treble),
        ];
        var score = ScoreWithNotes(notes);

        var defaultScene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);
        var narrowedScene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 2);

        double defaultDistance = Math.Abs(defaultScene.Notes[1].X - defaultScene.Notes[0].X);
        double narrowedDistance = Math.Abs(narrowedScene.Notes[1].X - narrowedScene.Notes[0].X);
        Assert.True(narrowedDistance > defaultDistance);
    }

    [Fact]
    public void BuildScore_CursorAtWindowBoundary_BelongsOnlyToIncomingWindow()
    {
        var score = CreateScore(measureCount: 12);
        double boundaryBeats = GrandStaffLayout.DefaultVisibleMeasureCount * score.TimeSignature.Numerator;

        var outgoingScene = GrandStaffSceneBuilder.BuildScore(
            score,
            firstVisibleMeasure: 0,
            cursorBeats: boundaryBeats);
        var incomingScene = GrandStaffSceneBuilder.BuildScore(
            score,
            firstVisibleMeasure: GrandStaffLayout.DefaultVisibleMeasureCount,
            cursorBeats: boundaryBeats);

        Assert.DoesNotContain(outgoingScene.Lines, line => line.Kind == GrandStaffLineKind.Cursor);
        var incomingCursor = Assert.Single(
            incomingScene.Lines,
            line => line.Kind == GrandStaffLineKind.Cursor);
        Assert.Equal(GrandStaffLayout.ScoreX0, incomingCursor.X0, 6);
    }

    [Fact]
    public void BuildScore_VisibleVerdict_ReturnsVerdictOnSourceNote()
    {
        var sourceNote = new ScoreNote(
            new Pitch(NoteLetter.C, 0, 4),
            new NoteValue(4),
            0,
            0,
            Staff.Treble);
        var score = SingleNoteScore(sourceNote);

        var scene = GrandStaffSceneBuilder.BuildScore(
            score,
            firstVisibleMeasure: 0,
            verdicts: new Dictionary<ScoreNote, Verdict> { [sourceNote] = Verdict.Correct });

        Assert.Equal(Verdict.Correct, Assert.Single(scene.Notes).Verdict);
    }

    [Fact]
    public void BuildScore_ReviewMarks_CarryTheMarkOnTheSourceNoteWithoutTouchingItsVerdict()
    {
        var sourceNote = new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble);
        var score = SingleNoteScore(sourceNote);

        var scene = GrandStaffSceneBuilder.BuildScore(
            score,
            firstVisibleMeasure: 0,
            verdicts: new Dictionary<ScoreNote, Verdict> { [sourceNote] = Verdict.Late },
            reviewMarks: new Dictionary<ScoreNote, ReviewMark> { [sourceNote] = ReviewMark.Timing });

        var note = Assert.Single(scene.Notes);
        Assert.Equal(ReviewMark.Timing, note.ReviewMark);
        Assert.Equal(Verdict.Late, note.Verdict);
    }

    [Fact]
    public void BuildScore_WithoutReviewMarks_NotesCarryNoMarkAndNoGroup()
    {
        var sourceNote = new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble);

        var scene = GrandStaffSceneBuilder.BuildScore(SingleNoteScore(sourceNote), firstVisibleMeasure: 0);

        var note = Assert.Single(scene.Notes);
        Assert.Null(note.ReviewMark);
        Assert.Null(note.ReviewMarkGroup);
    }

    [Fact]
    public void BuildScore_ReviewMarks_ANoteWithoutAMarkStaysUnmarked()
    {
        var marked = new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble);
        var unmarked = new ScoreNote(new Pitch(NoteLetter.D, 0, 4), new NoteValue(4), 0, 1, Staff.Treble);

        var scene = GrandStaffSceneBuilder.BuildScore(
            ScoreWithNotes([marked, unmarked]),
            firstVisibleMeasure: 0,
            reviewMarks: new Dictionary<ScoreNote, ReviewMark> { [marked] = ReviewMark.Pitch });

        Assert.Equal(ReviewMark.Pitch, scene.Notes[0].ReviewMark);
        Assert.Null(scene.Notes[1].ReviewMark);
        Assert.Null(scene.Notes[1].ReviewMarkGroup);
    }

    [Fact]
    public void BuildScore_ReviewMarks_ChordMembersOnOneStaffShareOneGroupAndOtherOnsetsDoNot()
    {
        var chord = new[]
        {
            new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
            new ScoreNote(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
            new ScoreNote(new Pitch(NoteLetter.G, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
        };
        var next = new ScoreNote(new Pitch(NoteLetter.D, 0, 4), new NoteValue(4), 0, 1, Staff.Treble);
        var marks = chord.Append(next).ToDictionary(note => note, _ => ReviewMark.Missed);

        var scene = GrandStaffSceneBuilder.BuildScore(
            ScoreWithNotes([.. chord, next]),
            firstVisibleMeasure: 0,
            reviewMarks: marks);

        int?[] groups = scene.Notes.Select(note => note.ReviewMarkGroup).ToArray();
        Assert.All(groups, group => Assert.NotNull(group));
        Assert.Single(groups.Take(3).Distinct());
        Assert.NotEqual(groups[0], groups[3]);
    }

    [Fact]
    public void BuildScore_ReviewMarks_AHandsTogetherPromptOnTwoStavesGetsOneGroupPerStaff()
    {
        var treble = new ScoreNote(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 0, Staff.Treble);
        var bass = new ScoreNote(new Pitch(NoteLetter.E, 0, 3), new NoteValue(4), 0, 0, Staff.Bass);

        var scene = GrandStaffSceneBuilder.BuildScore(
            ScoreWithNotes([treble, bass]),
            firstVisibleMeasure: 0,
            reviewMarks: new Dictionary<ScoreNote, ReviewMark>
            {
                [treble] = ReviewMark.Pitch,
                [bass] = ReviewMark.Pitch,
            });

        Assert.Equal(2, scene.Notes.Select(note => note.ReviewMarkGroup).Distinct().Count());
    }

    [Fact]
    public void BuildScore_ReviewMarks_DoNotChangeAnyGeometry()
    {
        var notes = new[]
        {
            new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(8), 0, 0, Staff.Treble, BeamState: BeamState.Begin),
            new ScoreNote(new Pitch(NoteLetter.D, 0, 4), new NoteValue(8), 0, 0.5, Staff.Treble, BeamState: BeamState.End),
            new ScoreNote(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 1, Staff.Treble),
            new ScoreNote(new Pitch(NoteLetter.G, 0, 4), new NoteValue(4), 0, 1, Staff.Treble),
        };
        var score = ScoreWithNotes(notes);
        var marks = notes.ToDictionary(note => note, _ => ReviewMark.Pitch);

        var plain = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);
        var marked = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, reviewMarks: marks);

        Assert.Equal(plain.Lines, marked.Lines);
        Assert.Equal(plain.Glyphs, marked.Glyphs);
        Assert.Equal(plain.Beams, marked.Beams);
        Assert.Equal(plain.Bands, marked.Bands);
        Assert.Equal(plain.Ties, marked.Ties);
        Assert.Equal(
            plain.Notes,
            marked.Notes.Select(note => note with { ReviewMark = null, ReviewMarkGroup = null }));
    }

    [Fact]
    public void BuildScore_ReviewMarks_ForNotesOutsideTheVisibleWindowAreIgnored()
    {
        var visible = new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble);
        var hidden = new ScoreNote(new Pitch(NoteLetter.D, 0, 4), new NoteValue(4), 1, 0, Staff.Treble);

        var scene = GrandStaffSceneBuilder.BuildScore(
            TwoMeasureScore(visible, hidden),
            firstVisibleMeasure: 0,
            visibleMeasureCount: 1,
            reviewMarks: new Dictionary<ScoreNote, ReviewMark>
            {
                [visible] = ReviewMark.Timing,
                [hidden] = ReviewMark.Pitch,
            });

        Assert.Equal(ReviewMark.Timing, Assert.Single(scene.Notes).ReviewMark);
    }

    [Fact]
    public void BuildScore_ExpectedNote_ReturnsActiveScoreNote()
    {
        var expectedNote = new ScoreNote(
            new Pitch(NoteLetter.C, 0, 4),
            new NoteValue(4),
            0,
            0,
            Staff.Treble);
        var score = SingleNoteScore(expectedNote);

        var scene = GrandStaffSceneBuilder.BuildScore(
            score,
            firstVisibleMeasure: 0,
            expectedNotes: new HashSet<ScoreNote> { expectedNote });

        Assert.True(Assert.Single(scene.Notes).IsActive);
    }

    [Fact]
    public void BuildScore_PerformedInput_OverlaysOnlyHeldNoteAtCursor()
    {
        var score = ScoreWithNotes([]);
        var timeline = new NoteTimeline();
        var heldNote = timeline.Start(new Pitch(NoteLetter.C, 0, 4), TimeSpan.FromSeconds(1));
        var releasedNote = timeline.Start(new Pitch(NoteLetter.D, 0, 4), TimeSpan.FromSeconds(1));
        timeline.Complete(releasedNote, TimeSpan.FromSeconds(1.5));

        var scene = GrandStaffSceneBuilder.BuildScore(
            score,
            firstVisibleMeasure: 0,
            performedNotes: [heldNote, releasedNote],
            performedNoteBeats: 1);

        var indicator = Assert.Single(scene.Notes);
        Assert.DoesNotContain(scene.Lines, line => line.Kind == GrandStaffLineKind.Cursor);
        Assert.Equal("C4", indicator.Label);
        Assert.True(indicator.IsActive);
        Assert.False(indicator.IsFilled);
        var cursorScene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, cursorBeats: 1);
        var cursor = Assert.Single(cursorScene.Lines, line => line.Kind == GrandStaffLineKind.Cursor);
        Assert.Equal(cursor.X0, indicator.X, 6);
        GrandStaffLine[] trebleStaffLines = scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Staff)
            .Take(5)
            .ToArray();
        double renderedStaffSpace = trebleStaffLines[1].Y0 - trebleStaffLines[0].Y0;
        Assert.Equal(trebleStaffLines[0].Y0 - renderedStaffSpace, indicator.Y, 6);
    }

    [Fact]
    public void BuildScore_WrongNoteAtExpectedOnset_UsesTheNoteColumn()
    {
        var score = ScoreWithNotes([QuarterAt(NoteLetter.C, 0, 0, 1)]);
        var wrongNote = new PerformedNote { Pitch = new Pitch(NoteLetter.D, 0, 4), StartTime = TimeSpan.Zero };

        var scene = GrandStaffSceneBuilder.BuildScore(
            score, firstVisibleMeasure: 0, cursorBeats: 1, performedNotes: [wrongNote]);

        var cursor = Assert.Single(scene.Lines, line => line.Kind == GrandStaffLineKind.Cursor);
        Assert.Equal(scene.Notes[0].X, scene.Notes[1].X, 6);
        Assert.True(scene.Notes[1].X > cursor.X0);
    }

    [Fact]
    public void BuildScore_HeldNoteUnderOwnStaff_LabelClearsTheNote()
    {
        var score = ScoreWithNotes([]);
        var timeline = new NoteTimeline();
        var heldNote = timeline.Start(new Pitch(NoteLetter.C, 0, 4), TimeSpan.FromSeconds(1));

        var scene = GrandStaffSceneBuilder.BuildScore(
            score,
            firstVisibleMeasure: 0,
            performedNotes: [heldNote],
            performedNoteBeats: 1);

        var indicator = Assert.Single(scene.Notes);
        Assert.NotNull(indicator.LabelY);
        Assert.True(indicator.LabelY < indicator.Y);
    }

    /// <summary>
    /// The left hand plays the right hand's lowest key at the top of its octave, so the marker follows the written note nearest
    /// in time, and it stands on that note even where a keyboard spells the key differently (E♭3 arrives as D♯3).
    /// </summary>
    [Theory]
    [InlineData("A natural minor", NoteLetter.A, 0, 3, 0, Staff.Treble)]
    [InlineData("A natural minor", NoteLetter.A, 0, 3, 7, Staff.Bass)]
    [InlineData("A natural minor", NoteLetter.A, 0, 3, 14, Staff.Treble)]
    [InlineData("E♭ major", NoteLetter.D, 1, 3, 0, Staff.Bass)]
    [InlineData("E♭ major", NoteLetter.D, 1, 4, 7, Staff.Bass)]
    public void BuildScore_HeldKeyOfAScaleForBothHands_StandsOnTheWrittenNoteItPlays(
        string scaleName, NoteLetter letter, int alter, int octave, int beat, Staff expectedStaff)
    {
        Score score = ScaleExerciseComposer.Compose(
            ScaleCatalog.Scales.Single(scale => scale.Name == scaleName), ScaleHands.Together, tempoQuarterNotesPerMinute: 60);
        var heldNote = new PerformedNote { Pitch = new Pitch(letter, alter, octave), StartTime = TimeSpan.Zero };

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(
            score, firstVisibleMeasure: 0, performedNotes: [heldNote], performedNoteBeats: beat + 0.35);

        GrandStaffNote marker = Assert.Single(scene.Notes, note => note.Address is null);
        ScoreMeasure measure = score.Measures[beat / 4];
        int noteIndex = measure.Notes.ToList().FindIndex(note => note.BeatOffset == beat % 4 && note.Staff == expectedStaff);
        GrandStaffNote written = Assert.Single(scene.Notes, note => note.Address == new ScoreNoteAddress(beat / 4, noteIndex));
        Assert.Equal(written.Y, marker.Y, 6);
    }

    /// <summary>
    /// One octave apart over two octaves, the left hand's top octave of C major (C4 up to C5 and back) is written an octave
    /// lower under an 8va line, and a held key stands there too, not an octave higher in the treble staff.
    /// </summary>
    [Theory]
    [InlineData(4, 7)]
    [InlineData(5, 14)]
    public void BuildScore_HeldKeyUnderTheLeftHandsOctaveLine_StandsOnTheWrittenNote(int octave, int beat)
    {
        Score score = ScaleExerciseComposer.Compose(
            ScaleCatalog.Scales.Single(scale => scale.Name == "C major"),
            ScaleHands.Together,
            tempoQuarterNotesPerMinute: 60,
            octaves: 2);
        var heldNote = new PerformedNote { Pitch = new Pitch(NoteLetter.C, 0, octave), StartTime = TimeSpan.Zero };

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(
            score, firstVisibleMeasure: 0, performedNotes: [heldNote], performedNoteBeats: beat + 0.35);

        GrandStaffNote marker = Assert.Single(scene.Notes, note => note.Address is null);
        ScoreMeasure measure = score.Measures[beat / 4];
        int noteIndex = measure.Notes.ToList().FindIndex(note => note.BeatOffset == beat % 4 && note.Staff == Staff.Bass);
        Assert.Equal(1, measure.Notes[noteIndex].SoundingOctavesAboveNotated);
        GrandStaffNote written = Assert.Single(scene.Notes, note => note.Address == new ScoreNoteAddress(beat / 4, noteIndex));
        Assert.Equal(written.Y, marker.Y, 6);
    }

    /// <summary>
    /// Under its 8va line the left hand of an E or F♯ scale is written up to E4 or F♯4, two ledger lines over the bass
    /// staff, and the harmonic minor's raised seventh carries its sharp: the line rises half a staff space clear of all of
    /// them instead of running through the heads. Both windows of the eight measures are checked, since the line breaks there.
    /// </summary>
    [Theory]
    [InlineData("E major")]
    [InlineData("F♯ major")]
    [InlineData("F♯ harmonic minor")]
    public void BuildScore_LeftHandsOctaveLine_StaysHalfAStaffSpaceAboveTheNotesUnderIt(string scaleName)
    {
        Score score = ScaleExerciseComposer.Compose(
            ScaleCatalog.Scales.Single(scale => scale.Name == scaleName),
            ScaleHands.Together,
            tempoQuarterNotesPerMinute: 60,
            octaves: 2);

        foreach (int firstVisibleMeasure in new[] { 0, GrandStaffLayout.DefaultVisibleMeasureCount })
        {
            GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure);
            double staffSpace = Math.Abs(StaffLineYsOf(scene, Staff.Bass)[1] - StaffLineYsOf(scene, Staff.Bass)[0]);
            GrandStaffLine[] guide = [.. scene.Lines.Where(line => line.Kind == GrandStaffLineKind.OctaveShift)];
            Assert.NotEmpty(guide);
            double guideStartX = guide.Min(line => Math.Min(line.X0, line.X1));
            double guideEndX = guide.Max(line => Math.Max(line.X0, line.X1));

            var inkTops = scene.Notes
                .Where(note => note.Address is { } address &&
                    score.Measures[address.MeasureIndex].Notes[address.NoteIndex].SoundingOctavesAboveNotated == 1)
                .Select(note => (note.X, Top: note.Y + (GrandStaffLayout.NoteHeadHalfHeightInStaffSpaces * staffSpace)))
                .Concat(scene.Glyphs
                    .Where(glyph => glyph.Kind == GrandStaffGlyphKind.Accidental &&
                        glyph.Y < StaffLineYsOf(scene, Staff.Treble).Min() &&
                        glyph.X >= guideStartX && glyph.X <= guideEndX)
                    .Select(glyph => (glyph.X, Top: glyph.Y + (glyph.Height!.Value / 2))))
                .ToArray();
            Assert.NotEmpty(inkTops);
            Assert.All(inkTops, ink =>
            {
                double guideY = guide
                    .Where(line => Math.Min(line.X0, line.X1) <= ink.X && Math.Max(line.X0, line.X1) >= ink.X)
                    .Min(line => line.X1 == line.X0
                        ? Math.Min(line.Y0, line.Y1)
                        : line.Y0 + ((line.Y1 - line.Y0) * (ink.X - line.X0) / (line.X1 - line.X0)));
                Assert.True(
                    guideY - ink.Top >= (0.5 * staffSpace) - 1e-9,
                    $"The 8va line at {guideY} is {(guideY - ink.Top) / staffSpace:F2} staff spaces over the ink at X={ink.X}.");
            });
        }
    }

    [Fact]
    public void BuildScore_PerformedInput_ShowNoteLabelsFalse_HidesHeldNoteLabel()
    {
        var score = ScoreWithNotes([]);
        var timeline = new NoteTimeline();
        var heldNote = timeline.Start(new Pitch(NoteLetter.C, 0, 4), TimeSpan.FromSeconds(1));

        var scene = GrandStaffSceneBuilder.BuildScore(
            score,
            firstVisibleMeasure: 0,
            performedNotes: [heldNote],
            performedNoteBeats: 1,
            showNoteLabels: false);

        Assert.Null(Assert.Single(scene.Notes).LabelY);
    }

    [Fact]
    public void BuildScore_HeldNoteAtWindowBoundary_BelongsOnlyToIncomingWindow()
    {
        var score = CreateScore(measureCount: 12);
        var heldNote = new PerformedNote
        {
            Pitch = new Pitch(NoteLetter.C, 0, 4),
            StartTime = TimeSpan.Zero,
        };
        double boundaryBeats = GrandStaffLayout.DefaultVisibleMeasureCount * score.TimeSignature.Numerator;

        var outgoingScene = GrandStaffSceneBuilder.BuildScore(
            score,
            firstVisibleMeasure: 0,
            performedNotes: [heldNote],
            performedNoteBeats: boundaryBeats);
        var incomingScene = GrandStaffSceneBuilder.BuildScore(
            score,
            firstVisibleMeasure: GrandStaffLayout.DefaultVisibleMeasureCount,
            performedNotes: [heldNote],
            performedNoteBeats: boundaryBeats);

        Assert.Empty(outgoingScene.Notes);
        Assert.True(Assert.Single(incomingScene.Notes).IsActive);
    }

    [Fact]
    public void Build_EmptyTimeline_ReturnsGrandStaffWithoutNotes()
    {
        var scene = GrandStaffSceneBuilder.Build([], TimeSpan.Zero);

        Assert.Empty(scene.Notes);
        Assert.Equal(10, scene.Lines.Count(line => line.Kind == GrandStaffLineKind.Staff));
        Assert.Equal(2, scene.Glyphs.Count(glyph => glyph.Kind == GrandStaffGlyphKind.Clef));
    }

    [Fact]
    public void Build_EmptyTimeline_ReturnsLiveMeasureGridAndCursor()
    {
        var scene = GrandStaffSceneBuilder.Build(
            [],
            TimeSpan.Zero,
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120));

        Assert.Equal(7, scene.Lines.Count(line => line.Kind == GrandStaffLineKind.Barline));
        Assert.Equal(15, scene.Lines.Count(line => line.Kind == GrandStaffLineKind.Beat));
        var cursor = Assert.Single(scene.Lines, line => line.Kind == GrandStaffLineKind.Cursor);
        Assert.Equal(GrandStaffLayout.ScoreX0, cursor.X0, 6);
    }

    [Fact]
    public void Build_EmptyTimeline_AddsStartingAndMeasureBarlinesWithoutAnEndingDoubleBarline()
    {
        var scene = GrandStaffSceneBuilder.Build([], TimeSpan.Zero);

        var staffLine = scene.Lines.First(line => line.Kind == GrandStaffLineKind.Staff);
        var barlines = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Barline).ToArray();
        Assert.Single(barlines, line => line.X0 == staffLine.X0);
        Assert.Single(barlines, line => line.X0 > staffLine.X1 - 0.02 && line.X0 <= staffLine.X1);
    }

    [Fact]
    public void Build_EmptyTimeline_DrawsBraceConnectingBothStaves()
    {
        var scene = GrandStaffSceneBuilder.Build([], TimeSpan.Zero);

        var brace = Assert.Single(scene.Lines, line => line.Kind == GrandStaffLineKind.Brace);
        var staffLines = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).ToArray();
        Assert.Equal(staffLines.Min(line => line.X0), brace.X0);
        Assert.Equal(staffLines.Min(line => line.Y0), Math.Min(brace.Y0, brace.Y1));
        Assert.Equal(staffLines.Max(line => line.Y0), Math.Max(brace.Y0, brace.Y1));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    public void BuildScore_VisibleWindow_UsesDoubleBarlineOnlyAtScoresEnd(
        int firstVisibleMeasure,
        int expectedRightEdgeBarlineCount)
    {
        var score = CreateScore(measureCount: 2);

        var scene = GrandStaffSceneBuilder.BuildScore(
            score,
            firstVisibleMeasure,
            visibleMeasureCount: 1);
        double staffRightEdge = scene.Lines.First(line => line.Kind == GrandStaffLineKind.Staff).X1;

        var endingBarlines = scene.Lines
            .Where(line =>
                (line.Kind is GrandStaffLineKind.Barline or GrandStaffLineKind.FinalBarline) &&
                line.X0 > staffRightEdge - 0.02 &&
                // The last barline is the float sum ScoreX0 + (ScoreX1 - ScoreX0), which can land 4e-8 past the edge.
                line.X0 <= staffRightEdge + 1e-6)
            .ToArray();
        Assert.Equal(expectedRightEdgeBarlineCount, endingBarlines.Length);
        if (expectedRightEdgeBarlineCount == 2)
        {
            Assert.Single(endingBarlines, line => line.Kind == GrandStaffLineKind.FinalBarline);
        }
        else
        {
            Assert.DoesNotContain(endingBarlines, line => line.Kind == GrandStaffLineKind.FinalBarline);
        }
    }

    [Fact]
    public void BuildScore_ShortFinalWindow_PlacesDoubleBarlineAtTheScoresActualEnd()
    {
        var score = CreateScore(measureCount: 2);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        double finalBarlineX = GrandStaffLayout.GetScoreBarlineXs(score, firstVisibleMeasure: 0).Last();
        var barlines = scene.Lines
            .Where(line => line.Kind is GrandStaffLineKind.Barline or GrandStaffLineKind.FinalBarline)
            .ToArray();
        // The thin line is where the last measure ends, as every barline is. The final barline is marked at the same X:
        // canvas.js draws its thick line after the thin one, in staff spaces, outside the measure.
        var thin = Assert.Single(barlines, line => line.Kind == GrandStaffLineKind.Barline && line.X0 > finalBarlineX - 0.02);
        Assert.Equal(finalBarlineX, thin.X0, precision: 6);
        var thick = Assert.Single(barlines, line => line.Kind == GrandStaffLineKind.FinalBarline);
        Assert.Equal(finalBarlineX, thick.X0, precision: 6);
        double staffRightEdge = scene.Lines.First(line => line.Kind == GrandStaffLineKind.Staff).X1;
        Assert.DoesNotContain(barlines, line => line.X0 > staffRightEdge - 0.02);
    }

    [Theory]
    [InlineData(5, 5)]
    [InlineData(1, 1)]
    public void BuildScore_ScoreEndsAtTheEndOfTheRow_MarksTheFinalBarlineAtTheStaffsEnd(
        int measureCount,
        int visibleMeasureCount)
    {
        var score = CreateScore(measureCount);

        var scene = GrandStaffSceneBuilder.BuildScore(
            score,
            firstVisibleMeasure: measureCount - visibleMeasureCount,
            visibleMeasureCount: visibleMeasureCount);

        // canvas.js runs the staff on to the thick line, which it places in staff spaces.
        var finalBarline = Assert.Single(scene.Lines, line => line.Kind == GrandStaffLineKind.FinalBarline);
        Assert.Equal(GrandStaffLayout.ScoreX1, finalBarline.X0, precision: 6);
        GrandStaffLine[] staffLines = [.. scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff)];
        Assert.Equal(10, staffLines.Length);
        Assert.All(staffLines, line => Assert.Equal(GrandStaffLayout.ScoreX1, line.X1, precision: 6));
    }

    [Fact]
    public void BuildScore_RowBeforeTheLastOne_EndsItsStaffAtItsLastBarline()
    {
        var score = CreateScore(measureCount: 10);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.All(
            scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff),
            line => Assert.Equal(GrandStaffLayout.ScoreX1, line.X1, precision: 6));
    }

    [Fact]
    public void Build_LiveGrandStaff_RequestsClefAwareNoteClipping()
    {
        var scene = GrandStaffSceneBuilder.Build([], TimeSpan.Zero);

        Assert.True(scene.ShouldClipNotesAtClefs);
    }

    [Fact]
    public void FitLiveRows_TieCoordinates_TransformsYAndPreservesX()
    {
        var tie = new GrandStaffTie(
            -0.4,
            5,
            0.4,
            5,
            StemDirection.Up,
            IsActive: true,
            TipOffsetInStaffSpaces: 0.7,
            StartInsetInStaffSpaces: 0.2,
            EndInsetInStaffSpaces: 0.2);
        var scene = new GrandStaffScene(
            [new GrandStaffLine(-1, -0.5, 1, 0.5, GrandStaffLineKind.Staff)],
            [],
            [])
        {
            Ties = [tie],
        };

        var fittedScene = GrandStaffSceneBuilder.FitLiveRows([scene])[0];

        var fittedTie = Assert.Single(fittedScene.Ties);
        Assert.Equal(tie.X0, fittedTie.X0);
        Assert.Equal(tie.X1, fittedTie.X1);
        Assert.NotEqual(tie.Y0, fittedTie.Y0);
        double canvasHeight = LiveCanvasHeight(fittedScene);
        Assert.InRange(CanvasPixelY(fittedTie.Y0, canvasHeight), LiveCanvasClearancePixels, canvasHeight);
        Assert.InRange(CanvasPixelY(fittedTie.Y1, canvasHeight), LiveCanvasClearancePixels, canvasHeight);
    }

    [Fact]
    public void FitLiveRows_ReservedCanvasHeight_PreservesPixelSpacing()
    {
        var scene = new GrandStaffScene(
            [
                new GrandStaffLine(-1, 0.1, 1, 0.1, GrandStaffLineKind.Staff),
                new GrandStaffLine(-1, 0.2, 1, 0.2, GrandStaffLineKind.Staff),
            ],
            [],
            []);

        var fittedScene = GrandStaffSceneBuilder.FitLiveRows([scene], fixedStaffHeight: true)[0];

        Assert.Equal(0.1, (fittedScene.Lines[1].Y0 - fittedScene.Lines[0].Y0) / fittedScene.VerticalFitScale, 9);
    }

    [Fact]
    public void Build_ScenesWithoutTieInput_ReturnEmptyTieCollections()
    {
        var liveScene = GrandStaffSceneBuilder.Build([], TimeSpan.Zero);
        var scoreScene = GrandStaffSceneBuilder.BuildScore(CreateScore(measureCount: 1), firstVisibleMeasure: 0);

        Assert.Empty(liveScene.Ties);
        Assert.Empty(scoreScene.Ties);
    }

    [Fact]
    public void Build_EmptyTimeline_PositionsBassClefForFLineAlignment()
    {
        var scene = GrandStaffSceneBuilder.Build([], TimeSpan.Zero);

        var bassClef = Assert.Single(scene.Glyphs, glyph => glyph.Text == "𝄢");
        var bassLines = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).Skip(5).ToArray();
        // canvas.js hangs the sign's outline from the line it names, with a dot on each side of that line.
        Assert.Equal(bassLines[3].Y0, bassClef.Y, 6);
    }

    [Fact]
    public void Build_EmptyTimeline_KeepsNotationGapBetweenStaves()
    {
        var scene = GrandStaffSceneBuilder.Build([], TimeSpan.Zero);

        var staffLines = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).ToArray();
        double renderedStaffSpace = staffLines[1].Y0 - staffLines[0].Y0;
        // Eight staff spaces before the bass fingering lane moved into the gap; one diatonic step (half a staff space)
        // wider on each side since, so a high bass note and a low treble note's name do not meet.
        Assert.Equal(renderedStaffSpace * 9, staffLines[0].Y0 - staffLines[^1].Y0, 6);
    }

    [Fact]
    public void Build_EmptyTimeline_PositionsTrebleClefForGLineAlignment()
    {
        var scene = GrandStaffSceneBuilder.Build([], TimeSpan.Zero);

        var trebleClef = Assert.Single(scene.Glyphs, glyph => glyph.Text == "𝄞");
        var trebleLines = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).Take(5).ToArray();
        // canvas.js curls the sign's outline around the line it names.
        Assert.Equal(trebleLines[1].Y0, trebleClef.Y, 6);
    }

    [Fact]
    public void Build_EmptyTimeline_SizesClefsFromTheirStaffSpaces()
    {
        var scene = GrandStaffSceneBuilder.Build([], TimeSpan.Zero);

        var trebleClef = Assert.Single(scene.Glyphs, glyph => glyph.Text == "𝄞");
        var bassClef = Assert.Single(scene.Glyphs, glyph => glyph.Text == "𝄢");
        double trebleStaffSpace = Math.Abs(scene.Lines[1].Y0 - scene.Lines[0].Y0);
        double bassStaffSpace = Math.Abs(scene.Lines[6].Y0 - scene.Lines[5].Y0);
        Assert.NotNull(trebleClef.Height);
        Assert.NotNull(bassClef.Height);
        Assert.Equal(trebleStaffSpace * 7.44, trebleClef.Height.Value, 6);
        Assert.Equal(bassStaffSpace * 3.344, bassClef.Height.Value, 6);
    }

    [Fact]
    public void Build_MiddleC_ReturnsTrebleNoteAndLedgerLine()
    {
        var note = new PerformedNote
        {
            Pitch = new Pitch(NoteLetter.C, 0, 4),
            StartTime = TimeSpan.FromSeconds(1),
        };

        var scene = GrandStaffSceneBuilder.Build([note], TimeSpan.FromSeconds(2));

        var renderedNote = Assert.Single(scene.Notes);
        GrandStaffLine[] trebleStaffLines = scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Staff)
            .Take(5)
            .ToArray();
        double renderedStaffSpace = trebleStaffLines[1].Y0 - trebleStaffLines[0].Y0;
        Assert.Equal(trebleStaffLines[0].Y0 - renderedStaffSpace, renderedNote.Y, 6);
        var ledgerLine = Assert.Single(scene.Lines, line => line.Kind == GrandStaffLineKind.Ledger);
        Assert.Equal(renderedNote.Y, ledgerLine.Y0, 6);
        Assert.Equal(0.13, ledgerLine.X1 - ledgerLine.X0, 6);
    }

    [Fact]
    public void Build_MiddleC_LabelClearsTheNoteOnItsLedgerLine()
    {
        var note = new PerformedNote
        {
            Pitch = new Pitch(NoteLetter.C, 0, 4),
            StartTime = TimeSpan.FromSeconds(1),
        };

        var scene = GrandStaffSceneBuilder.Build([note], TimeSpan.FromSeconds(2));

        var renderedNote = Assert.Single(scene.Notes);
        Assert.NotNull(renderedNote.LabelY);
        Assert.True(renderedNote.LabelY < renderedNote.Y);
    }

    [Fact]
    public void Build_ShowNoteLabelsFalse_HidesLabel()
    {
        var note = new PerformedNote
        {
            Pitch = new Pitch(NoteLetter.C, 0, 4),
            StartTime = TimeSpan.FromSeconds(1),
        };

        var scene = GrandStaffSceneBuilder.Build(
            [note],
            TimeSpan.FromSeconds(2),
            showNoteLabels: false);

        Assert.Null(Assert.Single(scene.Notes).LabelY);
    }

    [Fact]
    public void Build_MiddleC_AddsBandForTrebleStaff()
    {
        var note = new PerformedNote
        {
            Pitch = new Pitch(NoteLetter.C, 0, 4),
            StartTime = TimeSpan.FromSeconds(1),
        };

        var scene = GrandStaffSceneBuilder.Build([note], TimeSpan.FromSeconds(2));

        Assert.Single(scene.Bands);
    }

    [Fact]
    public void Build_MiddleC_FitsBandWithinView()
    {
        var note = new PerformedNote
        {
            Pitch = new Pitch(NoteLetter.C, 0, 4),
            StartTime = TimeSpan.FromSeconds(1),
        };

        var scene = GrandStaffSceneBuilder.Build([note], TimeSpan.FromSeconds(2));

        var band = Assert.Single(scene.Bands);
        Assert.True(band.Y0 < band.Y1);
        Assert.InRange(band.Y0, -1, 1);
        Assert.InRange(band.Y1, -1, 1);
    }

    [Fact]
    public void Build_AccidentalNote_ReturnsAccidentalBesideNote()
    {
        var note = new PerformedNote
        {
            Pitch = new Pitch(NoteLetter.F, 1, 4),
            StartTime = TimeSpan.FromSeconds(1),
        };

        var scene = GrandStaffSceneBuilder.Build([note], TimeSpan.FromSeconds(2));

        var renderedNote = Assert.Single(scene.Notes);
        var accidental = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Accidental);
        Assert.Equal("♯", accidental.Text);
        Assert.True(accidental.X < renderedNote.X);
        Assert.Equal(renderedNote.Y, accidental.Y);
    }

    [Fact]
    public void Build_ActiveNote_ReturnsGrowingActiveMarker()
    {
        var note = new PerformedNote
        {
            Pitch = new Pitch(NoteLetter.C, 0, 4),
            StartTime = TimeSpan.FromSeconds(1),
        };

        var scene = GrandStaffSceneBuilder.Build([note], TimeSpan.FromSeconds(2));

        var marker = Assert.Single(scene.Notes);
        Assert.True(marker.IsActive);
        Assert.Equal("C4", marker.Label);
        Assert.Equal(1, marker.DurationSeconds);
        Assert.False(marker.HasStem);
        Assert.Equal(0, marker.FlagCount);
        Assert.NotNull(marker.DurationEndX);
        Assert.True(marker.DurationEndX > marker.X);
    }

    [Fact]
    public void Build_ReleasedNoteCrossingBarline_ReturnsCompletedHeadsAndFullTie()
    {
        var signature = new TimeSignature(4, new NoteValue(4));
        var tempo = new Tempo(120);
        var timeline = new NoteTimeline();
        var note = timeline.Start(
            new Pitch(NoteLetter.E, 0, 4),
            MusicalTime.BeatsToDuration(3, tempo));
        TimeSpan releaseTime = MusicalTime.BeatsToDuration(5, tempo);
        timeline.Complete(note, releaseTime);

        var scene = GrandStaffSceneBuilder.Build([note], releaseTime, signature, tempo);

        Assert.Equal(2, scene.Notes.Count);
        Assert.All(scene.Notes, renderedNote => Assert.False(renderedNote.IsActive));
        double barlineX = GrandStaffLayout.MapAbsoluteBeatToScoreX(4, signature, firstVisibleMeasure: 0);
        Assert.True(scene.Notes[0].X < barlineX);
        Assert.True(scene.Notes[1].X > barlineX);
        var tie = Assert.Single(scene.Ties);
        Assert.Equal(scene.Notes[0].X, tie.X0);
        Assert.Equal(scene.Notes[1].X, tie.X1);
        Assert.False(tie.IsActive);
    }

    [Fact]
    public void Build_ActiveNoteCrossingBarline_ReturnsClosedEarlierHeadAndActiveTail()
    {
        var signature = new TimeSignature(4, new NoteValue(4));
        var tempo = new Tempo(120);
        var note = new PerformedNote
        {
            Pitch = new Pitch(NoteLetter.E, 0, 4),
            StartTime = MusicalTime.BeatsToDuration(3, tempo),
        };
        TimeSpan currentTime = MusicalTime.BeatsToDuration(5, tempo);

        var scene = GrandStaffSceneBuilder.Build([note], currentTime, signature, tempo);

        Assert.Equal(2, scene.Notes.Count);
        Assert.False(scene.Notes[0].IsActive);
        Assert.True(scene.Notes[0].HasStem);
        Assert.Null(scene.Notes[0].DurationEndX);
        Assert.True(scene.Notes[1].IsActive);
        Assert.NotNull(scene.Notes[1].DurationEndX);
        Assert.True(scene.Notes[1].DurationEndX > scene.Notes[1].X);
        Assert.True(Assert.Single(scene.Ties).IsActive);
    }

    [Fact]
    public void Build_ThreeNoteChordCrossingBarline_DistributesTieDirectionsAwayFromChordCenter()
    {
        var signature = new TimeSignature(4, new NoteValue(4));
        var tempo = new Tempo(120);
        TimeSpan startTime = MusicalTime.BeatsToDuration(3, tempo);
        TimeSpan releaseTime = MusicalTime.BeatsToDuration(5, tempo);
        var timeline = new NoteTimeline();
        PerformedNote[] notes =
        [
            timeline.Start(new Pitch(NoteLetter.E, 0, 4), startTime),
            timeline.Start(new Pitch(NoteLetter.D, 0, 4), startTime),
            timeline.Start(new Pitch(NoteLetter.C, 0, 4), startTime),
        ];
        foreach (var note in notes)
        {
            timeline.Complete(note, releaseTime);
        }

        var scene = GrandStaffSceneBuilder.Build(notes, releaseTime, signature, tempo);

        StemDirection[] directions = scene.Ties
            .OrderByDescending(tie => tie.Y0)
            .Select(tie => tie.CurveDirection)
            .ToArray();
        Assert.Equal(
            [StemDirection.Up, StemDirection.Down, StemDirection.Down],
            directions);
    }

    [Fact]
    public void Build_ActiveContinuationAfterRollover_ReturnsIncomingStubInsideScoreArea()
    {
        var signature = new TimeSignature(4, new NoteValue(4));
        var tempo = new Tempo(120);
        var note = new PerformedNote
        {
            Pitch = new Pitch(NoteLetter.F, 1, 4),
            StartTime = MusicalTime.BeatsToDuration(19, tempo),
        };
        TimeSpan currentTime = MusicalTime.BeatsToDuration(21, tempo);

        var scene = GrandStaffSceneBuilder.Build([note], currentTime, signature, tempo);

        var continuation = Assert.Single(scene.Notes);
        Assert.True(continuation.IsActive);
        Assert.True(continuation.X > GrandStaffLayout.ScoreX0);
        Assert.DoesNotContain(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Accidental);
        var stub = Assert.Single(scene.Ties);
        Assert.Equal(GrandStaffLayout.ScoreX0, stub.X0);
        Assert.Equal(continuation.X, stub.X1);
        Assert.True(stub.X0 >= GrandStaffLayout.ScoreX0);
    }

    [Fact]
    public void Build_ReleasedContinuationAfterRollover_ReturnsCompletedHeadAtSamePosition()
    {
        var signature = new TimeSignature(4, new NoteValue(4));
        var tempo = new Tempo(120);
        var timeline = new NoteTimeline();
        var note = timeline.Start(
            new Pitch(NoteLetter.E, 0, 4),
            MusicalTime.BeatsToDuration(19, tempo));
        TimeSpan releaseTime = MusicalTime.BeatsToDuration(21, tempo);

        var activeScene = GrandStaffSceneBuilder.Build([note], releaseTime, signature, tempo);
        timeline.Complete(note, releaseTime);
        var releasedScene = GrandStaffSceneBuilder.Build([note], releaseTime, signature, tempo);

        var activeContinuation = Assert.Single(activeScene.Notes);
        var releasedContinuation = Assert.Single(releasedScene.Notes);
        Assert.Equal(activeContinuation.X, releasedContinuation.X);
        Assert.False(releasedContinuation.IsActive);
        Assert.Null(releasedContinuation.DurationEndX);
        Assert.False(Assert.Single(releasedScene.Ties).IsActive);
    }

    [Fact]
    public void Build_NoteReleasedExactlyOnBarline_ReturnsOneHeadWithoutTie()
    {
        var signature = new TimeSignature(4, new NoteValue(4));
        var tempo = new Tempo(120);
        var timeline = new NoteTimeline();
        var note = timeline.Start(
            new Pitch(NoteLetter.E, 0, 4),
            MusicalTime.BeatsToDuration(3, tempo));
        TimeSpan releaseTime = MusicalTime.BeatsToDuration(4, tempo);
        timeline.Complete(note, releaseTime);

        var scene = GrandStaffSceneBuilder.Build([note], releaseTime, signature, tempo);

        Assert.Single(scene.Notes);
        Assert.Empty(scene.Ties);
    }

    [Fact]
    public void Build_TiedAccidentalPitch_ReturnsAccidentalOnlyAtAttack()
    {
        var signature = new TimeSignature(4, new NoteValue(4));
        var tempo = new Tempo(120);
        var timeline = new NoteTimeline();
        var note = timeline.Start(
            new Pitch(NoteLetter.F, 1, 4),
            MusicalTime.BeatsToDuration(3, tempo));
        TimeSpan releaseTime = MusicalTime.BeatsToDuration(5, tempo);
        timeline.Complete(note, releaseTime);

        var scene = GrandStaffSceneBuilder.Build([note], releaseTime, signature, tempo);

        Assert.Equal(2, scene.Notes.Count);
        var accidental = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Accidental);
        Assert.True(accidental.X < scene.Notes[0].X);
    }

    [Fact]
    public void Build_ThreeBeatFragment_ReturnsDottedHalfNotation()
    {
        var signature = new TimeSignature(4, new NoteValue(4));
        var tempo = new Tempo(120);
        var timeline = new NoteTimeline();
        var note = timeline.Start(new Pitch(NoteLetter.E, 0, 4), TimeSpan.Zero);
        TimeSpan releaseTime = MusicalTime.BeatsToDuration(3, tempo);
        timeline.Complete(note, releaseTime);

        var renderedNote = Assert.Single(
            GrandStaffSceneBuilder.Build([note], releaseTime, signature, tempo).Notes);

        Assert.True(renderedNote.HasDot);
        Assert.Equal(1, renderedNote.DotOffsetInHalfSpaces);
        Assert.False(renderedNote.IsFilled);
        Assert.True(renderedNote.HasStem);
        Assert.Equal(0, renderedNote.FlagCount);
    }

    [Fact]
    public void Build_ReleasedNote_ReturnsClosedMarkerWithMeasuredDuration()
    {
        var timeline = new NoteTimeline();
        var note = timeline.Start(new Pitch(NoteLetter.E, 0, 4), TimeSpan.FromSeconds(1));
        timeline.Complete(note, TimeSpan.FromSeconds(1.5));

        var scene = GrandStaffSceneBuilder.Build([note], TimeSpan.FromSeconds(2));

        var marker = Assert.Single(scene.Notes);
        Assert.False(marker.IsActive);
        Assert.Equal(0.5, marker.DurationSeconds);
        Assert.Null(marker.DurationEndX);
    }

    [Theory]
    [InlineData(2, false, true, false, 0)]
    [InlineData(1, false, false, true, 0)]
    [InlineData(0.46, true, false, true, 0)]
    [InlineData(0.25, true, false, true, 1)]
    [InlineData(0.125, true, false, true, 2)]
    public void Build_ReleasedRhythmicValueWithinMeasure_ReturnsStandardNotation(
        double durationSeconds,
        bool expectedIsFilled,
        bool expectedIsWhole,
        bool expectedHasStem,
        int expectedFlagCount)
    {
        var timeline = new NoteTimeline();
        var note = timeline.Start(new Pitch(NoteLetter.E, 0, 4), TimeSpan.Zero);
        timeline.Complete(note, TimeSpan.FromSeconds(durationSeconds));

        var scene = GrandStaffSceneBuilder.Build(
            [note],
            TimeSpan.FromSeconds(4),
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120));

        var marker = Assert.Single(scene.Notes);
        Assert.Equal(expectedIsFilled, marker.IsFilled);
        Assert.Equal(expectedIsWhole, marker.IsWhole);
        Assert.Equal(expectedHasStem, marker.HasStem);
        Assert.Equal(expectedFlagCount, marker.FlagCount);
    }

    [Fact]
    public void Build_ReleasedNoteWithEighthBeatUnit_ReturnsQuarterNotation()
    {
        var timeline = new NoteTimeline();
        var note = timeline.Start(new Pitch(NoteLetter.E, 0, 4), TimeSpan.FromSeconds(1));
        timeline.Complete(note, TimeSpan.FromSeconds(3));

        var scene = GrandStaffSceneBuilder.Build(
            [note],
            TimeSpan.FromSeconds(4),
            new TimeSignature(4, new NoteValue(8)),
            new Tempo(60));

        var marker = Assert.Single(scene.Notes);
        Assert.True(marker.IsFilled);
        Assert.True(marker.HasStem);
        Assert.Equal(0, marker.FlagCount);
    }

    [Fact]
    public void Build_LiveNote_ReturnsResizeIndependentNormalizedCoordinates()
    {
        var note = new PerformedNote
        {
            Pitch = new Pitch(NoteLetter.A, 0, 4),
            StartTime = TimeSpan.FromSeconds(1),
        };

        var renderedNote = Assert.Single(
            GrandStaffSceneBuilder.Build([note], TimeSpan.FromSeconds(2)).Notes);

        Assert.InRange(renderedNote.X, -1, 1);
        Assert.InRange(renderedNote.Y, -1, 1);
    }

    [Theory]
    [InlineData(Staff.Treble)]
    [InlineData(Staff.Bass)]
    public void BuildScore_QuarterRestWithRestsEnabled_DrawsRestAtItsBeatOnTheStaffMiddleLine(Staff staff)
    {
        // A rest at beat 2 sits where a note at beat 2 would: compare against the same measure with a note there.
        ScoreNote beatOne = ExerciseNote(staff, beatOffset: 1);
        ScoreNote beatThree = ExerciseNote(staff, beatOffset: 3);
        var restScore = new Score(
            "rest",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(60),
            0,
            [new ScoreMeasure([beatOne, beatThree], [new ScoreRest(new NoteValue(4), 0, 2, staff)])]);
        var noteScore = new Score(
            "note",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(60),
            0,
            [new ScoreMeasure([beatOne, ExerciseNote(staff, beatOffset: 2), beatThree], [])]);

        var scene = GrandStaffSceneBuilder.BuildScore(restScore, firstVisibleMeasure: 0, drawRests: true);
        var referenceScene = GrandStaffSceneBuilder.BuildScore(noteScore, firstVisibleMeasure: 0);

        var rest = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Rest);
        GrandStaffNote referenceNoteAtBeatTwo = referenceScene.Notes.Single(note => note.ScoreOnsetBeats == 2);
        IReadOnlyList<float> staffLines = staff == Staff.Treble
            ? GrandStaffLayout.TrebleLineYs
            : GrandStaffLayout.BassLineYs;
        Assert.Equal("𝄽", rest.Text);
        Assert.Equal(referenceNoteAtBeatTwo.X, rest.X, precision: 6);
        Assert.Equal(GrandStaffLayout.SeparateStaffY(staffLines[2], staff), rest.Y, precision: 6);
        Assert.Equal(3.1 * GrandStaffLayout.GetRenderedStaffSpace(staff), rest.Height!.Value, precision: 6);
    }

    [Theory]
    [InlineData(Staff.Treble)]
    [InlineData(Staff.Bass)]
    public void BuildScore_EighthRestWithRestsEnabled_DrawsAnEighthRestAtItsBeatOnTheStaffMiddleLine(Staff staff)
    {
        ScoreNote beatOne = ExerciseNote(staff, beatOffset: 1);
        ScoreNote offBeat = ExerciseNote(staff, beatOffset: 2.5);
        var restScore = new Score(
            "rest",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(60),
            0,
            [new ScoreMeasure([beatOne, offBeat], [new ScoreRest(new NoteValue(8), 0, 2, staff)])]);
        var noteScore = new Score(
            "note",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(60),
            0,
            [new ScoreMeasure([beatOne, ExerciseNote(staff, beatOffset: 2), offBeat], [])]);

        var scene = GrandStaffSceneBuilder.BuildScore(restScore, firstVisibleMeasure: 0, drawRests: true);
        var referenceScene = GrandStaffSceneBuilder.BuildScore(noteScore, firstVisibleMeasure: 0);

        var rest = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Rest);
        GrandStaffNote referenceNoteAtBeatThree = referenceScene.Notes.Single(note => note.ScoreOnsetBeats == 2);
        IReadOnlyList<float> staffLines = staff == Staff.Treble
            ? GrandStaffLayout.TrebleLineYs
            : GrandStaffLayout.BassLineYs;
        Assert.Equal("𝄾", rest.Text);
        Assert.Equal(referenceNoteAtBeatThree.X, rest.X, precision: 6);
        Assert.Equal(GrandStaffLayout.SeparateStaffY(staffLines[2], staff), rest.Y, precision: 6);
        Assert.Equal(1.98 * GrandStaffLayout.GetRenderedStaffSpace(staff), rest.Height!.Value, precision: 6);
    }

    [Theory]
    [InlineData(1, "𝄻")]
    [InlineData(2, "𝄼")]
    [InlineData(4, "𝄽")]
    [InlineData(8, "𝄾")]
    [InlineData(16, "𝄿")]
    [InlineData(32, "𝅀")]
    [InlineData(64, "𝅁")]
    public void BuildScore_ImportedRestValues_DrawCorrectRestGlyph(int denominator, string symbol)
    {
        var score = new Score(
            "rest",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(60),
            0,
            [new ScoreMeasure([], [new ScoreRest(new NoteValue(denominator), 0, 0, Staff.Treble)])]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, drawRests: true);

        Assert.Equal(symbol, Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Rest).Text);
    }

    [Fact]
    public void BuildScore_DottedTupletRest_RendersItsWrittenValueAndDots()
    {
        var score = new Score("rest", new TimeSignature(4, new NoteValue(4)), new Tempo(60), 0,
            [new ScoreMeasure([], [new ScoreRest(new NoteValue(16, dots: 1, tupletActualNotes: 3, tupletNormalNotes: 2), 0, 1, Staff.Bass)])]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, drawRests: true);

        var rest = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Rest);
        Assert.Equal("𝄿", rest.Text);
        Assert.Equal(1, rest.Dots);
    }

    [Fact]
    public void BuildScore_SixteenthRestBetweenBeamedNotes_LeavesRoomBesideTheNoteheads()
    {
        var score = new Score("rest", new TimeSignature(4, new NoteValue(4)), new Tempo(60), 0,
        [new ScoreMeasure(
        [
            new ScoreNote(new Pitch(NoteLetter.E, 0, 4), new NoteValue(8, dots: 1), 0, 0, Staff.Treble, BeamState: BeamState.Begin),
            new ScoreNote(new Pitch(NoteLetter.E, 0, 4), new NoteValue(16), 0, 0.75, Staff.Treble, BeamState: BeamState.End),
            new ScoreNote(new Pitch(NoteLetter.E, 0, 4), new NoteValue(8), 0, 1.25, Staff.Treble, BeamState: BeamState.Begin),
            new ScoreNote(new Pitch(NoteLetter.E, 0, 4), new NoteValue(16), 0, 1.75, Staff.Treble, BeamState: BeamState.End),
        ], [new ScoreRest(new NoteValue(16), 0, 1, Staff.Treble)])]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, drawRests: true);

        var rest = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Rest);
        var before = Assert.Single(scene.Notes, note => note.ScoreOnsetBeats == 0.75);
        var after = Assert.Single(scene.Notes, note => note.ScoreOnsetBeats == 1.25);
        Assert.True(rest.X - before.X >= 0.02, "The rest overlaps the preceding note's stem or beam.");
        Assert.True(after.X - rest.X >= 0.02, "The rest overlaps the following note.");
    }

    [Fact]
    public void BuildScore_WholeMeasureRestInThreeFour_DrawsAnUndottedWholeRestCenteredInMeasure()
    {
        var score = new Score("rest", new TimeSignature(3, new NoteValue(4)), new Tempo(60), 0,
            [new ScoreMeasure([], [new ScoreRest(new NoteValue(2, dots: 1), 0, 0, Staff.Treble, IsMeasureRest: true)])]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 1, drawRests: true);

        var rest = Assert.Single(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Rest);
        Assert.Equal("𝄻", rest.Text);
        Assert.Equal(0, rest.Dots);
        double measureCentreX = (GrandStaffLayout.ScoreX0 + GrandStaffLayout.ScoreX1) / 2.0;
        Assert.InRange(rest.X, measureCentreX - 0.02, measureCentreX + 0.02);
    }

    private static ScoreNote TiedNote(Pitch pitch, int measureIndex, double beatOffset, bool tiesToNext, NoteValue? value = null) =>
        new(pitch, value ?? new NoteValue(4), measureIndex, beatOffset, Staff.Treble, TiesToNext: tiesToNext);

    private static Score TwoMeasureScore(params ScoreNote[] notes) =>
        new(
            "tie",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(60),
            0,
            [
                new ScoreMeasure(notes.Where(note => note.MeasureIndex == 0).ToArray(), []),
                new ScoreMeasure(notes.Where(note => note.MeasureIndex == 1).ToArray(), []),
            ]);

    [Theory]
    [InlineData(NoteLetter.E, 4, StemDirection.Down)] // E4 sits below the middle line: stem up, so the tie curves below
    [InlineData(NoteLetter.B, 4, StemDirection.Up)] // B4 is on the middle line: stem down, so the tie curves above
    public void BuildScore_TiedNotesWithTiesEnabled_DrawsOneTieBetweenTheirNoteheadsOppositeTheStem(
        NoteLetter letter,
        int octave,
        StemDirection expectedCurve)
    {
        var pitch = new Pitch(letter, 0, octave);
        Score score = TwoMeasureScore(TiedNote(pitch, 0, 1, true), TiedNote(pitch, 0, 2, false));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, drawTies: true);

        var tie = Assert.Single(scene.Ties);
        Assert.Equal(scene.Notes[0].X, tie.X0);
        Assert.Equal(scene.Notes[1].X, tie.X1);
        Assert.Equal(scene.Notes[0].Y, tie.Y0);
        Assert.Equal(scene.Notes[1].Y, tie.Y1);
        Assert.Equal(expectedCurve, tie.CurveDirection);
        Assert.False(tie.IsActive);
    }

    [Fact]
    public void BuildScore_TieAcrossTheBarline_ConnectsTheLastNoteOfOneMeasureToTheFirstOfTheNext()
    {
        var pitch = new Pitch(NoteLetter.G, 0, 4);
        Score score = TwoMeasureScore(TiedNote(pitch, 0, 3, true), TiedNote(pitch, 1, 0, false));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, drawTies: true);

        var tie = Assert.Single(scene.Ties);
        Assert.Equal(scene.Notes[0].X, tie.X0);
        Assert.Equal(scene.Notes[1].X, tie.X1);
        Assert.True(tie.X1 > tie.X0);
    }

    [Fact]
    public void BuildScore_ImportedTieAcrossWindows_ShowsBothHalves()
    {
        string fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "grand-staff-demo.musicxml");
        Score score = new MusicXmlScoreReader().Read(fixture);

        var first = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 1, drawTies: true);
        var second = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 1, visibleMeasureCount: 1, drawTies: true);

        var outgoing = Assert.Single(first.Ties);
        var incoming = Assert.Single(second.Ties);
        Assert.Equal(first.Notes.Single(note => note.Label == "D4").X, outgoing.X0);
        Assert.Equal(GrandStaffLayout.ScoreX1, outgoing.X1);
        Assert.Equal(OpeningBarlineX(second), incoming.X0);
        Assert.Equal(second.Notes.Single(note => note.Label == "D4").X, incoming.X1);
    }

    [Fact]
    public void BuildScore_TiedNotesWithoutTheTiesOption_DrawsNoTie()
    {
        var pitch = new Pitch(NoteLetter.G, 0, 4);
        Score score = TwoMeasureScore(TiedNote(pitch, 0, 1, true), TiedNote(pitch, 0, 2, false));

        Assert.Empty(GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0).Ties);
    }

    [Fact]
    public void BuildScore_TieThatLeavesTheVisibleMeasures_DrawsAHalfTieToTheRightEdgeAndTheNextWindowOneFromTheLeftEdge()
    {
        var pitch = new Pitch(NoteLetter.G, 0, 4);
        Score score = TwoMeasureScore(TiedNote(pitch, 0, 3, true), TiedNote(pitch, 1, 0, false));

        var firstWindow = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 1, drawTies: true);
        var secondWindow = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 1, visibleMeasureCount: 1, drawTies: true);

        var outgoing = Assert.Single(firstWindow.Ties);
        Assert.Equal(firstWindow.Notes[0].X, outgoing.X0);
        Assert.Equal(GrandStaffLayout.ScoreX1, outgoing.X1);
        var incoming = Assert.Single(secondWindow.Ties);
        Assert.Equal(OpeningBarlineX(secondWindow), incoming.X0);
        Assert.Equal(secondWindow.Notes[0].X, incoming.X1);
    }

    [Fact]
    public void BuildScore_TiedChord_CurvesItsOuterTiesAwayFromEachOther()
    {
        // Measure 36 of "I Hope You Die": both notes' stems point up, and G4's tie still curves over the chord.
        Pitch[] chord = [new(NoteLetter.E, 0, 4), new(NoteLetter.G, 0, 4)];
        Score score = TwoMeasureScore(
        [
            .. chord.Select(pitch => TiedNote(pitch, 0, 0, true, new NoteValue(2)) with { IsChordContinuation = pitch != chord[0] }),
            .. chord.Select(pitch => TiedNote(pitch, 0, 2, false) with { IsChordContinuation = pitch != chord[0] }),
        ]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, drawTies: true);

        Assert.Equal(
            [StemDirection.Down, StemDirection.Up],
            scene.Ties.OrderBy(tie => tie.Y0).Select(tie => tie.CurveDirection));
        // The chord's one stem, drawn from its lower head, stands where G4's tie would start.
        Assert.True(scene.Ties.MaxBy(tie => tie.Y0)!.StartInsetInStaffSpaces > 0.5);
    }

    [Fact]
    public void BuildScore_TieOverAHighNote_KeepsTheFingeringLaneOfItsMeasuresClearOfIt()
    {
        var pitch = new Pitch(NoteLetter.G, 0, 5);
        ScoreNote Fingered(int measureIndex, double beatOffset, bool tiesToNext) =>
            TiedNote(pitch, measureIndex, beatOffset, tiesToNext) with { Fingering = new ScoreFingering(3) };
        Score score = TwoMeasureScore(Fingered(0, 3, true), Fingered(1, 0, false));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, drawTies: true);

        var tie = Assert.Single(scene.Ties);
        double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(Staff.Treble);
        // The arc is at most 0.45 staff space high, half of its 2 px is 0.13, and a digit reaches 0.67 below its row.
        double tieTopY = tie.Y0 + ((tie.TipOffsetInStaffSpaces + 0.45 + 0.13) * staffSpace);
        Assert.Equal(StemDirection.Up, tie.CurveDirection);
        Assert.All(scene.Notes, note => Assert.True(note.FingeringY - (0.67 * staffSpace) > tieTopY));
    }

    [Theory]
    [InlineData(NoteLetter.C, 4, Staff.Treble)]
    [InlineData(NoteLetter.E, 4, Staff.Treble)]
    [InlineData(NoteLetter.C, 2, Staff.Bass)]
    public void BuildScore_TieUnderALowNote_KeepsTheNoteNamesClearOfIt(NoteLetter letter, int octave, Staff staff)
    {
        var pitch = new Pitch(letter, 0, octave);
        Score score = TwoMeasureScore(
            TiedNote(pitch, 0, 1, true) with { Staff = staff },
            TiedNote(pitch, 0, 2, false) with { Staff = staff });

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, drawTies: true);

        var tie = Assert.Single(scene.Ties);
        double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(staff);
        double tieBottomY = tie.Y0 - ((tie.TipOffsetInStaffSpaces + 0.45 + 0.13) * staffSpace);
        Assert.Equal(StemDirection.Down, tie.CurveDirection);
        // A name hangs below its row, so its row is its highest point.
        Assert.All(scene.Notes, note => Assert.True(note.LabelY < tieBottomY - (0.25 * staffSpace)));
    }

    // Measured on a real 916 x 240 canvas (440 px per scene-X unit, 7.5 px staff space): a tie beside the heads of a chord
    // stops 0.8 staff space (6 px) short of the notehead centre it arrives at, so a half tie from the opening barline to a
    // note 8.8 px (0.02) right of the barline was about 2.8 px long, and when the note sat on the row's left edge it had no
    // length at all.
    private const double TieEndGapPx = 6.0;

    /// <summary>The barline that opens the row: the nearest one left of its first note.</summary>
    private static double OpeningBarlineX(GrandStaffScene scene) =>
        scene.Lines
            .Where(line => line.Kind == GrandStaffLineKind.Barline && line.X0 < scene.Notes.Min(note => note.X))
            .Max(line => line.X0);

    [Fact]
    public void BuildScore_RowStartingWithATiedContinuation_LeavesRoomForTheArrivingTieToBeSeen()
    {
        var pitch = new Pitch(NoteLetter.G, 0, 4);
        Score score = TwoMeasureScore(TiedNote(pitch, 0, 3, true), TiedNote(pitch, 1, 0, false));

        var secondWindow = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 1, visibleMeasureCount: 1, drawTies: true);

        var incoming = Assert.Single(secondWindow.Ties);
        double visibleLengthPx = ((incoming.X1 - incoming.X0) * PixelsPerSceneX) - TieEndGapPx;
        Assert.True(
            visibleLengthPx >= 10,
            $"The tie arriving at the start of the row is only {visibleLengthPx:F1} px long between the barline and its note.");
    }

    [Fact]
    public void BuildScore_RowStartingWithATiedContinuationButNoTieOption_KeepsItsNotesWhereTheyWere()
    {
        var pitch = new Pitch(NoteLetter.G, 0, 4);
        Score tied = TwoMeasureScore(TiedNote(pitch, 0, 3, true), TiedNote(pitch, 1, 0, false));
        Score untied = TwoMeasureScore(TiedNote(pitch, 0, 3, false), TiedNote(pitch, 1, 0, false));

        var withoutTies = GrandStaffSceneBuilder.BuildScore(tied, firstVisibleMeasure: 1, visibleMeasureCount: 1);
        var reference = GrandStaffSceneBuilder.BuildScore(untied, firstVisibleMeasure: 1, visibleMeasureCount: 1, drawTies: true);

        // With tie drawing disabled, a tie flag alone must not move anything.
        Assert.Equal(reference.Notes[0].X, withoutTies.Notes[0].X);
    }

    [Fact]
    public void BuildScore_RowStartingWithAnUntiedNote_KeepsItsNotesWhereTheyWere()
    {
        var pitch = new Pitch(NoteLetter.G, 0, 4);
        Score score = TwoMeasureScore(TiedNote(pitch, 0, 3, false), TiedNote(pitch, 1, 0, false));

        var withTies = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 1, visibleMeasureCount: 1, drawTies: true);
        var withoutTies = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 1, visibleMeasureCount: 1);

        Assert.Equal(GrandStaffLayout.ScoreX0 + 0.0146, withTies.Notes[0].X, 6);
        Assert.Equal(withoutTies.Notes[0].X, withTies.Notes[0].X);
    }

    [Fact]
    public void BuildScore_RowStartingWithATiedContinuation_LeavesTheCursorOnTheBarline()
    {
        var pitch = new Pitch(NoteLetter.G, 0, 4);
        Score score = TwoMeasureScore(TiedNote(pitch, 0, 3, true), TiedNote(pitch, 1, 0, false));

        var scene = GrandStaffSceneBuilder.BuildScore(
            score, firstVisibleMeasure: 1, cursorBeats: 4, visibleMeasureCount: 1, drawTies: true);

        var cursor = Assert.Single(scene.Lines, line => line.Kind == GrandStaffLineKind.Cursor);
        Assert.Equal(GrandStaffLayout.ScoreX0, cursor.X0, 6);
        Assert.True(scene.Notes[0].X > cursor.X0);
    }

    [Fact]
    public void BuildScore_TieFlagWithNoContinuation_DrawsNothingForItBeyondTheScoresEnd()
    {
        var pitch = new Pitch(NoteLetter.G, 0, 4);
        Score score = TwoMeasureScore(TiedNote(pitch, 1, 3, true));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, drawTies: true);

        Assert.Empty(scene.Ties);
    }

    [Fact]
    public void BuildScore_QuarterRestWithoutTheRestsOption_DrawsNoRestGlyph()
    {
        var score = new Score(
            "rest",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(60),
            0,
            [new ScoreMeasure([ExerciseNote(Staff.Treble, beatOffset: 0)], [new ScoreRest(new NoteValue(4), 0, 1, Staff.Treble)])]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.DoesNotContain(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Rest);
    }

    [Fact]
    public void BuildScore_RestsOutsideTheVisibleWindow_AreNotDrawn()
    {
        var score = new Score(
            "rests",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(60),
            0,
            [
                new ScoreMeasure([], []),
                new ScoreMeasure([], []),
                new ScoreMeasure([], [new ScoreRest(new NoteValue(4), 2, 0, Staff.Treble)]),
            ]);

        var scene = GrandStaffSceneBuilder.BuildScore(
            score,
            firstVisibleMeasure: 0,
            drawRests: true,
            visibleMeasureCount: 2);

        // The quarter rest is in measure 2, outside the 2-measure window.
        Assert.DoesNotContain(scene.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Rest);
    }

    private static ScoreNote ExerciseNote(Staff staff, double beatOffset) =>
        new(new Pitch(NoteLetter.C, 0, staff == Staff.Treble ? 5 : 3), new NoteValue(4), 0, beatOffset, staff);

    private static Score CreateScore(int measureCount) =>
        new(
            "test",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            Enumerable.Range(0, measureCount)
                .Select(_ => new ScoreMeasure([], []))
                .ToArray());

    private static Score SingleNoteScore(
        ScoreNote note,
        int keyFifths = 0,
        TimeSignature? timeSignature = null) =>
        ScoreWithNotes([note], keyFifths, timeSignature);

    private static Score ScoreWithNotes(
        ScoreNote[] notes,
        int keyFifths = 0,
        TimeSignature? timeSignature = null) =>
        new(
            "test",
            timeSignature ?? new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            keyFifths,
            [new ScoreMeasure(notes, [])]);
}
