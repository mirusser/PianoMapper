using PianoMapper.Music;
using PianoMapper.Rendering;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

// What is printed around the staves rather than at a note: tempo words and marks, chord symbols, dynamics, hairpins and
// pedal marks. Their place across is the onset they were written at, and they keep clear of the notes and the two text rows.
public sealed partial class GrandStaffSceneBuilderTests
{
    private static ScoreMeasure DirectionMeasure(int measureIndex, params ScoreDirection[] directions) => new(
        [
            .. Enumerable.Range(0, 4).SelectMany(beat => new ScoreNote[]
            {
                new(new Pitch(NoteLetter.G, 0, 4), new NoteValue(4), measureIndex, beat, Staff.Treble, Fingering: new ScoreFingering(1)),
                new(new Pitch(NoteLetter.C, 0, 3), new NoteValue(4), measureIndex, beat, Staff.Bass, Fingering: new ScoreFingering(5)),
            }),
        ],
        [],
        Directions: directions);

    private static Score DirectionScore(params ScoreMeasure[] measures) =>
        new("directions", new TimeSignature(4, new NoteValue(4)), new Tempo(60), 0, measures);

    private static ScoreDirection BelowTreble(ScoreDirectionKind kind, double beat, string text = "", int number = 1) =>
        new(kind, beat, Staff.Treble, text, IsBelow: true, number);

    private static double HeadX(GrandStaffScene scene, int measureIndex, double beat) =>
        scene.Notes.First(note => Math.Abs(note.ScoreOnsetBeats!.Value - ((measureIndex * 4) + beat)) < 1e-9).X;

    private static double HalfLane(GrandStaffScene scene) => StaffSpaceOf(scene);

    // The tail of an f reaches this far under the middle of its lane (scene-contract.test.mjs pins its outline).
    private static double DynamicReach(GrandStaffScene scene) => 1.35 * StaffSpaceOf(scene);

    [Fact]
    public void BuildScore_TempoWordsAndMetronome_StandTogetherOverEverythingAtTheirOnset()
    {
        var score = DirectionScore(
            DirectionMeasure(0, new ScoreDirection(ScoreDirectionKind.Words, 0, Staff.Treble, "Grave")),
            DirectionMeasure(
                1,
                new ScoreDirection(ScoreDirectionKind.Words, 2, Staff.Treble, "Allegro"),
                new ScoreDirection(ScoreDirectionKind.Metronome, 2, Staff.Treble, "𝅘𝅥 = 120")));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 2);

        Assert.Equal(["Grave", "Allegro 𝅘𝅥 = 120"], scene.Directions.Select(direction => direction.Text));
        Assert.All(scene.Directions, direction => Assert.Equal(GrandStaffDirectionKind.Text, direction.Kind));
        Assert.Equal(HeadX(scene, 0, 0), scene.Directions[0].X, precision: 6);
        Assert.Equal(HeadX(scene, 1, 2), scene.Directions[1].X, precision: 6);
        double highestFingeringY = scene.Notes.Max(note => note.FingeringY!.Value);
        Assert.All(scene.Directions, direction => Assert.True(direction.Y - HalfLane(scene) > highestFingeringY));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void BuildScore_DynamicsOfEitherStaff_StandBetweenTheStavesClearOfNotesAndText(bool showNoteLabels)
    {
        var score = DirectionScore(DirectionMeasure(
            0,
            BelowTreble(ScoreDirectionKind.Dynamics, 0, "p"),
            new ScoreDirection(ScoreDirectionKind.Dynamics, 2, Staff.Bass, "mf")));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, showNoteLabels: showNoteLabels);

