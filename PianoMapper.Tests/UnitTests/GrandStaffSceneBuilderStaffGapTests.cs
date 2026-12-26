using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Rendering;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

// An 8va line over the bass staff takes room in the gap between the staves, where the bass fingering lane and the treble
// staff's note names already are. A window with one raises its treble staff, and everything drawn on it, by that room.
public sealed partial class GrandStaffSceneBuilderTests
{
    private const double SceneYTolerance = 1e-9;

    [Fact]
    public void BuildStaticScoreParts_OctaveLineOverTheBassStaff_RaisesTheTrebleStaffWithEverythingOnIt()
    {
        Score score = TrebleNotationOverABassOctaveLine();

        GrandStaffStaticScoreParts parts = BuildLiftTestParts(score);
        GrandStaffStaticScoreParts writtenParts = BuildLiftTestParts(WithoutOctaveLines(score));

        double[] writtenStaffLineYs = [.. StaffLineYsOf(writtenParts).OrderDescending()];
        double lift = Unfit(parts, StaffLineYsOf(parts).Max()) - Unfit(writtenParts, writtenStaffLineYs[0]);
        Assert.True(lift > 0, $"The treble staff moved by {lift}.");
        // Every Y of the window as written is either the treble staff's, over the middle of the gap, or the bass staff's. The
        // treble's note names hang so far under its stems that their band ends just below it.
        double gapMiddleY = ((writtenStaffLineYs[4] + writtenStaffLineYs[5]) / 2) -
            (writtenParts.Bands[0].Y1 - writtenParts.Bands[0].Y0);
        void AssertLifted(double y, double writtenY, string what) =>
            Assert.True(
                Math.Abs(Unfit(parts, y) - (Unfit(writtenParts, writtenY) + (writtenY > gapMiddleY ? lift : 0))) <
                    SceneYTolerance,
                $"{what} is at {Unfit(parts, y)}; written at {Unfit(writtenParts, writtenY)}, the lift is {lift}.");
        void AssertAllLifted<T>(
            IReadOnlyList<T> items,
            IReadOnlyList<T> writtenItems,
            string what,
            params Func<T, double?>[] ys)
        {
            Assert.Equal(writtenItems.Count, items.Count);
            for (int index = 0; index < items.Count; index++)
            {
                foreach (Func<T, double?> y in ys)
                {
                    if (y(writtenItems[index]) is { } writtenY)
                    {
                        AssertLifted(y(items[index])!.Value, writtenY, $"{what} {index}");
                    }
                }
            }
        }

        AssertAllLifted(
            [.. parts.Lines.Where(line => line.Kind != GrandStaffLineKind.OctaveShift)],
            writtenParts.Lines,
            "Line",
            line => line.Y0,
            line => line.Y1);
        AssertAllLifted(
            [.. parts.Glyphs.Where(glyph => glyph.Kind != GrandStaffGlyphKind.OctaveShiftNumeral)],
            writtenParts.Glyphs,
            "Glyph",
            glyph => glyph.Y);
        // The bass fingering stays on its lane, which the 8va line raises: compared below.
        AssertAllLifted(
            parts.Notes,
            writtenParts.Notes,
            "Note",
            note => note.Y,
            note => note.StemEndY,
            note => note.LabelY,
            note => note.Fingering?.StartsWith('R') == true ? note.FingeringY : null);
        AssertAllLifted(parts.Beams, writtenParts.Beams, "Beam", beam => beam.Y0, beam => beam.Y1);
        AssertAllLifted(parts.Bands, writtenParts.Bands, "Band", band => band.Y0, band => band.Y1);
        AssertAllLifted(parts.Slurs, writtenParts.Slurs, "Slur", slur => slur.Y0, slur => slur.Y1);
        AssertAllLifted(parts.Ties, writtenParts.Ties, "Tie", tie => tie.Y0, tie => tie.Y1);
        AssertAllLifted(parts.LengthBars, writtenParts.LengthBars, "Length bar", bar => bar.Y);
        AssertLifted(
            parts.TrebleAnnotationLabelY!.Value,
            writtenParts.TrebleAnnotationLabelY!.Value,
            "The treble name row");
        AssertLifted(parts.BassAnnotationLabelY!.Value, writtenParts.BassAnnotationLabelY!.Value, "The bass name row");
        Assert.NotEmpty(parts.Beams);
        Assert.NotEmpty(parts.Slurs);
        Assert.NotEmpty(parts.Ties);
        Assert.Contains(parts.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.Rest);
        Assert.Contains(parts.Glyphs, glyph => glyph.Kind == GrandStaffGlyphKind.KeySignature);

        double NameRowOverBassFingering(GrandStaffStaticScoreParts window) =>
            Unfit(window, window.TrebleAnnotationLabelY!.Value) -
            window.Notes
                .Where(note => note.Fingering?.StartsWith('L') == true)
                .Max(note => Unfit(window, note.FingeringY!.Value));
        Assert.True(
            NameRowOverBassFingering(parts) >= NameRowOverBassFingering(writtenParts) - SceneYTolerance,
            $"The treble names stand {NameRowOverBassFingering(parts)} over the bass fingering, " +
            $"{NameRowOverBassFingering(writtenParts)} without the 8va line.");
    }

