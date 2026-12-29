using PianoMapper.Music;
using PianoMapper.Web.Playback;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScorePerformanceTests
{
    private const int BeatsPerMeasure = RepeatTestScores.BeatsPerMeasure;

    [Theory]
    [InlineData("m")]
    [InlineData("m m m")]
    [InlineData("m |:m m")]
    [InlineData("m [1 m] m")]
    [InlineData("|:m m:|x1 m")]
    public void Create_NothingRepeats_PlaysTheWrittenScoreItself(string notation)
    {
        Score score = RepeatTestScores.Parse(notation);

        ScorePerformance performance = Create(score);

        Assert.True(performance.IsLinear);
        Assert.Same(score, performance.Written);
        Assert.Same(score, performance.Played);
        Assert.Empty(performance.Segments);
        Assert.Equal(Enumerable.Range(0, score.Measures.Count), performance.WrittenMeasures);
        Assert.Equal([-1.5, 0, 3.25, 400], new[] { -1.5, 0, 3.25, 400 }.Select(performance.ToWrittenBeats));
        ScoreNote note = score.Measures[^1].Notes[0];
        Assert.Same(note, Assert.Single(performance.GetWrittenNotes(note)));
    }

    [Fact]
    public void Create_EmptyScore_IsLinear()
    {
        Score score = RepeatTestScores.CreateScore([]);

        ScorePerformance performance = ScorePerformance.Create(score, score, 0, 0);

        Assert.True(performance.IsLinear);
        Assert.Same(score, performance.Played);
    }

    [Fact]
    public void CreateLinear_ScoreWithRepeats_PlaysItStraightThrough()
    {
        Score score = RepeatTestScores.Parse("m m:| m");

        ScorePerformance performance = ScorePerformance.CreateLinear(score);

        Assert.True(performance.IsLinear);
        Assert.Same(score, performance.Played);
        Assert.Equal([0, 1, 2], performance.WrittenMeasures);
    }

    [Fact]
    public void Create_FirstAndSecondEnding_PlaysTheMeasuresInOrderWithRenumberedNotesAndRests()
    {
        Score score = RepeatTestScores.Parse("|:m m [1 m:|] [2 m] m");

        ScorePerformance performance = Create(score);

        Assert.False(performance.IsLinear);
        Assert.Same(score, performance.Written);
        Assert.Equal([0, 1, 2, 0, 1, 3, 4], performance.WrittenMeasures);
        Assert.Equal(7, performance.Played.Measures.Count);
        for (int played = 0; played < 7; played++)
        {
            ScoreMeasure measure = performance.Played.Measures[played];
            int written = performance.WrittenMeasures[played];
            Assert.Equal([played, played, played, played], measure.Notes.Select(note => note.MeasureIndex));
            Assert.Equal([0, 1, 2, 3], measure.Notes.Select(note => note.BeatOffset));
            Assert.All(measure.Notes, note => Assert.Equal(RepeatTestScores.GetPitch(written), note.Pitch));
            Assert.Equal(played, Assert.Single(measure.Rests).MeasureIndex);
        }

        Assert.Equal(score.Title, performance.Played.Title);
        Assert.Equal(score.TimeSignature, performance.Played.TimeSignature);
        Assert.Equal(score.Tempo, performance.Played.Tempo);
    }

    [Fact]
    public void Create_RepeatedSection_LeavesTheWrittenScoreAsItWas()
    {
        Score score = RepeatTestScores.CreateReference();
        ScoreNote[] notesBefore = [.. score.Measures.SelectMany(measure => measure.Notes)];
        Score selected = ScoreMeasureRange.Create(score, 0, 67);

        ScorePerformance.Create(score, selected, 0, 67);

        Assert.Equal(68, score.Measures.Count);
        Assert.Equal(68, selected.Measures.Count);
        Assert.All(
            score.Measures.SelectMany(measure => measure.Notes).Zip(notesBefore),
            pair => Assert.Same(pair.Second, pair.First));
    }

    [Fact]
    public void Create_RepeatedSection_GivesEveryPassItsOwnNotes()
    {
        ScorePerformance performance = Create(RepeatTestScores.Parse("m m:|"));
        ScoreNote[] notes = [.. performance.Played.Measures.SelectMany(measure => measure.Notes)];

        Assert.Equal(16, notes.Distinct().Count());
        Assert.Equal(16, notes.Distinct(ReferenceEqualityComparer.Instance).Count());
    }

    [Fact]
    public void Create_RepeatedSection_CopiesKeyMarksAndLengthsAsTheyAre()
    {
        Score score = RepeatTestScores.Parse("m m:|");
        score = score with
        {
            KeyFifths = 1,
            Measures = [score.Measures[0] with { LengthInBeats = 1 }, score.Measures[1] with { KeyFifths = -3 }],
        };

        Score played = Create(score).Played;

        Assert.Equal(1, played.KeyFifths);
        Assert.Equal([null, -3, null, -3], played.Measures.Select(measure => measure.KeyFifths));
        Assert.Equal([1, null, 1, null], played.Measures.Select(measure => measure.LengthInBeats));
    }

    // Played measures 1-4, 2-3 and 5-6: back to the segno, on to the coda.
    [Theory]
    [InlineData(15.5, 15.5)]
    [InlineData(16, 4)] // the segno
    [InlineData(23.5, 11.5)]
    [InlineData(24, 16)] // the coda, over the measure with the D.S.
    [InlineData(32, 24)] // the end, and past it
    public void ToWrittenBeats_DalSegnoAlCoda_FollowsTheJumps(double playedBeats, double expected)
    {
        ScorePerformance performance = Create(RepeatTestScores.Parse("m $m m{To Coda} m{D.S. al Coda} @m m"));

        Assert.Equal([0, 1, 2, 3, 1, 2, 4, 5], performance.WrittenMeasures);
        Assert.Equal(expected, performance.ToWrittenBeats(playedBeats));
    }

    [Fact]
    public void ToWrittenBeats_DaCapoAlFine_LeavesTheNotationAtTheFine()
    {
        ScorePerformance performance = Create(RepeatTestScores.Parse("m m{Fine} m m{D.C. al Fine}"));

        Assert.Equal([0, 1, 2, 3, 0, 1], performance.WrittenMeasures);
        Assert.Equal(7.5, performance.ToWrittenBeats(23.5));
        Assert.Equal(16, performance.ToWrittenBeats(24));
    }

    /// <summary>A measure states its meter only where it changes, and a repeat can go back to before the change.</summary>
    [Fact]
    public void Create_RepeatAcrossAMeterChange_PlaysEveryMeasureInItsWrittenMeter()
    {
        var threeFour = new TimeSignature(3, new NoteValue(4));
        Score score = RepeatTestScores.Parse("m m:| m");
        score = score with
        {
            Measures = [score.Measures[0], score.Measures[1] with { TimeSignature = threeFour, LengthInBeats = 3 }, score.Measures[2]],
        };

        Score played = Create(score).Played;

        Assert.Equal(
            [score.TimeSignature, threeFour, score.TimeSignature, threeFour, threeFour],
            ScoreMeters.GetMetersByMeasure(played));
    }

    [Fact]
    public void Segments_ReferenceStructure_AreItsTenRuns()
    {
        ScorePerformance performance = Create(RepeatTestScores.CreateReference());

        // Measure numbers count from 1, as printed: where each run starts in what is played, and in the notation.
        Assert.Equal(
            [(1, 1), (15, 11), (18, 15), (25, 18), (48, 37), (51, 41), (56, 42), (72, 54), (75, 58), (80, 59)],
            performance.Segments.Select(segment => (
                (int)(segment.PlayedStartBeat / BeatsPerMeasure) + 1,
                (int)(segment.WrittenStartBeat / BeatsPerMeasure) + 1)));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(7.5, 7.5)] // in the first run
    [InlineData(11.999, 11.999)]
    [InlineData(12, 0)] // back to the start
    [InlineData(13.25, 1.25)]
    [InlineData(19.999, 7.999)]
    [InlineData(20, 12)] // on over the first ending
    [InlineData(27.5, 19.5)]
    [InlineData(28, 20)] // the end, and past it
    [InlineData(31, 23)]
    [InlineData(-0.5, -0.5)] // before the first beat
    public void ToWrittenBeats_FirstAndSecondEnding_FollowsTheRuns(double playedBeats, double expected)
    {
        ScorePerformance performance = Create(RepeatTestScores.Parse("|:m m [1 m:|] [2 m] m"));

        Assert.Equal(expected, performance.ToWrittenBeats(playedBeats), 9);
    }

    [Theory]
    [InlineData(8.5, 8.5)]
    [InlineData(9, 0)]
    [InlineData(10, 1)]
    [InlineData(17.5, 8.5)]
    [InlineData(18, 9)]
    public void ToWrittenBeats_RepeatedPickup_RepeatsWithItsOwnLength(double playedBeats, double expected)
    {
        Score score = RepeatTestScores.Parse("m m m:| m");
        score = score with { Measures = [score.Measures[0] with { LengthInBeats = 1 }, .. score.Measures.Skip(1)] };

        ScorePerformance performance = Create(score);

        Assert.Equal([0, 1, 5, 9, 10, 14, 18, 22], performance.PlayedMeasureStartBeats);
        Assert.Equal([(0, 0), (9, 0)], performance.Segments.Select(segment => (segment.PlayedStartBeat, segment.WrittenStartBeat)));
        Assert.Equal(expected, performance.ToWrittenBeats(playedBeats), 9);
    }

    // Measures 11-14 play as 11-14, 11-13, so the last played measure is not the last written one: what comes after it must
    // not look like the start of measure 14.
    [Fact]
    public void ToWrittenBeats_PerformanceEndsBeforeTheWrittenEnd_LeavesTheNotationWithIt()
    {
        Score loaded = RepeatTestScores.CreateReference();

        ScorePerformance performance = Create(loaded, first: 10, last: 13);

        Assert.Equal([0, 1, 2, 3, 0, 1, 2], performance.WrittenMeasures);
        Assert.Equal(11.75, performance.ToWrittenBeats(27.75), 9);
        Assert.Equal(16, performance.ToWrittenBeats(28), 9);
        Assert.Equal(17.5, performance.ToWrittenBeats(29.5), 9);
        Assert.Equal(
            [(0, 0), (16, 0), (28, 16)],
            performance.Segments.Select(segment => (segment.PlayedStartBeat, segment.WrittenStartBeat)));
    }

    // Played measures 0-2, 3-4 and 5-6, four beats each.
    [Theory]
    [InlineData(-1, 2)]
    [InlineData(0, 2)]
    [InlineData(11.9, 2)]
    [InlineData(12, 4)]
    [InlineData(19.9, 4)]
    [InlineData(20, 6)]
    [InlineData(400, 6)]
    public void FindLastMeasureOfRun_FirstAndSecondEnding_IsWhereTheRunEnds(double playedBeats, int expected) =>
        Assert.Equal(expected, Create(RepeatTestScores.Parse("|:m m [1 m:|] [2 m] m")).FindLastMeasureOfRun(playedBeats));

    [Theory]
    [InlineData(10, 14, new[] { 0, 1, 2, 3, 0, 1, 2, 4 })]
    [InlineData(17, 20, new[] { 0, 1, 2, 3, 0, 1, 2, 3 })]
    public void Create_SelectedRange_FollowsTheLoadedScoresSections(int first, int last, int[] expected) =>
        Assert.Equal(expected, Create(RepeatTestScores.CreateReference(), first, last).WrittenMeasures);

    [Theory]
    [InlineData(11, 12)] // inside a section
    [InlineData(13, 15)] // from its first ending on
    [InlineData(0, 10)] // up to its forward repeat
    public void Create_RangeCutsTheSection_IsLinear(int first, int last) =>
        Assert.True(Create(RepeatTestScores.CreateReference(), first, last).IsLinear);

    [Fact]
    public void GetWrittenNotes_EveryPlayedNote_IsTheSameWrittenInstance()
    {
        ScorePerformance performance = Create(RepeatTestScores.CreateReference());

        for (int played = 0; played < performance.Played.Measures.Count; played++)
        {
            IReadOnlyList<ScoreNote> written = performance.Written.Measures[performance.WrittenMeasures[played]].Notes;
            IReadOnlyList<ScoreNote> notes = performance.Played.Measures[played].Notes;
            for (int index = 0; index < notes.Count; index++)
            {
                Assert.Same(written[index], Assert.Single(performance.GetWrittenNotes(notes[index])));
            }
        }
    }

    [Fact]
    public void GetWrittenNotes_NoteIsNotPlayed_ReturnsNone()
    {
        ScorePerformance performance = Create(RepeatTestScores.Parse("m m:|"));

        // Equal to a played note, but not the same one: looking it up does not compare notes.
        Assert.Empty(performance.GetWrittenNotes(performance.Played.Measures[0].Notes[0] with { }));
    }

    [Fact]
    public void GetWrittenNotes_TwoVoicesInUnison_ReturnsBothNotes()
    {
        // The engines key verdicts by note equality, so one played note stands for both heads.
        Score score = RepeatTestScores.Parse("m m:|");
        ScoreMeasure first = score.Measures[0];
        score = score with
        {
            Measures = [first with { Notes = [.. first.Notes, first.Notes[2] with { }] }, score.Measures[1]],
        };

        ScorePerformance performance = Create(score);

        IReadOnlyList<ScoreNote> written = score.Measures[0].Notes;
        Assert.Equal(
            [written[2], written[4]],
            performance.GetWrittenNotes(performance.Played.Measures[0].Notes[2]),
            ReferenceEqualityComparer.Instance);
        Assert.Same(written[4], performance.GetWrittenNotes(performance.Played.Measures[2].Notes[4])[0]);
        Assert.Same(written[3], Assert.Single(performance.GetWrittenNotes(performance.Played.Measures[0].Notes[3])));
    }

    [Fact]
    public void Create_TieOutOfAMeasureThatJumpsBack_IsDroppedOnThatPassOnly()
    {
        // Measure 2 ties into measure 3, and measure 1 opens with the same pitch: going back must not join the two.
        Score score = WithPitch(RepeatTestScores.Parse("m m:| m"), RepeatTestScores.GetPitch(0));
        score = WithTie(score, measure: 1, beat: 3);

        ScorePerformance performance = Create(score);

        Assert.Equal([0, 1, 0, 1, 2], performance.WrittenMeasures);
        Assert.False(performance.Played.Measures[1].Notes[3].TiesToNext);
        Assert.True(performance.Played.Measures[3].Notes[3].TiesToNext);
        ScoreEvent[] tied = [.. ScoreDerivation.Flatten(performance.Played).Where(scoreEvent => scoreEvent.SourceNotes.Count > 1)];
        Assert.Equal(15, Assert.Single(tied).OnsetBeats);
        Assert.Equal(2, tied[0].DurationBeats);
    }

    /// <summary>
    /// The pedal goes down in measure 1 and up in measure 4, which the repeat, the endings and the jumps between them cut
    /// into pieces: it comes up where the piece jumps and goes down again where a run starts under it.
    /// </summary>
    [Theory]
    [InlineData("m m:| m m", 0, 0, 3, 4, "0-8 8-24")]
    [InlineData("m |:m:| m m", 0, 0, 3, 4, "0-8 8-20")]
    [InlineData("|:m m [1 m:|] [2 m]", 0, 0, 3, 4, "0-12 12-20 20-24")]
    [InlineData("$ m m m m {D.S.}", 0, 0, 3, 4, "0-16 16-32")]
    // Marks printed exactly where the piece jumps, on either side of the barline.
    [InlineData("m m:| m m", 0, 0, 2, 0, "0-8 8-16")]
    [InlineData("m |:m:| m m", 0, 4, 1, 4, "4-8 8-12")]
    // A pedal inside one run is left as it is written.
    [InlineData("m m:| m m", 0, 1, 1, 2, "1-6 9-14")]
    public void Create_PedalHeldAcrossJumps_IsLiftedAndTakenAgain(
        string notation,
        int downMeasure,
        double downBeat,
        int upMeasure,
        double upBeat,
        string expectedSpans)
    {
        Score score = RepeatTestScores.Parse(notation);
        score = WithMark(score, downMeasure, new ScoreDirection(ScoreDirectionKind.PedalStart, downBeat, Staff.Bass));
        score = WithMark(score, upMeasure, new ScoreDirection(ScoreDirectionKind.PedalStop, upBeat, Staff.Bass));

        ScorePerformance performance = Create(score);

        Assert.False(performance.IsLinear);
        Assert.Equal(expectedSpans, GetPedalSpans(performance.Played));
    }

    /// <summary>
    /// Pedalled throughout from a "Ped." in the measure given, a piece gets a press at every measure played after it, whatever
    /// order the measures are played in. Before the sign, also where a jump goes back there, it has none.
    /// </summary>
    [Theory]
    [InlineData("m m m", 0, "0-4 4-8 8-12")]
    [InlineData("m m m", 1, "4-8 8-12")]
    [InlineData("m m:| m", 0, "0-4 4-8 8-12 12-16 16-20")]
    [InlineData("m m:| m", 1, "4-8 12-16 16-20")]
    [InlineData("|:m m [1 m:|] [2 m]", 2, "8-12 20-24")]
    [InlineData("$ m m m {D.S.}", 1, "4-8 8-12 16-20 20-24")]
    public void PedalThroughout_PlayOrder_PressesAtEveryMeasurePlayedAfterTheSign(string notation, int signMeasure, string expectedSpans)
    {
        Score score = WithMark(
            RepeatTestScores.Parse(notation), signMeasure, new ScoreDirection(ScoreDirectionKind.PedalStart, 0, Staff.Bass));
        ScorePerformance performance = Create(score);

        Score? pedalled = performance.PedalThroughout(score, 0);

        Assert.Equal(expectedSpans, GetPedalSpans(pedalled!));
    }

    /// <summary>The sign stands before the selected measures and still counts for them, but not for those before it.</summary>
    [Theory]
    [InlineData(2, 3, "0-4 4-8")]
    [InlineData(0, 1, "4-8")]
    [InlineData(0, 0, null)]
    public void PedalThroughout_SelectedMeasures_FollowTheSignOfTheWholeScore(int first, int last, string? expectedSpans)
    {
        Score score = WithMark(
            RepeatTestScores.Parse("m m m m"), 1, new ScoreDirection(ScoreDirectionKind.PedalStart, 0, Staff.Bass));

        Score? pedalled = Create(score, first, last).PedalThroughout(score, first);

        Assert.Equal(expectedSpans, pedalled is null ? null : GetPedalSpans(pedalled));
    }

    /// <summary>What is graded and shown stays as it was: only the pedal is another one, on the same notes.</summary>
    [Fact]
    public void PedalThroughout_NotesAndWrittenScore_AreLeftAsTheyAre()
    {
        Score score = WithMark(
            RepeatTestScores.Parse("m m:| m"), 0, new ScoreDirection(ScoreDirectionKind.PedalStart, 0, Staff.Bass));
        ScorePerformance performance = Create(score);
        string spansBefore = GetPedalSpans(performance.Played);

        Score pedalled = performance.PedalThroughout(score, 0)!;

        Assert.All(performance.Played.Measures.Zip(pedalled.Measures), pair => Assert.Same(pair.First.Notes, pair.Second.Notes));
        Assert.Equal("0-4 8-12", spansBefore);
        Assert.Equal(spansBefore, GetPedalSpans(performance.Played));
        Assert.Same(score, performance.Written);
    }

    [Fact]
    public void PedalThroughout_PedalWrittenOut_ReturnsNull()
    {
        Score score = WithMark(
            RepeatTestScores.Parse("m m"), 0, new ScoreDirection(ScoreDirectionKind.PedalStart, 0, Staff.Bass));
        score = WithMark(score, 1, new ScoreDirection(ScoreDirectionKind.PedalStop, 4, Staff.Bass));

        Assert.Null(Create(score).PedalThroughout(score, 0));
    }

    [Fact]
    public void Create_TieInsideAMeasureThatJumpsBack_IsKept()
    {
        Score score = WithTie(RepeatTestScores.Parse("m m:| m"), measure: 1, beat: 2);

        ScorePerformance performance = Create(score);

        Assert.True(performance.Played.Measures[1].Notes[2].TiesToNext);
        Assert.True(performance.Played.Measures[3].Notes[2].TiesToNext);
    }

    [Fact]
    public void Create_TieOutOfAMeasureInsideARun_IsKept()
    {
        Score score = WithTie(RepeatTestScores.Parse("m m:| m"), measure: 0, beat: 3);

        ScorePerformance performance = Create(score);

        Assert.True(performance.Played.Measures[0].Notes[3].TiesToNext);
        Assert.True(performance.Played.Measures[2].Notes[3].TiesToNext);
    }

    [Fact]
    public void Create_TieOverASkippedEnding_IsKept()
    {
        // Into the first ending on the first pass, into the second ending on the second.
        Score score = WithPitch(RepeatTestScores.Parse("|:m [1 m:|] [2 m] m"), RepeatTestScores.GetPitch(0));
        score = WithTie(score, measure: 0, beat: 3);

        ScorePerformance performance = Create(score);

        Assert.Equal([0, 1, 0, 2, 3], performance.WrittenMeasures);
        ScoreEvent[] tied = [.. ScoreDerivation.Flatten(performance.Played).Where(scoreEvent => scoreEvent.SourceNotes.Count > 1)];
        Assert.Equal([3, 11], tied.Select(scoreEvent => scoreEvent.OnsetBeats));
        Assert.Same(performance.Played.Measures[3].Notes[0], tied[1].SourceNotes[1]);
    }

    [Fact]
    public void Create_TieOutOfALongNoteThatFillsItsMeasure_IsDroppedWhereThePieceJumpsBack()
    {
        Score score = RepeatTestScores.Parse("m m:| m");
        ScoreNote whole = score.Measures[1].Notes[0] with { NoteValue = new NoteValue(1), TiesToNext = true };
        score = score with { Measures = [score.Measures[0], score.Measures[1] with { Notes = [whole] }, score.Measures[2]] };

        Score played = Create(score).Played;

        Assert.False(Assert.Single(played.Measures[1].Notes).TiesToNext);
        Assert.True(Assert.Single(played.Measures[3].Notes).TiesToNext);
    }

    [Fact]
    public void Played_ReferenceStructure_IsScheduledForEightyNineMeasures()
    {
        Score played = Create(RepeatTestScores.CreateReference()).Played;

        IReadOnlyList<ScheduledScoreEvent> schedule = ScorePlayback.CreateSchedule(played, TimeSpan.Zero);

        Assert.Equal(89 * BeatsPerMeasure, schedule.Count);
        Assert.Equal(
            MusicalTime.BeatsToDuration(89 * BeatsPerMeasure, played.Tempo),
            schedule.Max(scheduledEvent => scheduledEvent.DueTime + scheduledEvent.Duration));
    }

    [Fact]
    public void Create_OldAndCorrectedEndingNumbers_PlayTheSame() =>
        Assert.Equal(
            Create(RepeatTestScores.CreateReference("2")).WrittenMeasures,
            Create(RepeatTestScores.CreateReference("1")).WrittenMeasures);

    private static ScorePerformance Create(Score score) => ScorePerformance.Create(score, score, 0, score.Measures.Count - 1);

    private static ScorePerformance Create(Score loadedScore, int first, int last) =>
        ScorePerformance.Create(loadedScore, ScoreMeasureRange.Create(loadedScore, first, last), first, last);

    private static Score WithPitch(Score score, Pitch pitch) =>
        score with
        {
            Measures =
            [
                .. score.Measures.Select(measure => measure with
                {
                    Notes = [.. measure.Notes.Select(note => note with { Pitch = pitch })],
                }),
            ],
        };

    private static string GetPedalSpans(Score score) =>
        string.Join(' ', ScorePedal.GetSpans(score).Select(span => $"{span.StartBeat}-{span.EndBeat}"));

    private static Score WithMark(Score score, int measure, ScoreDirection mark) => score with
    {
        Measures = [.. score.Measures.Select((item, index) =>
            index == measure ? item with { Directions = [.. item.Directions ?? [], mark] } : item)],
    };

    private static Score WithTie(Score score, int measure, int beat) =>
        score with
        {
            Measures =
            [
                .. score.Measures.Select((item, index) => index != measure ? item : item with
                {
                    Notes = [.. item.Notes.Select(note => note with { TiesToNext = note.BeatOffset == beat })],
                }),
            ],
        };
}