        Assert.Equal(["p", "mf"], scene.Directions.Select(direction => direction.Text));
        Assert.All(scene.Directions, direction => Assert.Equal(GrandStaffDirectionKind.Dynamics, direction.Kind));
        Assert.Equal([HeadX(scene, 0, 0), HeadX(scene, 0, 2)], scene.Directions.Select(direction => direction.X));
        double y = scene.Directions[0].Y;
        Assert.Equal(y, scene.Directions[1].Y);
        double trebleBottomY = StaffLineYsOf(scene, Staff.Treble).Min();
        Assert.True(y + DynamicReach(scene) < trebleBottomY);
        double highestBelow = scene.Notes
            .SelectMany(note => new[] { note.LabelY, note.FingeringY })
            .OfType<double>()
            .Where(rowY => rowY < trebleBottomY)
            .Max();
        Assert.True(y - DynamicReach(scene) >= highestBelow - 1e-9);
    }

    [Fact]
    public void BuildScore_WordsWithoutDynamics_KeepTheirLowerLane()
    {
        GrandStaffScene Build(ScoreDirectionKind kind) => GrandStaffSceneBuilder.BuildScore(
            DirectionScore(DirectionMeasure(0, BelowTreble(kind, 0, "f"))), firstVisibleMeasure: 0);
        double GetRoomOverLane(GrandStaffScene scene) =>
            (StaffLineYsOf(scene, Staff.Treble).Min() - Assert.Single(scene.Directions).Y) / StaffSpaceOf(scene);

        // Half of the 0.6 staff spaces that the letters of a dynamic need more than a line of words does.
        Assert.Equal(
            GetRoomOverLane(Build(ScoreDirectionKind.Words)) + 0.3,
            GetRoomOverLane(Build(ScoreDirectionKind.Dynamics)),
            precision: 6);
    }

    [Fact]
    public void BuildScore_SameDynamicOnBothStavesAtOneOnset_IsDrawnOnce()
    {
        var score = DirectionScore(DirectionMeasure(
            0,
            BelowTreble(ScoreDirectionKind.Dynamics, 0, "f"),
            new ScoreDirection(ScoreDirectionKind.Dynamics, 0, Staff.Bass, "f")));

        Assert.Equal("f", Assert.Single(GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0).Directions).Text);
    }

    [Fact]
    public void BuildScore_WordsUnderTheTrebleStaff_AreExpressionBesideTheDynamics()
    {
        var score = DirectionScore(DirectionMeasure(
            0, BelowTreble(ScoreDirectionKind.Dynamics, 0, "p"), BelowTreble(ScoreDirectionKind.Words, 0, "dolce")));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(
            [(GrandStaffDirectionKind.Dynamics, "p"), (GrandStaffDirectionKind.Expression, "dolce")],
            scene.Directions.Select(direction => (direction.Kind, direction.Text)));
        Assert.Equal(scene.Directions[0].Y, scene.Directions[1].Y);
    }

    [Fact]
    public void BuildScore_HairpinsWithinARow_RunFromTheirStartToTheStopOfTheSameNumber()
    {
        var score = DirectionScore(DirectionMeasure(
            0,
            BelowTreble(ScoreDirectionKind.CrescendoStart, 0),
            BelowTreble(ScoreDirectionKind.WedgeStop, 1),
            BelowTreble(ScoreDirectionKind.DiminuendoStart, 1),
            BelowTreble(ScoreDirectionKind.WedgeStop, 2, number: 2),
            BelowTreble(ScoreDirectionKind.WedgeStop, 3)));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Collection(
            scene.Directions,
            crescendo => Assert.Equal(
                (GrandStaffDirectionKind.Hairpin, HeadX(scene, 0, 0), HeadX(scene, 0, 1), 0.0, 1.0),
                (crescendo.Kind, crescendo.X, crescendo.EndX, crescendo.StartOpening, crescendo.EndOpening)),
            diminuendo => Assert.Equal(
                (GrandStaffDirectionKind.Hairpin, HeadX(scene, 0, 1), HeadX(scene, 0, 3), 1.0, 0.0),
                (diminuendo.Kind, diminuendo.X, diminuendo.EndX, diminuendo.StartOpening, diminuendo.EndOpening)));
    }

    [Fact]
    public void BuildScore_HairpinAcrossPages_ContinuesOnEachOfThem()
    {
        var score = DirectionScore(
            DirectionMeasure(0, BelowTreble(ScoreDirectionKind.CrescendoStart, 2)),
            DirectionMeasure(1),
            DirectionMeasure(2, BelowTreble(ScoreDirectionKind.WedgeStop, 1)),
            DirectionMeasure(3));

        GrandStaffScene[] pages =
        [
            .. Enumerable.Range(0, 4).Select(measure =>
                GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: measure, visibleMeasureCount: 1)),
        ];

        GrandStaffDirection[] parts = [.. pages.Take(3).Select(page => Assert.Single(page.Directions))];
        Assert.Empty(pages[3].Directions);
        Assert.Equal(HeadX(pages[0], 0, 2), parts[0].X);
        Assert.Equal(GrandStaffLayout.ScoreX1, parts[0].EndX!.Value, precision: 2);
        Assert.Equal(GrandStaffLayout.ScoreX0, parts[1].X, precision: 2);
        Assert.Equal(GrandStaffLayout.ScoreX1, parts[1].EndX!.Value, precision: 2);
        Assert.Equal(HeadX(pages[2], 2, 1), parts[2].EndX);
        // Only the true ends are closed and fully open.
        Assert.Equal([0.0, 1.0], [parts[0].StartOpening, parts[2].EndOpening]);
        Assert.All(new[] { parts[0].EndOpening, parts[1].StartOpening, parts[1].EndOpening, parts[2].StartOpening },
            opening => Assert.InRange(opening, 0.2, 0.8));
    }

    [Fact]
    public void BuildScore_HairpinThatClosesAtTheNextPagesFirstBeat_EndsFullyOpenOnItsOwnPage()
    {
        var score = DirectionScore(
            DirectionMeasure(0, BelowTreble(ScoreDirectionKind.CrescendoStart, 2)),
            DirectionMeasure(1, BelowTreble(ScoreDirectionKind.WedgeStop, 0), BelowTreble(ScoreDirectionKind.Dynamics, 0, "f")));

        var first = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 1);
        var second = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 1, visibleMeasureCount: 1);

        Assert.Equal(1, Assert.Single(first.Directions).EndOpening);
        Assert.Equal("f", Assert.Single(second.Directions).Text);
    }

    [Fact]
    public void BuildScore_HairpinWithoutAStop_IsNotGuessed()
    {
        var score = DirectionScore(
            DirectionMeasure(0, BelowTreble(ScoreDirectionKind.CrescendoStart, 0), BelowTreble(ScoreDirectionKind.DiminuendoStart, 2)),
            DirectionMeasure(1, BelowTreble(ScoreDirectionKind.WedgeStop, 0)));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 2);

        // The second hairpin took the stop: the first one's end was never recognized.
        Assert.Equal((1.0, 0.0), (Assert.Single(scene.Directions).StartOpening, scene.Directions[0].EndOpening));
    }

    [Fact]
    public void BuildScore_PedalMarks_StandUnderTheBassNamesAndAHeldPedalIsRecalledOnTheNextPage()
    {
        ScoreDirection Pedal(ScoreDirectionKind kind, double beat) => new(kind, beat, Staff.Bass, IsBelow: true);
        var score = DirectionScore(
            DirectionMeasure(0, Pedal(ScoreDirectionKind.PedalStart, 0), Pedal(ScoreDirectionKind.PedalChange, 2)),
            DirectionMeasure(1, Pedal(ScoreDirectionKind.PedalStop, 3)),
            DirectionMeasure(2));

        GrandStaffScene[] pages =
        [
            .. Enumerable.Range(0, 3).Select(measure =>
                GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: measure, visibleMeasureCount: 1)),
        ];

        Assert.Equal(["𝆮", "𝆯𝆮"], pages[0].Directions.Select(direction => direction.Text));
        Assert.Equal([HeadX(pages[0], 0, 0), HeadX(pages[0], 0, 2)], pages[0].Directions.Select(direction => direction.X));
        Assert.Equal(["(𝆮)", "𝆯"], pages[1].Directions.Select(direction => direction.Text));
        Assert.Empty(pages[2].Directions);
        Assert.All(pages.Take(2), page => Assert.All(page.Directions, direction =>
        {
            Assert.Equal(GrandStaffDirectionKind.Pedal, direction.Kind);
            Assert.True(direction.Y + HalfLane(page) < page.Notes.Min(note => note.LabelY!.Value));
        }));
    }

    [Fact]
    public void BuildScore_RehearsalMarkAndChordSymbol_StandInRowsOfTheirOwn()
    {
        var score = DirectionScore(DirectionMeasure(
            0,
            new ScoreDirection(ScoreDirectionKind.Rehearsal, 0, Staff.Treble, "A"),
            new ScoreDirection(ScoreDirectionKind.Segno, 1, Staff.Treble),
            new ScoreDirection(ScoreDirectionKind.Coda, 2, Staff.Treble),
            new ScoreDirection(ScoreDirectionKind.ChordSymbol, 0, Staff.Treble, "Cmaj7")));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(
            [
                (GrandStaffDirectionKind.BoxedText, "A"),
                (GrandStaffDirectionKind.Text, "𝄋"),
                (GrandStaffDirectionKind.Text, "𝄌"),
                (GrandStaffDirectionKind.Text, "Cmaj7"),
            ],
            scene.Directions.Select(direction => (direction.Kind, direction.Text)).OrderBy(item => item.Text == "Cmaj7"));
        double chordY = scene.Directions.Single(direction => direction.Text == "Cmaj7").Y;
        Assert.All(scene.Directions.Where(direction => direction.Text != "Cmaj7"), direction =>
            Assert.True(direction.Y - HalfLane(scene) >= chordY + HalfLane(scene)));
    }

    // A jump is taken at the end of its measure, so its words end at that barline, wherever in the measure they were written.
    [Theory]
    [InlineData("Fine", 4)]
    [InlineData("Fine", 2)]
    [InlineData("To Coda", 4)]
    [InlineData("D.C. al Fine", 4)]
    [InlineData("D.S.", 3)]
    public void BuildScore_JumpWords_EndAtTheirMeasuresBarline(string words, double beat)
    {
        var score = DirectionScore(
            DirectionMeasure(0, new ScoreDirection(ScoreDirectionKind.Words, beat, Staff.Treble, words)),
            DirectionMeasure(1));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 2);

        GrandStaffDirection direction = Assert.Single(scene.Directions);
        Assert.True(direction.EndsAtX);
        Assert.Equal(GrandStaffLayout.GetScoreBarlineXs(score, 0, 2)[1], direction.X, precision: 6);
    }

    [Fact]
    public void BuildScore_ToCodaWithItsSign_EndsAtTheBarlineAsOneText()
    {
        var score = DirectionScore(DirectionMeasure(
            0,
            new ScoreDirection(ScoreDirectionKind.Words, 4, Staff.Treble, "To Coda"),
            new ScoreDirection(ScoreDirectionKind.Coda, 4, Staff.Treble)));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(("To Coda 𝄌", true), (Assert.Single(scene.Directions).Text, scene.Directions[0].EndsAtX));
    }

    [Fact]
    public void BuildScore_OtherWordsAndSigns_StartAtTheirOnset()
    {
        var score = DirectionScore(DirectionMeasure(
            0,
            new ScoreDirection(ScoreDirectionKind.Segno, 0, Staff.Treble),
            new ScoreDirection(ScoreDirectionKind.Words, 2, Staff.Treble, "rit."),
            new ScoreDirection(ScoreDirectionKind.Words, 3, Staff.Treble, "Coda")));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(3, scene.Directions.Count);
        Assert.All(scene.Directions, direction => Assert.False(direction.EndsAtX));
        Assert.Equal([HeadX(scene, 0, 0), HeadX(scene, 0, 2), HeadX(scene, 0, 3)], scene.Directions.Select(direction => direction.X));
    }

    // They are followed, so they are drawn, whether the file gives them a place or puts them on a barline.
    [Fact]
    public void BuildScore_SegnoAndCodaOnBarlines_AreDrawnOverThem()
    {
        var score = DirectionScore(
            DirectionMeasure(0) with { LeftBarline = new ScoreBarline(Mark: ScoreBarlineMark.Segno) },
            DirectionMeasure(1) with { RightBarline = new ScoreBarline(Mark: ScoreBarlineMark.Coda) });

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 2);

        Assert.Equal(["𝄋", "𝄌"], scene.Directions.Select(direction => direction.Text));
        Assert.Equal(HeadX(scene, 0, 0), scene.Directions[0].X);
        Assert.True(scene.Directions[1].X > HeadX(scene, 1, 3));
    }

    // Such a sign is what the next measure starts with, as it is for playback, and not the end of the words before it.
    [Theory]
    [InlineData("D.S. al Coda", 4, ScoreBarlineMark.Coda, "𝄌")]
    [InlineData("D.C. al Fine", 3, ScoreBarlineMark.Segno, "𝄋")]
    [InlineData("Fine", 4, ScoreBarlineMark.Segno, "𝄋")]
    public void BuildScore_SignOnTheBarlineThatJumpWordsEndAt_FollowsThemAsAMarkOfItsOwn(
        string words,
        double beat,
        ScoreBarlineMark barlineMark,
        string sign)
    {
        var score = DirectionScore(
            DirectionMeasure(0, new ScoreDirection(ScoreDirectionKind.Words, beat, Staff.Treble, words)) with
            {
                RightBarline = new ScoreBarline(Mark: barlineMark),
            },
            DirectionMeasure(1));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 2);

        Assert.Equal([(words, true), (sign, false)], scene.Directions.Select(direction => (direction.Text, direction.EndsAtX)));
        Assert.Equal(scene.Directions[0].X, scene.Directions[1].X);
    }

    [Fact]
    public void BuildScore_SignWrittenAfterTheLastNote_StandsOnTheBarlineAfterTheJumpWords()
    {
        var score = DirectionScore(
            DirectionMeasure(
                0,
                new ScoreDirection(ScoreDirectionKind.Words, 3, Staff.Treble, "D.S. al Coda"),
                new ScoreDirection(ScoreDirectionKind.Coda, 4, Staff.Treble)),
            DirectionMeasure(1));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 2);

        double barlineX = GrandStaffLayout.GetScoreBarlineXs(score, 0, 2)[1];
        Assert.Equal(["D.S. al Coda", "𝄌"], scene.Directions.Select(direction => direction.Text));
        Assert.All(scene.Directions, direction => Assert.Equal(barlineX, direction.X, precision: 6));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(3)]
    public void BuildScore_CodaOnTheBarlineOfAToCoda_IsPartOfItsWords(double beat)
    {
        var score = DirectionScore(
            DirectionMeasure(0, new ScoreDirection(ScoreDirectionKind.Words, beat, Staff.Treble, "To Coda")) with
            {
                RightBarline = new ScoreBarline(Mark: ScoreBarlineMark.Coda),
            },
            DirectionMeasure(1));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, visibleMeasureCount: 2);

        Assert.Equal(("To Coda 𝄌", true), (Assert.Single(scene.Directions).Text, scene.Directions[0].EndsAtX));
    }

    // Written at the first beat like the tempo, the jump still ends its measure.
    [Fact]
    public void BuildScore_JumpWordsAtTheOnsetOfOtherWords_AreAMarkOfTheirOwn()
    {
        var score = DirectionScore(DirectionMeasure(
            0,
            new ScoreDirection(ScoreDirectionKind.Words, 0, Staff.Treble, "Allegro"),
            new ScoreDirection(ScoreDirectionKind.Words, 0, Staff.Treble, "D.S. al Coda"),
            new ScoreDirection(ScoreDirectionKind.Metronome, 0, Staff.Treble, "𝅘𝅥 = 120")));

        var scene = GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0);

        Assert.Equal(
            [("Allegro 𝅘𝅥 = 120", false), ("D.S. al Coda", true)],
            scene.Directions.Select(direction => (direction.Text, direction.EndsAtX)));
    }

    [Theory]
    [InlineData(ScoreDirectionKind.PlaybackTempo)]
    [InlineData(ScoreDirectionKind.PlaybackDaCapo)]
    [InlineData(ScoreDirectionKind.PlaybackDalSegno)]
    [InlineData(ScoreDirectionKind.PlaybackToCoda)]
    [InlineData(ScoreDirectionKind.PlaybackFine)]
    [InlineData(ScoreDirectionKind.PlaybackSegno)]
    [InlineData(ScoreDirectionKind.PlaybackCoda)]
    public void BuildScore_OnlyForPlayback_LooksLikeNoDirectionAtAll(ScoreDirectionKind kind)
    {
        var with = GrandStaffSceneBuilder.BuildScore(
            DirectionScore(DirectionMeasure(0, new ScoreDirection(kind, 0, Staff.Treble, "s1", QuarterNotesPerMinute: 90))),
            firstVisibleMeasure: 0);
        var without = GrandStaffSceneBuilder.BuildScore(DirectionScore(DirectionMeasure(0)), firstVisibleMeasure: 0);

        Assert.Empty(with.Directions);
        Assert.Equal(without.Notes, with.Notes);
    }

    [Fact]
    public void BuildScore_EveryLaneInUse_StaysOnTheCanvas()
    {
        var measure = DirectionMeasure(
            0,
            new ScoreDirection(ScoreDirectionKind.Words, 0, Staff.Treble, "Allegro"),
            new ScoreDirection(ScoreDirectionKind.ChordSymbol, 0, Staff.Treble, "C"),
            BelowTreble(ScoreDirectionKind.Dynamics, 0, "p"),
            new ScoreDirection(ScoreDirectionKind.Dynamics, 0, Staff.Bass, "p", IsBelow: true),
            new ScoreDirection(ScoreDirectionKind.PedalStart, 0, Staff.Bass, IsBelow: true));

        var scene = GrandStaffSceneBuilder.BuildScore(DirectionScore(measure), firstVisibleMeasure: 0);

        Assert.Equal(5, scene.Directions.Select(direction => direction.Y).Distinct().Count());
        foreach (double canvasHeight in new[] { ScoreCanvasMinimumHeightPixels, ScoreCanvasMaximumHeightPixels })
        {
            Assert.All(scene.Directions, direction =>
            {
                Assert.InRange(CanvasPixelY(direction.Y + HalfLane(scene), canvasHeight), 0, canvasHeight);
                Assert.InRange(CanvasPixelY(direction.Y - HalfLane(scene), canvasHeight), 0, canvasHeight);
            });
        }
    }
}