    [Fact]
    public void BuildScoreOverlay_OverARaisedTrebleStaff_DrawsTheCursorHeldKeyAndPlayedBarOnTheStaves()
    {
        Score score = TrebleNotationOverABassOctaveLine();
        // B4 is not written: it stands on the treble staff's middle line. G2 stands on the bass staff's bottom line.
        PerformedNote[] heldNotes =
        [
            new() { Pitch = new Pitch(NoteLetter.B, 0, 4), StartTime = TimeSpan.Zero },
            new() { Pitch = new Pitch(NoteLetter.G, 0, 2), StartTime = TimeSpan.Zero },
        ];
        ScoreNote gradedNote = score.Measures[1].Notes.Single(note => note.Fermata is not null);
        var wrongKey = new PlayedBarSpan(
            new Pitch(NoteLetter.B, 0, 4), 1, 2, 3, HasStart: true, HasEnd: true, IsHeld: false, gradedNote);

        foreach (Score window in new[] { score, WithoutOctaveLines(score) })
        {
            GrandStaffStaticScoreParts parts = BuildLiftTestParts(window);
            GrandStaffScoreOverlay overlay = GrandStaffSceneBuilder.BuildScoreOverlay(
                parts,
                window,
                firstVisibleMeasure: 0,
                cursorBeats: 0.5,
                performedNotes: heldNotes,
                playedBarSpans: [wrongKey]);

            double[] staffLineYs = [.. StaffLineYsOf(parts).OrderDescending()];
            GrandStaffLine cursor = overlay.Cursor!;
            Assert.Equal(staffLineYs[0], cursor.Y1, 9);
            Assert.Equal(staffLineYs[^1], cursor.Y0, 9);
            Assert.Equal(staffLineYs[2], overlay.Notes.Single(note => note.Label == "B4").Y, 9);
            Assert.Equal(staffLineYs[^1], overlay.Notes.Single(note => note.Label == "G2").Y, 9);
            Assert.Equal(staffLineYs[2], Assert.Single(overlay.PlayedBars).Y, 9);
        }
    }

