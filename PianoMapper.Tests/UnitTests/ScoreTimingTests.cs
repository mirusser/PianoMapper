using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScoreTimingTests
{
    [Fact]
    public void Apply_ImplicitPickup_MapsFollowingEventsFromItsActualEnd()
    {
        var source = new Score(
            "Pickup",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure([], [], LengthInBeats: 1),
                new ScoreMeasure(
                    [new ScoreNote(new Pitch(NoteLetter.D, 0, 4), new NoteValue(4), 1, 0, Staff.Treble)],
                    []),
            ]);

        Score result = ScoreTiming.Apply(source, new TimeSignature(2, new NoteValue(4)), new Tempo(120));

        ScoreNote note = Assert.Single(result.Measures[0].Notes);
        Assert.Equal(0, note.MeasureIndex);
        Assert.Equal(1, note.BeatOffset);
    }

    [Fact]
    public void Apply_ChangedBeatNote_RebarsEventsWithoutChangingMusicalPosition()
    {
        var source = new Score(
            "Retimed score",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure(
                    [],
                    [new ScoreRest(new NoteValue(4), 0, 2, Staff.Bass)]),
                new ScoreMeasure(
                    [new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 1, 1, Staff.Treble)],
                    []),
            ]);
        var selectedTimeSignature = new TimeSignature(6, new NoteValue(8));

        Score result = ScoreTiming.Apply(source, selectedTimeSignature, new Tempo(90));

        Assert.Equal(selectedTimeSignature, result.TimeSignature);
        Assert.Equal(new Tempo(90), result.Tempo);
        Assert.Equal(3, result.Measures.Count);
        ScoreRest rest = Assert.Single(result.Measures[0].Rests);
        Assert.Equal(4, rest.BeatOffset);
        ScoreNote note = Assert.Single(result.Measures[1].Notes);
        Assert.Equal(4, note.BeatOffset);
        Assert.Equal(10, ScoreDerivation.GetOnsetBeats(note, result.TimeSignature));
    }

    [Fact]
    public void Apply_TimeSymbol_StaysWithItsMeterAndGoesWithAnother()
    {
        var fourFour = new TimeSignature(4, new NoteValue(4));
        var source = new Score("Signs", fourFour, new Tempo(120), 0, [new ScoreMeasure([], [])])
        {
            TimeSymbol = ScoreTimeSymbol.Common,
        };

        Assert.Equal(ScoreTimeSymbol.Common, ScoreTiming.Apply(source, fourFour, new Tempo(90)).TimeSymbol);
        Assert.Null(ScoreTiming.Apply(source, new TimeSignature(2, new NoteValue(2)), new Tempo(90)).TimeSymbol);
    }

    [Fact]
    public void Apply_AnotherMeter_KeepsGraceNotesBeforeTheirNotesAndBarlines()
    {
        var quarter = new NoteValue(4);
        ScoreGraceNote Grace(NoteLetter letter, double beat) =>
            new(new Pitch(letter, 0, 5), new NoteValue(8), beat, Staff.Treble);
        var source = new Score(
            "Grace notes",
            new TimeSignature(4, quarter),
            new Tempo(120),
            0,
            [
                new ScoreMeasure(
                    [
                        .. Enumerable.Range(0, 4).Select(beat =>
                            new ScoreNote(new Pitch(NoteLetter.C, 0, 5), quarter, 0, beat, Staff.Treble)),
                    ],
                    [])
                {
                    GraceNotes = [Grace(NoteLetter.D, 0), Grace(NoteLetter.E, 3), Grace(NoteLetter.F, 4)],
                },
            ]);

        Score result = ScoreTiming.Apply(source, new TimeSignature(2, quarter), new Tempo(120));

        Assert.Equal(
            [(0, NoteLetter.D, 0d), (1, NoteLetter.E, 1d), (1, NoteLetter.F, 2d)],
            result.Measures.SelectMany((measure, index) =>
                measure.GraceNotes.Select(note => (index, note.Pitch.Letter, note.BeatOffset))));
    }

    [Fact]
    public void Apply_TempoOnly_PreservesMeasures()
    {
        var measures = new[] { new ScoreMeasure([], []) };
        var source = new Score(
            "Tempo change",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            measures);

        Score result = ScoreTiming.Apply(source, source.TimeSignature, new Tempo(80));

        Assert.Equal(new Tempo(80), result.Tempo);
        Assert.Same(measures, result.Measures);
    }

    [Fact]
    public void Apply_ChangedBeatCount_KeepsAKeyChangeAtTheMeasureHoldingItsPosition()
    {
        var source = new Score(
            "Key change",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure([new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(1), 0, 0, Staff.Treble)], []),
                new ScoreMeasure(
                    [new ScoreNote(new Pitch(NoteLetter.D, 0, 4), new NoteValue(1), 1, 0, Staff.Treble)],
                    [],
                    KeyFifths: 2),
                new ScoreMeasure([new ScoreNote(new Pitch(NoteLetter.E, 0, 4), new NoteValue(1), 2, 0, Staff.Treble)], []),
            ]);

        Score result = ScoreTiming.Apply(source, new TimeSignature(2, new NoteValue(4)), new Tempo(120));

        Assert.Equal(0, result.KeyFifths);
        Assert.Equal(2, result.Measures.Single(measure => measure.KeyFifths is not null).KeyFifths);
        Assert.Equal(
            NoteLetter.D,
            result.Measures.Single(measure => measure.KeyFifths is not null).Notes.Single().Pitch.Letter);
    }

    [Fact]
    public void Apply_ChangedBeatCount_MovesBarlineSignsToTheMeasuresStartingAndEndingTheSourceMeasure()
    {
        var forward = new ScoreBarline(Repeat: ScoreRepeatDirection.Forward);
        var backward = new ScoreBarline(Repeat: ScoreRepeatDirection.Backward);
        var source = new Score(
            "Repeat",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure([new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(1), 0, 0, Staff.Treble)], []),
                new ScoreMeasure(
                    [new ScoreNote(new Pitch(NoteLetter.D, 0, 4), new NoteValue(1), 1, 0, Staff.Treble)],
                    [],
                    LeftBarline: forward,
                    RightBarline: backward),
            ]);

        Score result = ScoreTiming.Apply(source, new TimeSignature(2, new NoteValue(4)), new Tempo(120));

        Assert.Equal(4, result.Measures.Count);
        Assert.Equal(forward, result.Measures[2].LeftBarline);
        Assert.Equal(backward, result.Measures[3].RightBarline);
        Assert.Null(result.Measures[0].LeftBarline);
        Assert.Null(result.Measures[1].RightBarline);
    }

    private static Score BarlineScore(params (ScoreBarline? Left, ScoreBarline? Right)[] barlines) =>
        new(
            "Barlines",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                .. barlines.Select((barline, index) => new ScoreMeasure(
                    [new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(1), index, 0, Staff.Treble)],
                    [],
                    LeftBarline: barline.Left,
                    RightBarline: barline.Right)),
            ]);

    private static bool HasRepeatOrEnding(ScoreBarline? barline) => barline is { Repeat: not null } or { Ending: not null };

    [Fact]
    public void Apply_RepeatLandsInsideAMeasure_DropsEveryRepeatAndEnding()
    {
        // Four 4/4 measures are 16 beats: in 3/4 the section's start (beat 12) is a barline, but its first ending (beat 4
        // to 8) and the end of the piece (beat 16) are not.
        var score = BarlineScore(
            (new ScoreBarline(Repeat: ScoreRepeatDirection.Forward), null),
            (new ScoreBarline(Ending: new ScoreEnding("1", ScoreEndingType.Start)),
                new ScoreBarline(
                    Repeat: ScoreRepeatDirection.Backward, RepeatTimes: 3, Ending: new ScoreEnding("1", ScoreEndingType.Stop))),
            (new ScoreBarline(Ending: new ScoreEnding("2", ScoreEndingType.Start)), null),
            (new ScoreBarline(Repeat: ScoreRepeatDirection.Forward),
                new ScoreBarline(Ending: new ScoreEnding("2", ScoreEndingType.Discontinue))));

        Score result = ScoreTiming.Apply(score, new TimeSignature(3, new NoteValue(4)), new Tempo(120));

        Assert.All(result.Measures, measure =>
        {
            Assert.Null(measure.LeftBarline);
            Assert.Null(measure.RightBarline);
        });
    }

    public static TheoryData<ScoreBarline?, ScoreBarline?> MarksThatLandInsideAMeasure() => new()
    {
        { new ScoreBarline(Repeat: ScoreRepeatDirection.Forward), null },
        { null, new ScoreBarline(Repeat: ScoreRepeatDirection.Backward) },
        { new ScoreBarline(Ending: new ScoreEnding("1", ScoreEndingType.Start)), null },
        { null, new ScoreBarline(Ending: new ScoreEnding("1", ScoreEndingType.Stop)) },
    };

    [Theory]
    [MemberData(nameof(MarksThatLandInsideAMeasure))]
    public void Apply_OneMarkLandsInsideAMeasure_DropsTheOnesOnBarlinesToo(ScoreBarline? left, ScoreBarline? right)
    {
        // In 3/4 the piece's first beat and beat 12 are barlines; beats 4 and 8 of the second measure are not.
        var score = BarlineScore(
            (new ScoreBarline(Repeat: ScoreRepeatDirection.Forward), null),
            (left, right),
            (null, new ScoreBarline(Repeat: ScoreRepeatDirection.Backward)));

        Score result = ScoreTiming.Apply(score, new TimeSignature(3, new NoteValue(4)), new Tempo(120));

        Assert.DoesNotContain(
            result.Measures,
            measure => HasRepeatOrEnding(measure.LeftBarline) || HasRepeatOrEnding(measure.RightBarline));
    }

    [Fact]
    public void Apply_EveryRepeatLandsOnABarline_KeepsRepeatsEndingsAndTimes()
    {
        var firstEnding = new ScoreBarline(
            ScoreBarlineStyle.Final,
            ScoreRepeatDirection.Backward,
            RepeatTimes: 3,
            new ScoreEnding("1, 2", ScoreEndingType.Stop));
        // Three 4/4 measures are 12 beats, four measures of 3/4.
        var score = BarlineScore(
            (new ScoreBarline(Repeat: ScoreRepeatDirection.Forward), null),
            (null, null),
            (null, firstEnding));

        Score result = ScoreTiming.Apply(score, new TimeSignature(3, new NoteValue(4)), new Tempo(120));

        Assert.Equal(4, result.Measures.Count);
        Assert.Equal(new ScoreBarline(Repeat: ScoreRepeatDirection.Forward), result.Measures[0].LeftBarline);
        Assert.Equal(firstEnding, result.Measures[3].RightBarline);
        Assert.All(result.Measures.Take(3), measure => Assert.Null(measure.RightBarline));
        Assert.All(result.Measures.Skip(1), measure => Assert.Null(measure.LeftBarline));
    }

    [Fact]
    public void Apply_RepeatLandsInsideAMeasure_StillMovesEverythingElseOnItsBarline()
    {
        var left = new ScoreBarline(
            Repeat: ScoreRepeatDirection.Forward, Fermata: ScoreFermata.Upright, Mark: ScoreBarlineMark.Segno, MarkCount: 2);
        var right = new ScoreBarline(
            ScoreBarlineStyle.Double, ScoreRepeatDirection.Backward, RepeatTimes: 4, Mark: ScoreBarlineMark.Coda);
        var score = BarlineScore((null, null), (left, right), (null, null));
        score = score with
        {
            Measures =
            [
                score.Measures[0],
                score.Measures[1] with
                {
                    KeyFifths = 2,
                    Directions = [new ScoreDirection(ScoreDirectionKind.Dynamics, 3, Staff.Treble, "p", IsBelow: true)],
                },
                score.Measures[2],
            ],
        };

        Score result = ScoreTiming.Apply(score, new TimeSignature(3, new NoteValue(4)), new Tempo(120));

        // Source beats 4 to 8 start in the second 3/4 measure and end in the third; the mark on beat 7 is in the third.
        Assert.Equal(
            new ScoreBarline(Fermata: ScoreFermata.Upright, Mark: ScoreBarlineMark.Segno, MarkCount: 2),
            result.Measures[1].LeftBarline);
        Assert.Equal(
            new ScoreBarline(ScoreBarlineStyle.Double, Mark: ScoreBarlineMark.Coda),
            result.Measures[2].RightBarline);
        Assert.Equal(2, result.Measures[1].KeyFifths);
        Assert.Equal("p", Assert.Single(result.Measures[2].Directions!).Text);
    }

    [Fact]
    public void Apply_AnotherMeasuresBarlineLandsInTheSameMeasure_KeepsTheRepeatOnIt()
    {
        // Two 4/4 measures make one of 8/4: both left barlines land in it, and the second one's segno must not wipe out the
        // repeat of the first; the same for the right ones.
        var score = BarlineScore(
            (new ScoreBarline(
                Repeat: ScoreRepeatDirection.Forward, RepeatTimes: 3, Ending: new ScoreEnding("1", ScoreEndingType.Start)),
                new ScoreBarline(Mark: ScoreBarlineMark.Coda)),
            (new ScoreBarline(Mark: ScoreBarlineMark.Segno), new ScoreBarline(Repeat: ScoreRepeatDirection.Backward)));

        Score result = ScoreTiming.Apply(score, new TimeSignature(8, new NoteValue(4)), new Tempo(120));

        ScoreMeasure measure = Assert.Single(result.Measures);
        Assert.Equal(
            new ScoreBarline(
                Repeat: ScoreRepeatDirection.Forward,
                RepeatTimes: 3,
                Ending: new ScoreEnding("1", ScoreEndingType.Start),
                Mark: ScoreBarlineMark.Segno),
            measure.LeftBarline);
        Assert.Equal(new ScoreBarline(Repeat: ScoreRepeatDirection.Backward), measure.RightBarline);
    }

    [Fact]
    public void Apply_DroppedRepeatLandsWhereAnotherBarlinesMarkIs_LeavesThatMark()
    {
        var score = BarlineScore(
            (new ScoreBarline(Mark: ScoreBarlineMark.Segno), null),
            (new ScoreBarline(Repeat: ScoreRepeatDirection.Forward), null));

        Score result = ScoreTiming.Apply(score, new TimeSignature(8, new NoteValue(4)), new Tempo(120));

        Assert.Equal(new ScoreBarline(Mark: ScoreBarlineMark.Segno), Assert.Single(result.Measures).LeftBarline);
    }

    [Fact]
    public void Apply_TempoOnly_KeepsRepeatsAndEndings()
    {
        var score = BarlineScore(
            (new ScoreBarline(Repeat: ScoreRepeatDirection.Forward), null),
            (null, new ScoreBarline(Repeat: ScoreRepeatDirection.Backward)));

        Score result = ScoreTiming.Apply(score, score.TimeSignature, new Tempo(90));

        Assert.Same(score.Measures, result.Measures);
    }

    // What is saved keeps the repeats and endings that the meter on screen has no place for.
    [Theory]
    [InlineData(3, 4, 90, 90)]
    [InlineData(6, 8, 90, 45)] // 90 eighths a minute sound like 45 quarters
    [InlineData(3, 2, 60, 120)]
    public void GetScoreToSave_RepeatsDoNotFitTheShownMeter_KeepsTheSourceMeterAndTheSoundingTempo(
        int numerator, int denominator, double shownTempo, double expectedTempo)
    {
        Score source = BarlineScore(
            (null, null),
            (new ScoreBarline(Repeat: ScoreRepeatDirection.Forward), null),
            (null, new ScoreBarline(Repeat: ScoreRepeatDirection.Backward)),
            (null, null));
        Score shown = ScoreTiming.Apply(source, new TimeSignature(numerator, new NoteValue(denominator)), new Tempo(shownTempo));

        Score saved = ScoreTiming.GetScoreToSave(source, shown);

        Assert.Equal(source.TimeSignature, saved.TimeSignature);
        Assert.Same(source.Measures, saved.Measures);
        Assert.Equal(expectedTempo, saved.Tempo.BeatsPerMinute, precision: 9);
        Assert.Equal(
            MusicalTime.ToDuration(new NoteValue(4), shown.TimeSignature, shown.Tempo),
            MusicalTime.ToDuration(new NoteValue(4), saved.TimeSignature, saved.Tempo));
    }

    [Theory]
    [MemberData(nameof(MarksThatLandInsideAMeasure))]
    public void GetScoreToSave_OneMarkDoesNotFitTheShownMeter_KeepsTheSourceMeter(ScoreBarline? left, ScoreBarline? right)
    {
        Score source = BarlineScore((null, null), (left, right), (null, null));
        Score shown = ScoreTiming.Apply(source, new TimeSignature(3, new NoteValue(4)), new Tempo(120));

        Assert.Same(source.Measures, ScoreTiming.GetScoreToSave(source, shown).Measures);
    }

    [Theory]
    [MemberData(nameof(MarksThatLandInsideAMeasure))]
    public void GetScoreToSave_OneMarkFitsTheShownMeter_IsTheShownScore(ScoreBarline? left, ScoreBarline? right)
    {
        Score source = BarlineScore((null, null), (left, right), (null, null));
        Score shown = ScoreTiming.Apply(source, new TimeSignature(2, new NoteValue(4)), new Tempo(120));

        Assert.Same(shown, ScoreTiming.GetScoreToSave(source, shown));
    }

    // Everything else is saved as it is shown, meter and tempo included.
    [Theory]
    [InlineData(true, 2)] // every repeat still falls on a barline
    [InlineData(true, 4)]
    [InlineData(false, 3)] // nothing to lose
    public void GetScoreToSave_NothingIsLost_IsTheShownScore(bool hasRepeats, int numerator)
    {
        ScoreRepeatDirection? Repeat(ScoreRepeatDirection direction) => hasRepeats ? direction : null;
        Score source = BarlineScore(
            (new ScoreBarline(ScoreBarlineStyle.Double, Repeat(ScoreRepeatDirection.Forward)), null),
            (null, new ScoreBarline(ScoreBarlineStyle.Double, Repeat(ScoreRepeatDirection.Backward))));
        Score shown = ScoreTiming.Apply(source, new TimeSignature(numerator, new NoteValue(4)), new Tempo(90));

        Assert.Same(shown, ScoreTiming.GetScoreToSave(source, shown));
    }

    // D.S. al Coda over measures that all start on a barline of the other meter too.
    private const string EvenJumps = "m m $m m{To Coda} m m{D.S. al Coda} @m m";

    [Theory]
    [InlineData(2)] // every measure becomes two
    [InlineData(8)] // every two become one
    public void Apply_EveryJumpLandsOnABarline_PlaysTheSameNotes(int numerator)
    {
        Score source = RepeatTestScores.Parse(EvenJumps);

        Score result = ScoreTiming.Apply(source, new TimeSignature(numerator, new NoteValue(4)), new Tempo(120));

        Assert.Equal(10 * RepeatTestScores.BeatsPerMeasure, GetPlayedPitches(source).Length);
        Assert.Equal(GetPlayedPitches(source), GetPlayedPitches(result));
        Assert.Same(result, ScoreTiming.GetScoreToSave(source, result));
    }

    // Words inside a measure act at its end, and still do when that measure becomes two or a part of one.
    [Theory]
    [InlineData(2)]
    [InlineData(8)]
    public void Apply_JumpWordsInsideAMeasure_StayInTheMeasureTheyEnd(int numerator)
    {
        Score source = RepeatTestScores.Parse(EvenJumps);
        source = source with
        {
            Measures =
            [
                .. source.Measures.Select(measure => measure with
                {
                    Directions = measure.Directions?.Select(direction => direction with { BeatOffset = 1 }).ToArray(),
                }),
            ],
        };

        Score result = ScoreTiming.Apply(source, new TimeSignature(numerator, new NoteValue(4)), new Tempo(120));

        Assert.Equal(GetPlayedPitches(source), GetPlayedPitches(result));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(8)]
    public void Apply_SegnoAndCodaOnBarlinesOfTheOtherMeter_StayOnThem(int numerator)
    {
        ScoreMeasure[] measures = [.. RepeatTestScores.Parse("m m m m m m{D.S. al Coda} m m").Measures];
        measures[2] = measures[2] with { LeftBarline = new ScoreBarline(Mark: ScoreBarlineMark.Segno) };
        measures[3] = measures[3] with
        {
            LeftBarline = new ScoreBarline(ScoreBarlineStyle.Double),
            RightBarline = new ScoreBarline(Mark: ScoreBarlineMark.Coda),
        };
        measures[6] = measures[6] with { LeftBarline = new ScoreBarline(Mark: ScoreBarlineMark.Coda) };
        Score source = RepeatTestScores.CreateScore(measures);

        Score result = ScoreTiming.Apply(source, new TimeSignature(numerator, new NoteValue(4)), new Tempo(120));

        Assert.Equal(10 * RepeatTestScores.BeatsPerMeasure, GetPlayedPitches(source).Length);
        Assert.Equal(GetPlayedPitches(source), GetPlayedPitches(result));
    }

    // As for repeats: a jump off its barline would lead somewhere else, so none is shown or followed, and saving keeps them.
    [Theory]
    [InlineData(EvenJumps, 3)]
    [InlineData("m m m $m m{D.S.} m", 8)] // the segno would land inside a measure
    [InlineData("m m m m m{Fine} m{D.C. al Fine}", 8)] // or the Fine
    [InlineData("m |:m m:| m m m{D.C.}", 8)] // or a repeat sign
    [InlineData("|:m m:| m{Fine} m{D.C. al Fine}", 8)] // which goes with the jumps
    public void Apply_AJumpOrRepeatLandsInsideAMeasure_DropsThemAll(string notation, int numerator)
    {
        Score source = RepeatTestScores.Parse(notation);

        Score result = ScoreTiming.Apply(source, new TimeSignature(numerator, new NoteValue(4)), new Tempo(120));

        Assert.All(result.Measures, measure => Assert.Null(measure.Directions));
        Assert.Equal(
            Enumerable.Range(0, result.Measures.Count),
            ScorePlayOrder.Create(result, 0, result.Measures.Count - 1));
        Assert.Same(source.Measures, ScoreTiming.GetScoreToSave(source, result).Measures);
    }

    [Fact]
    public void Apply_JumpWordsThatLeadNowhere_StayAsWords()
    {
        Score source = RepeatTestScores.Parse("m m m{Fine}");

        Score result = ScoreTiming.Apply(source, new TimeSignature(8, new NoteValue(4)), new Tempo(120));

        Assert.Equal("Fine", Assert.Single(result.Measures[1].Directions!).Text);
        Assert.Same(result, ScoreTiming.GetScoreToSave(source, result));
    }

    private static Pitch[] GetPlayedPitches(Score score) =>
    [
        .. ScorePerformance.Create(score, score, 0, score.Measures.Count - 1).Played.Measures
            .SelectMany(measure => measure.Notes)
            .Select(note => note.Pitch),
    ];

    [Fact]
    public void Apply_ChangedBeatCount_MovesDirectionsToTheirMusicalPosition()
    {
        var source = new Score(
            "Directions",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure([], []),
                new ScoreMeasure(
                    [new ScoreNote(new Pitch(NoteLetter.D, 0, 4), new NoteValue(1), 1, 0, Staff.Treble)],
                    [],
                    Directions: [new ScoreDirection(ScoreDirectionKind.Dynamics, 3, Staff.Treble, "p", IsBelow: true)]),
            ]);

        Score result = ScoreTiming.Apply(source, new TimeSignature(2, new NoteValue(4)), new Tempo(120));

        // Source beat 4 + 3 = 7, which is the second beat of the fourth 2/4 measure.
        var mark = Assert.Single(result.Measures[3].Directions!);
        Assert.Equal(1, mark.BeatOffset);
        Assert.Equal("p", mark.Text);
    }
}
