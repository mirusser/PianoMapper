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
        // Every Y of the window as written is either the treble staff's, over the middle of the gap, or the bass staff's.
        double gapMiddleY = (writtenStaffLineYs[4] + writtenStaffLineYs[5]) / 2;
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
                    measure => (nameRowY - measure.Max(note => note.FingeringY!.Value)) / SceneUnitsPerPixel);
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
}