    /// <summary>
    /// Over the left hand's 8va line its fingering and the right hand's note names share the gap between the staves. The
    /// gap grows enough for the names to stand as clear of the fingering of every measure, in pixels of the smallest score
    /// canvas, as over the same notes written without the line, in both windows of a scale whose top octave the left hand
    /// plays under it. canvas.js shrinks a name that its fingering would reach, so no more names shrink than there.
    /// </summary>
    [Theory]
    [InlineData("C major")]
    [InlineData("E major")]
    [InlineData("F♯ major")]
    [InlineData("F♯ harmonic minor")]
    public void BuildScore_LeftHandsOctaveLine_LeavesTheTrebleNoteNamesAsClearOfTheBassFingeringAsWithoutIt(string scaleName)
    {
        Score score = ScaleExerciseComposer.Compose(
            ScaleCatalog.Scales.Single(scale => scale.Name == scaleName),
            ScaleHands.Together,
            tempoQuarterNotesPerMinute: 60,
            octaves: 2);
        Score written = WithoutOctaveLines(score);
        // The pixels between the treble note names' row and the bass fingering, in each measure that has some.
        Dictionary<int, double> NameRowOverBassFingeringPixels(Score window, int firstVisibleMeasure)
        {
            GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(window, firstVisibleMeasure);
            ScoreNote NoteOf(GrandStaffNote note) =>
                window.Measures[note.Address!.Value.MeasureIndex].Notes[note.Address.Value.NoteIndex];
            double nameRowY = scene.Notes
                .Where(note => NoteOf(note).Staff == Staff.Treble)
                .Min(note => note.LabelY!.Value);
            return scene.Notes
                .Where(note => NoteOf(note).Staff == Staff.Bass && note.FingeringY is not null)
                .GroupBy(note => NoteOf(note).MeasureIndex)
                .ToDictionary(
                    measure => measure.Key,
                    // canvas.js makes the canvas of a window that is scaled to fit as much taller.
                    measure => (nameRowY - measure.Max(note => note.FingeringY!.Value)) /
                        (SceneUnitsPerPixel * scene.VerticalFitScale));
        }

        foreach (int firstVisibleMeasure in new[] { 0, GrandStaffLayout.DefaultVisibleMeasureCount })
        {
            Assert.Contains(
                GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure).Lines,
                line => line.Kind == GrandStaffLineKind.OctaveShift);
            Dictionary<int, double> pixels = NameRowOverBassFingeringPixels(score, firstVisibleMeasure);
            Dictionary<int, double> writtenPixels = NameRowOverBassFingeringPixels(written, firstVisibleMeasure);
            Assert.Equal(writtenPixels.Keys.Order(), pixels.Keys.Order());
            Assert.All(pixels, measure => Assert.True(
                measure.Value >= writtenPixels[measure.Key] - 1e-6,
                $"Over measure {measure.Key} the treble note names stand {measure.Value:F1} px over the bass fingering, " +
                $"{writtenPixels[measure.Key]:F1} px without the 8va line."));
        }
    }

    /// <summary>
    /// A left hand that climbs to E4 or F4 lifts its fingering lane over the ledger lines, up under the right hand's note
    /// names. On the smallest score canvas the two rows of text kept 2 px apart and read as one stack. The gap now grows
    /// until the fingering keeps as much air from the names as one row of names keeps from the next.
    /// </summary>
    [Theory]
    [InlineData(ScaleHands.Together, 1)]
    [InlineData(ScaleHands.Together, 2)]
    [InlineData(ScaleHands.Convergent, 1)]
    [InlineData(ScaleHands.Convergent, 2)]
    [InlineData(ScaleHands.Divergent, 1)]
    [InlineData(ScaleHands.Divergent, 2)]
    public void BuildScore_BothHandsReachingF4_KeepTheLeftHandsFingeringClearOfTheRightHandsNoteNames(
        ScaleHands hands,
        int octaves)
    {
        Score score = ScaleExerciseComposer.Compose(
            ScaleCatalog.Scales.Single(scale => scale.Name == "F major"),
            hands,
            tempoQuarterNotesPerMinute: 60,
            octaves);

        for (int firstVisibleMeasure = 0;
             firstVisibleMeasure < score.Measures.Count;
             firstVisibleMeasure += GrandStaffLayout.DefaultVisibleMeasureCount)
        {
            AssertNameRowAirOverLeftHandFingering(GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure));
        }
    }

    /// <summary>
    /// The same gap holds an imported score's left hand: a low bass note keeps the rest of its measure on the bass staff,
    /// so an arpeggio up to F4 raises the fingering lane just as a scale does.
    /// </summary>
    [Fact]
    public void BuildScore_LeftHandArpeggioUpToF4_KeepsItsFingeringClearOfTheTrebleNoteNames()
    {
        ScoreNote[] notes =
        [
            FingeredNote(new Pitch(NoteLetter.C, 0, 5), Staff.Treble, beatOffset: 0, finger: 1),
            FingeredNote(new Pitch(NoteLetter.D, 0, 5), Staff.Treble, beatOffset: 1, finger: 2),
            FingeredNote(new Pitch(NoteLetter.E, 0, 5), Staff.Treble, beatOffset: 2, finger: 3),
            FingeredNote(new Pitch(NoteLetter.F, 0, 5), Staff.Treble, beatOffset: 3, finger: 4),
            FingeredNote(new Pitch(NoteLetter.F, 0, 2), Staff.Bass, beatOffset: 0, finger: 5),
            FingeredNote(new Pitch(NoteLetter.C, 0, 3), Staff.Bass, beatOffset: 1, finger: 3),
            FingeredNote(new Pitch(NoteLetter.A, 0, 3), Staff.Bass, beatOffset: 2, finger: 2),
            FingeredNote(new Pitch(NoteLetter.F, 0, 4), Staff.Bass, beatOffset: 3, finger: 1),
        ];

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0);

        Assert.True(
            scene.Notes.Single(note => note.Label == "F4").Y < StaffLineYsOf(scene, Staff.Bass).Max() + 0.2,
            "F4 should stay on the bass staff.");
        AssertNameRowAirOverLeftHandFingering(scene);
    }

    /// <summary>The gap stays as it was where there are no names, no fingering, or only one hand to keep apart.</summary>
    [Theory]
    [InlineData(ScaleHands.Together, true, false)]
    [InlineData(ScaleHands.Together, false, true)]
    [InlineData(ScaleHands.Right, true, true)]
    [InlineData(ScaleHands.Left, true, true)]
    public void BuildStaticScoreParts_NoNamesOverLeftHandFingering_LeavesTheTrebleStaffWhereItIs(
        ScaleHands hands,
        bool showNoteLabels,
        bool showFingerings)
    {
        Score score = ScaleExerciseComposer.Compose(
            ScaleCatalog.Scales.Single(scale => scale.Name == "F major"),
            hands,
            tempoQuarterNotesPerMinute: 60);

        GrandStaffStaticScoreParts parts = GrandStaffSceneBuilder.BuildStaticScoreParts(
            score,
            firstVisibleMeasure: 0,
            showNoteLabels: showNoteLabels,
            showFingerings: showFingerings);

        Assert.Equal(0, parts.TrebleLift);
    }

    // Measured on the 938 x 240 canvas (F major, both hands): a note name's ink ends 12 px under its row, a fingering's
    // starts 5.7 px over its row.
    private const double NoteNameInkPixels = 12;
    private const double FingeringInkOverItsRowPixels = 5.7;

    // In each measure with both, the treble staff's first row of note names stands over the left hand's fingering, on the
    // smallest score canvas, with at least the air between one row of names and the next.
    private static void AssertNameRowAirOverLeftHandFingering(GrandStaffScene scene)
    {
        double gapMiddleY = (StaffLineYsOf(scene, Staff.Treble).Min() + StaffLineYsOf(scene, Staff.Bass).Max()) / 2;
        GrandStaffNote[] trebleNotes = [.. scene.Notes.Where(note => note.Y > gapMiddleY && note.LabelY is not null)];
        double nameRowY = trebleNotes.Max(note => note.LabelY!.Value);
        HashSet<int> measuresWithNames = [.. trebleNotes.Select(note => note.Address!.Value.MeasureIndex)];
        double rowAirPixels = (GrandStaffLayout.LabelRowSeparation / SceneUnitsPerPixel) - NoteNameInkPixels;
        var lanes = scene.Notes
            .Where(note => note.Y < gapMiddleY && note.FingeringY is not null)
            .GroupBy(note => note.Address!.Value.MeasureIndex)
            .Where(measure => measuresWithNames.Contains(measure.Key))
            .ToArray();

        Assert.NotEmpty(lanes);
        Assert.All(lanes, measure =>
        {
            double airPixels = ((nameRowY - measure.Max(note => note.FingeringY!.Value)) / SceneUnitsPerPixel)
                - NoteNameInkPixels - FingeringInkOverItsRowPixels;
            Assert.True(
                airPixels >= rowAirPixels - 1e-6,
                $"Over measure {measure.Key} the treble note names stand {airPixels:F1} px over the left hand's " +
                $"fingering, less than the {rowAirPixels:F1} px between two rows of names.");
        });
    }

    private static GrandStaffStaticScoreParts BuildLiftTestParts(Score score) =>
        GrandStaffSceneBuilder.BuildStaticScoreParts(
            score,
            firstVisibleMeasure: 0,
            drawRests: true,
            drawTies: true,
            showLengthBars: true);

    private static double[] StaffLineYsOf(GrandStaffStaticScoreParts parts) =>
        [.. parts.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).Select(line => line.Y0)];

    // The window's Y before its fit to the canvas moved or shrank it.
    private static double Unfit(GrandStaffStaticScoreParts parts, double y) =>
        (y - parts.VerticalFit.Offset) / parts.VerticalFit.Scale;

    // The same written notes, sounding where they are written, so nothing needs an 8va line.
    private static Score WithoutOctaveLines(Score score) => score with
    {
        Measures =
        [
            .. score.Measures.Select(measure => measure with
            {
                Notes =
                [
                    .. measure.Notes.Select(note => note with
                    {
                        Pitch = GrandStaffLayout.GetNotatedPitch(note),
                        SoundingOctavesAboveNotated = 0,
                    }),
                ],
            }),
        ],
    };

    // The treble staff carries a key signature, a beamed and slurred pair with a staccato, a printed accidental, a trill,
    // a ledger line, a tie, a rest and a fermata; the left hand plays its first measure under an 8va line, and then rests.
    private static Score TrebleNotationOverABassOctaveLine()
    {
        ScoreNote Treble(
            NoteLetter letter,
            int octave,
            int denominator,
            int measureIndex,
            double beatOffset,
            int finger) =>
            new(
                new Pitch(letter, 0, octave),
                new NoteValue(denominator),
                measureIndex,
                beatOffset,
                Staff.Treble,
                Fingering: new ScoreFingering(finger));
        ScoreNote Bass(NoteLetter letter, int alteration, int octave, double beatOffset, int finger) =>
            new(
                new Pitch(letter, alteration, octave),
                new NoteValue(4),
                0,
                beatOffset,
                Staff.Bass,
                Fingering: new ScoreFingering(finger),
                SoundingOctavesAboveNotated: 1);

        ScoreNote[] firstMeasure =
        [
            Treble(NoteLetter.D, 5, 8, 0, 0, 1) with
            {
                BeamState = BeamState.Begin,
                Articulation = ScoreArticulation.Staccato,
                Slur = new ScoreSlur(IsStart: true, Number: 1),
            },
            Treble(NoteLetter.E, 5, 8, 0, 0.5, 2) with
            {
                BeamState = BeamState.End,
                Slur = new ScoreSlur(IsStart: false, Number: 1),
            },
            Treble(NoteLetter.C, 5, 4, 0, 1, 1) with
            {
                Accidental = ScoreAccidental.Natural,
                Ornament = ScoreOrnament.TrillMark,
            },
            Treble(NoteLetter.A, 5, 2, 0, 2, 4) with { TiesToNext = true },
            Bass(NoteLetter.D, 0, 4, 0, 5),
            Bass(NoteLetter.F, 1, 4, 1, 3),
            Bass(NoteLetter.A, 0, 4, 2, 2),
            Bass(NoteLetter.D, 0, 5, 3, 1),
        ];
        ScoreNote[] secondMeasure =
        [
            Treble(NoteLetter.A, 5, 4, 1, 0, 4),
            Treble(NoteLetter.G, 4, 2, 1, 2, 3) with { Fermata = ScoreFermata.Upright },
        ];
        return new Score(
            "Treble notation over a bass 8va line",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(60),
            KeyFifths: 2,
            [
                new ScoreMeasure(firstMeasure, []),
                new ScoreMeasure(
                    secondMeasure,
                    [
                        new ScoreRest(new NoteValue(4), 1, 1, Staff.Treble),
                        new ScoreRest(new NoteValue(1), 1, 0, Staff.Bass, IsMeasureRest: true),
                    ]),
            ])
        {
            KeepsWrittenStaves = true,
        };
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BuildScore_BassStemsReachingUpToTheTrebleNames_LiftTheTrebleStaffClearOfThem(bool showFingerings)
    {
        // Mozart's theme: the left hand repeats E4 with its stem up, right under the right hand's note names.
        ScoreNote[] notes =
        [
            new(new Pitch(NoteLetter.G, 0, 4), new NoteValue(4), 0, 0, Staff.Treble, StemDirection: ScoreStemDirection.Down),
            new(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 0, Staff.Bass, StemDirection: ScoreStemDirection.Up),
            new(new Pitch(NoteLetter.F, 0, 3), new NoteValue(4), 0, 0, Staff.Bass, StemDirection: ScoreStemDirection.Down),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(
            ScoreWithNotes(notes), firstVisibleMeasure: 0, showFingerings: showFingerings);
        var without = GrandStaffSceneBuilder.BuildScore(
            ScoreWithNotes(notes), firstVisibleMeasure: 0, showNoteLabels: false, showFingerings: showFingerings);

        GrandStaffNote treble = Assert.Single(scene.Notes, note => note.Label == "G4");
        GrandStaffNote bass = Assert.Single(scene.Notes, note => note.Label == "E4");
        double stemTopY = bass.StemEndY ?? (bass.Y + GrandStaffLayout.StemLength);
        Assert.True(treble.LabelY!.Value - GrandStaffLayout.LabelRowSeparation >= stemTopY);
        // Nothing to keep clear of without names, so the staves stay where they are.
        Assert.True(treble.Y > Assert.Single(without.Notes, note => note.Label == "G4").Y);
        Assert.Equal(
            GrandStaffLayout.SeparateStaffY(GrandStaffLayout.TrebleLineYs[0], Staff.Treble),
            without.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).Take(5).Min(line => line.Y0),
            precision: 6);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void BuildScore_ChordFarUnderTheTrebleStaff_KeepsItsNamesReadable(int noteCount)
    {
        // Chopin's left hand reaches up to F#3 on the treble staff: its ledger lines take the room the names need.
        Pitch[] pitches =
        [
            new(NoteLetter.F, 0, 3), new(NoteLetter.A, 0, 3), new(NoteLetter.C, 0, 4), new(NoteLetter.E, 0, 4), new(NoteLetter.G, 0, 4),
        ];
        var score = ScoreWithNotes(
        [
            .. pitches.Take(noteCount).Select(pitch => new ScoreNote(pitch, new NoteValue(4), 0, 0, Staff.Treble)),
        ]);

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, showFingerings: false);

        // Half size is the smallest that canvas.js shrinks a name to (noteLabelMinimumFitScale).
        Assert.All(scene.Notes, note => Assert.True(note.LabelFontScale >= 0.5 - 1e-9, $"{note.Label} is drawn at {note.LabelFontScale}"));
        double bassTopLineY = scene.Lines.Where(line => line.Kind == GrandStaffLineKind.Staff).Skip(5).Max(line => line.Y0);
        Assert.All(scene.Notes, note => Assert.True(note.LabelY > bassTopLineY));
    }

    [Fact]
    public void BuildScore_BassStemsUnderAChordsStackedNames_LiftEveryNameClearOfThem()
    {
        // Mozart's first variation: the left hand's beams run under the right hand's chords.
        ScoreNote[] notes =
        [
            .. new[] { new Pitch(NoteLetter.F, 0, 4), new Pitch(NoteLetter.B, 0, 4), new Pitch(NoteLetter.D, 0, 5) }.Select((pitch, index) =>
                new ScoreNote(pitch, new NoteValue(4), 0, 0, Staff.Treble,
                    IsChordContinuation: index > 0, StemDirection: ScoreStemDirection.Up)),
            new(new Pitch(NoteLetter.F, 0, 3), new NoteValue(4), 0, 0, Staff.Bass, StemDirection: ScoreStemDirection.Up),
        ];

        var scene = GrandStaffSceneBuilder.BuildScore(ScoreWithNotes(notes), firstVisibleMeasure: 0, showFingerings: false);

        GrandStaffNote bass = Assert.Single(scene.Notes, note => note.Label == "F3");
        double stemTopY = bass.StemEndY ?? (bass.Y + GrandStaffLayout.StemLength);
        Assert.All(scene.Notes.Where(note => note != bass), name => Assert.True(
            name.LabelY!.Value - (name.LabelFontScale * GrandStaffLayout.LabelRowSeparation) >= stemTopY - 1e-6,
            $"The stem runs into {name.Label}."));
    }
}
