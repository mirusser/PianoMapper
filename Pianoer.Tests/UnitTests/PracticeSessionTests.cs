using Microsoft.Extensions.Time.Testing;
using Pianoer.Music;
using Pianoer.Practice;

namespace Pianoer.Tests.UnitTests;

public sealed class PracticeSessionTests
{
    [Fact]
    public void Update_ClockAdvances_TransitionsThroughCountInRunningAndFinished()
    {
        var time = new FakeTimeProvider();
        var session = new PracticeSession(CreateScore(), time);

        Assert.Equal(PracticeSessionState.Idle, session.State);
        session.Start(TimeSpan.Zero);
        Assert.Equal(PracticeSessionState.CountingIn, session.State);
        Assert.Equal(1, session.CountInTicksDue);

        for (int expectedTicks = 2; expectedTicks <= 4; expectedTicks++)
        {
            time.Advance(TimeSpan.FromSeconds(1));
            Assert.Equal(expectedTicks, session.CountInTicksDue);
        }

        time.Advance(TimeSpan.FromSeconds(1));
        session.Update();
        Assert.Equal(PracticeSessionState.Running, session.State);
        Assert.Equal(TimeSpan.FromSeconds(4), session.PracticeAnchor);

        time.Advance(TimeSpan.FromSeconds(1.2));
        session.Update();
        Assert.Equal(PracticeSessionState.Finished, session.State);
    }

    [Fact]
    public void AbortAndStart_ActiveOrFinishedSession_ReturnsToCountIn()
    {
        var time = new FakeTimeProvider();
        var session = new PracticeSession(CreateScore(), time);
        session.Start(TimeSpan.Zero);

        time.Advance(TimeSpan.FromSeconds(5.2));
        session.Update();
        Assert.Equal(PracticeSessionState.Finished, session.State);

        session.Start(TimeSpan.FromSeconds(10));
        Assert.Equal(PracticeSessionState.CountingIn, session.State);
        Assert.Equal(TimeSpan.FromSeconds(14), session.PracticeAnchor);
    }

    [Fact]
    public void Grade_RunningPerformance_UsesPracticeAnchorAndMeasuredNote()
    {
        var time = new FakeTimeProvider();
        var session = new PracticeSession(CreateScore(), time);
        session.Start(TimeSpan.FromSeconds(10));
        time.Advance(TimeSpan.FromSeconds(4));
        session.Update();
        var performed = new PerformedNote
        {
            Pitch = new Pitch(NoteLetter.C, 0, 4),
            StartTime = session.PracticeAnchor,
            ReleaseTime = session.PracticeAnchor + TimeSpan.FromSeconds(1),
        };
        time.Advance(TimeSpan.FromSeconds(1));

        var result = session.Grade([performed]);

        Assert.Equal(1, session.CursorBeats);
        Assert.Equal(Verdict.Correct, Assert.Single(result.Events).Verdict);
    }

    [Fact]
    public void Update_FinalDurationGradedNoteHeldBeyondTheWrittenEnd_WaitsForReleaseBeforeFinishing()
    {
        var time = new FakeTimeProvider();
        var session = new PracticeSession(CreateScore(), time);
        session.Start(TimeSpan.Zero);
        var heldNote = new PerformedNote
        {
            Pitch = new Pitch(NoteLetter.C, 0, 4),
            StartTime = TimeSpan.FromSeconds(4),
        };

        time.Advance(TimeSpan.FromSeconds(5.2));
        session.Update([heldNote]);

        Assert.Equal(PracticeSessionState.Running, session.State);

        heldNote.ReleaseTime = TimeSpan.FromSeconds(5.2);
        session.Update([heldNote]);

        Assert.Equal(PracticeSessionState.Finished, session.State);
        Assert.Equal(Verdict.Correct, Assert.Single(session.Grade([heldNote]).Events).Verdict);
    }

    [Fact]
    public void DuePromptCount_OnsetWindowsClose_ReturnsThePassedEntrances()
    {
        var time = new FakeTimeProvider();
        var session = new PracticeSession(CreateMelodyScore(), time);
        session.Start(TimeSpan.Zero);

        time.Advance(TimeSpan.FromMilliseconds(5200));
        session.Update();

        Assert.Equal(2, session.DuePromptCount);
    }

    [Fact]
    public void HasPassed_CursorLeavesTheOnset_ReturnsTrue()
    {
        var time = new FakeTimeProvider();
        var session = new PracticeSession(CreateScore(), time);
        session.Start(TimeSpan.Zero);
        time.Advance(TimeSpan.FromSeconds(4));
        session.Update();
        var expected = Assert.Single(ScoreDerivation.Flatten(CreateScore()));

        Assert.False(session.HasPassed(expected));
        time.Advance(TimeSpan.FromMilliseconds(200));
        Assert.True(session.HasPassed(expected));
    }

    [Fact]
    public void SummarizeDueVerdicts_RunningWithNotesStillAhead_CountsOnlyDueNotesAndExtras()
    {
        var time = new FakeTimeProvider();
        var session = new PracticeSession(CreateMelodyScore(), time);
        session.Start(TimeSpan.Zero);
        time.Advance(TimeSpan.FromMilliseconds(6000));
        session.Update();
        PerformedNote[] performed =
        [
            new()
            {
                Pitch = new Pitch(NoteLetter.C, 0, 4),
                StartTime = TimeSpan.FromSeconds(4),
                ReleaseTime = TimeSpan.FromSeconds(5),
            },
            new()
            {
                Pitch = new Pitch(NoteLetter.F, 1, 5),
                StartTime = TimeSpan.FromSeconds(4.5),
                ReleaseTime = TimeSpan.FromSeconds(4.6),
            },
        ];
        GradingResult result = session.Grade(performed);

        GradingSummary summary = session.SummarizeDueVerdicts(result);

        // At 60 BPM the cursor is on E4 and G4, which must not count as missed yet; D4 closed when it reached them.
        Assert.Equal(3, result.Summary.Counts[Verdict.Missed]);
        Assert.Equal(1, summary.Counts[Verdict.Correct]);
        Assert.Equal(1, summary.Counts[Verdict.Missed]);
        Assert.Equal(1, summary.Counts[Verdict.Extra]);
        Assert.Equal(50, summary.AccuracyPercent);
    }

    [Fact]
    public void SummarizeDueVerdicts_Finished_CountsEveryNote()
    {
        var time = new FakeTimeProvider();
        var session = new PracticeSession(CreateMelodyScore(), time);
        session.Start(TimeSpan.Zero);
        time.Advance(TimeSpan.FromSeconds(10));
        session.Update();
        GradingResult result = session.Grade([]);

        GradingSummary summary = session.SummarizeDueVerdicts(result);

        Assert.Equal(PracticeSessionState.Finished, session.State);
        Assert.Equal(result.Summary.Counts, summary.Counts);
        Assert.Equal(0, summary.AccuracyPercent);
    }

    /// <summary>
    /// A right key is graded the moment it is pressed, ahead of the beat too; a wrong one once the beat has passed, as the
    /// right one may follow; and a note is only missed once the cursor has reached the next.
    /// </summary>
    [Fact]
    public void BuildVisibleVerdicts_Running_ShowsEachVerdictWhenItIsSettled()
    {
        var time = new FakeTimeProvider();
        Score score = CreateMelodyScore();
        var session = new PracticeSession(score, time);
        session.Start(TimeSpan.Zero);
        IReadOnlyList<ScoreNote> notes = score.Measures[0].Notes;
        PerformedNote[] performed =
        [
            new() { Pitch = new Pitch(NoteLetter.F, 1, 5), StartTime = TimeSpan.FromSeconds(4) },
            new() { Pitch = notes[1].Pitch, StartTime = TimeSpan.FromSeconds(4.9) },
        ];

        Verdict?[] ShowAt(double seconds)
        {
            time.Advance(TimeSpan.FromSeconds(seconds) - session.CurrentTime);
            session.Update();
            GradingResult result = session.Grade(performed);
            IReadOnlyDictionary<ScoreNote, Verdict> verdicts = session.BuildVisibleVerdicts(result);
            return [.. notes.Select(note => verdicts.TryGetValue(note, out Verdict verdict) ? verdict : (Verdict?)null)];
        }

        Assert.Equal([null, null, null, null], ShowAt(4.1));
        Assert.Equal([Verdict.WrongPitch, null, null, null], ShowAt(4.2));
        Assert.Equal([Verdict.WrongPitch, Verdict.Early, null, null], ShowAt(4.9));
        Assert.Equal([Verdict.WrongPitch, Verdict.Early, null, null], ShowAt(6.9));
        Assert.Equal([Verdict.WrongPitch, Verdict.Early, Verdict.Missed, Verdict.Missed], ShowAt(7));
    }

    /// <summary>Totals, accuracy and what is shown count the main notes only, whether the grace note before beat 1 is played or not.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Grade_GraceNoteBeforeTheFirstBeat_CountsOnlyTheMainNotes(bool isPlayed)
    {
        var time = new FakeTimeProvider();
        Score score = CreateScore();
        var graceNote = new ScoreGraceNote(new Pitch(NoteLetter.D, 0, 4), new NoteValue(8), 0, Staff.Treble, HasSlash: true);
        score = score with { Measures = [score.Measures[0] with { GraceNotes = [graceNote] }] };
        var session = new PracticeSession(score, time);
        session.Start(TimeSpan.Zero);
        time.Advance(TimeSpan.FromSeconds(10));
        session.Update();
        PerformedNote graceKey = PerformedNote.Completed(graceNote.Pitch, TimeSpan.FromSeconds(3.88), TimeSpan.FromSeconds(4));
        PerformedNote mainKey = PerformedNote.Completed(
            score.Measures[0].Notes[0].Pitch, TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(5));

        GradingResult result = session.Grade(isPlayed ? [graceKey, mainKey] : [mainKey]);

        Assert.Equal(Verdict.Correct, Assert.Single(result.Events).Verdict);
        Assert.Equal(1, session.SummarizeDueVerdicts(result).Counts.Values.Sum());
        Assert.Equal(isPlayed ? [new GradedGraceNote(graceNote, graceKey)] : [], result.GraceNotes);
    }

    /// <summary>The run waits for a late last note as long as that note is open, so its key can't start the next run.</summary>
    [Fact]
    public void Update_LastNoteShorterThanABeat_FinishesOnceItCloses()
    {
        var time = new FakeTimeProvider();
        Score score = CreateScore();
        score = score with
        {
            Measures = [new ScoreMeasure([score.Measures[0].Notes[0] with { NoteValue = new NoteValue(16) }], [])],
        };
        var session = new PracticeSession(score, time);
        session.Start(TimeSpan.Zero);

        time.Advance(TimeSpan.FromSeconds(4.9));
        session.Update();
        Assert.Equal(PracticeSessionState.Running, session.State);
        time.Advance(TimeSpan.FromSeconds(0.1));
        session.Update();
        Assert.Equal(PracticeSessionState.Finished, session.State);
    }

    /// <summary>In 6/8 the beat a learner counts is a dotted quarter, so a right key half of one late still counts.</summary>
    [Fact]
    public void Grade_CompoundMeter_KeepsANoteOpenForADottedQuarter()
    {
        var time = new FakeTimeProvider();
        Score score = CreateMelodyScore() with
        {
            TimeSignature = new TimeSignature(6, new NoteValue(8)),
            Tempo = new Tempo(180),
        };
        score = score with
        {
            Measures =
            [
                new ScoreMeasure(
                    [.. score.Measures[0].Notes.Take(3).Select((note, index) => note with { NoteValue = new NoteValue(8), BeatOffset = index })],
                    []),
            ],
        };
        var session = new PracticeSession(score, time, new GradingOptions { GradeOnset = false });
        session.Start(TimeSpan.Zero);
        time.Advance(TimeSpan.FromSeconds(10));
        // Eighths a third of a second apart, each played half a dotted quarter late.
        PerformedNote[] performed =
        [
            .. score.Measures[0].Notes.Select((note, index) => PerformedNote.Completed(
                note.Pitch,
                session.PracticeAnchor + TimeSpan.FromSeconds((index / 3.0) + 0.5),
                session.PracticeAnchor + TimeSpan.FromSeconds((index / 3.0) + 0.8))),
        ];

        GradingResult result = session.Grade(performed);

        Assert.All(result.Events, graded => Assert.Equal(Verdict.Correct, graded.Verdict));
    }

    [Fact]
    public void BuildVisibleVerdicts_TiedEvent_ColorsEverySourceNote()
    {
        var time = new FakeTimeProvider();
        var score = CreateTiedScore();
        var session = new PracticeSession(score, time);
        session.Start(TimeSpan.Zero);
        time.Advance(TimeSpan.FromSeconds(9.2));
        session.Update();
        var performed = new PerformedNote
        {
            Pitch = score.Measures[0].Notes[0].Pitch,
            StartTime = session.PracticeAnchor + TimeSpan.FromSeconds(3),
            ReleaseTime = session.PracticeAnchor + TimeSpan.FromSeconds(5),
        };

        var result = session.Grade([performed]);
        var verdicts = session.BuildVisibleVerdicts(result);

        Assert.Equal(2, verdicts.Count);
        Assert.All(score.Measures.SelectMany(measure => measure.Notes), note =>
            Assert.Equal(Verdict.Correct, verdicts[note]));
    }

    [Fact]
    public void GetSessionNotes_CountInAndFutureNotes_OnlyReturnsGradeEligibleWindow()
    {
        var time = new FakeTimeProvider();
        var session = new PracticeSession(CreateScore(), time);
        session.Start(TimeSpan.Zero);
        time.Advance(TimeSpan.FromSeconds(4));
        session.Update();
        var pitch = new Pitch(NoteLetter.C, 0, 4);
        PerformedNote[] notes =
        [
            new PerformedNote { Pitch = pitch, StartTime = TimeSpan.FromSeconds(3) },
            new PerformedNote { Pitch = pitch, StartTime = TimeSpan.FromSeconds(3.9) },
            new PerformedNote { Pitch = pitch, StartTime = TimeSpan.FromSeconds(4) },
            new PerformedNote { Pitch = pitch, StartTime = TimeSpan.FromSeconds(4.1) },
        ];

        var sessionNotes = session.GetSessionNotes(notes);

        Assert.Equal([notes[1], notes[2]], sessionNotes);
    }

    [Fact]
    public void GetNextPitches_Idle_ReturnsNothing()
    {
        var session = new PracticeSession(CreateMelodyScore(), new FakeTimeProvider());

        Assert.Empty(session.GetNextPitches());
    }

    [Fact]
    public void GetNextPitches_CountingIn_ReturnsFirstChord()
    {
        var time = new FakeTimeProvider();
        var session = new PracticeSession(CreateMelodyScore(), time);
        session.Start(TimeSpan.Zero);
        time.Advance(TimeSpan.FromSeconds(2));
        session.Update();

        Assert.Equal([60], session.GetNextPitches().Select(pitch => pitch.MidiNumber));
    }

    [Theory]
    [InlineData(0, new[] { 60 })]
    [InlineData(100, new[] { 60 })]
    [InlineData(200, new[] { 62 })]
    [InlineData(1000, new[] { 62 })]
    [InlineData(1200, new[] { 64, 67 })]
    [InlineData(2200, new int[0])]
    public void GetNextPitches_RunningAtOffsetFromAnchor_ReturnsChordWhoseOnsetWindowIsStillOpen(
        int millisecondsAfterAnchor,
        int[] expectedMidiNumbers)
    {
        var time = new FakeTimeProvider();
        var session = new PracticeSession(CreateMelodyScore(), time);
        session.Start(TimeSpan.Zero);
        time.Advance(TimeSpan.FromMilliseconds(4000 + millisecondsAfterAnchor));
        session.Update();

        Assert.Equal(PracticeSessionState.Running, session.State);
        Assert.Equal(expectedMidiNumbers, session.GetNextPitches().Select(pitch => pitch.MidiNumber));
    }

    [Fact]
    public void GetNextPitches_Finished_ReturnsNothing()
    {
        var time = new FakeTimeProvider();
        var session = new PracticeSession(CreateMelodyScore(), time);
        session.Start(TimeSpan.Zero);
        time.Advance(TimeSpan.FromSeconds(10));
        session.Update();

        Assert.Equal(PracticeSessionState.Finished, session.State);
        Assert.Empty(session.GetNextPitches());
    }

    /// <summary>
    /// The beats a metronome clicks for a run at 60 quarters a minute whose first measure starts at 10 s, as
    /// "start, beat 1, seconds per beat, meter". The run counts one measure of its opening meter in, and before a pickup also
    /// the beats that come before it, so the count goes on into the piece.
    /// </summary>
    [Theory]
    [InlineData("4/4 4/4 4/4", "6 6 1 4/4")]
    [InlineData("6/8 6/8 6/8", "7 7 0.5 6/8")]
    // A pickup is the end of a measure: beat 1 comes on the first barline.
    [InlineData("4/4=1 4/4 4/4", "3 3 1 4/4")]
    [InlineData("4/4=0.5 4/4", "2.5 2.5 1 4/4")]
    [InlineData("3/4=1 3/4 3/4", "5 5 1 3/4")]
    [InlineData("4/4 3/4 3/4 6/8 4/4", "6 6 1 4/4", "14 14 1 3/4", "20 20 0.5 6/8", "23 23 1 4/4")]
    // The first ending is short by the pickup that the repeat plays again: the two are one measure.
    [InlineData("4/4=1 4/4 4/4=3 4/4=1 4/4", "3 3 1 4/4")]
    // A short measure that nothing completes: the next one still starts with its beat 1.
    [InlineData("4/4 4/4=3 4/4", "6 6 1 4/4", "17 17 1 4/4")]
    public void GetMetronomeSections_Measures_PutBeatOneOnEveryBarline(string measures, params string[] expected)
    {
        var session = new PracticeSession(ScoresInMeters.Create(measures), new FakeTimeProvider());
        session.Start(TimeSpan.Zero);
        session.Start(TimeSpan.FromSeconds(10) - session.PracticeAnchor);

        IEnumerable<string> sections = session.GetMetronomeSections().Select(section => FormattableString.Invariant(
            $"{section.Start.TotalSeconds} {section.Grid.Anchor.TotalSeconds} {section.Grid.BeatDuration.TotalSeconds} {section.Grid.TimeSignature.Numerator}/{section.Grid.TimeSignature.BeatNoteValue.Denominator}"));

        Assert.Equal(expected, sections);
    }

    /// <summary>In 3/4 with a pickup of one beat the count is 1-2-3-1-2, and the pickup comes on 3.</summary>
    [Theory]
    [InlineData("3/4 3/4", 3, 3)]
    [InlineData("3/4=1 3/4", 5, 5)]
    [InlineData("4/4=0.5 4/4", 7.5, 8)]
    [InlineData("6/8=0.5 6/8", 5.5, 11)]
    // The meter the range opens in is not the one the score counts in.
    [InlineData("4/4 3/4", 4, 4)]
    public void Start_ScoreWithOrWithoutAPickup_CountsInToItsFirstFullMeasure(
        string measures, double expectedSeconds, int expectedClicks)
    {
        var time = new FakeTimeProvider();
        var session = new PracticeSession(ScoresInMeters.Create(measures), time);

        session.Start(TimeSpan.Zero);
        time.Advance(TimeSpan.FromSeconds(expectedSeconds - 0.01));
        session.Update();

        Assert.Equal(expectedSeconds, session.PracticeAnchor.TotalSeconds, 6);
        Assert.Equal(PracticeSessionState.CountingIn, session.State);
        Assert.Equal((expectedClicks, expectedClicks), (session.CountInTicksDue, session.CountInTickCount));
    }

    /// <summary>The bar before a repeat sign is short by the pickup that the repeat goes back to: it starts on beat 1.</summary>
    [Fact]
    public void Start_ShortMeasureBeforeARepeat_IsNoPickup()
    {
        Score score = ScoresInMeters.Create("4/4=3 4/4");
        score = score with
        {
            Measures = [score.Measures[0] with { RightBarline = new ScoreBarline(Repeat: ScoreRepeatDirection.Backward) }, score.Measures[1]],
        };
        var session = new PracticeSession(score, new FakeTimeProvider());

        session.Start(TimeSpan.Zero);

        Assert.Equal(TimeSpan.FromSeconds(4), session.PracticeAnchor);
    }

    private static Score CreateMelodyScore() =>
        new(
            "Melody",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(60),
            0,
            [
                new ScoreMeasure(
                    [
                        new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
                        new ScoreNote(new Pitch(NoteLetter.D, 0, 4), new NoteValue(4), 0, 1, Staff.Treble),
                        new ScoreNote(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 2, Staff.Treble),
                        new ScoreNote(
                            new Pitch(NoteLetter.G, 0, 4),
                            new NoteValue(4),
                            0,
                            2,
                            Staff.Treble,
                            IsChordContinuation: true),
                    ],
                    []),
            ]);

    private static Score CreateScore() =>
        new(
            "Practice",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(60),
            0,
            [
                new ScoreMeasure(
                    [new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble)],
                    []),
            ]);

    private static Score CreateTiedScore()
    {
        var pitch = new Pitch(NoteLetter.D, 0, 4);
        return new Score(
            "Tied practice",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(60),
            0,
            [
                new ScoreMeasure([new ScoreNote(pitch, new NoteValue(4), 0, 3, Staff.Treble, TiesToNext: true)], []),
                new ScoreMeasure([new ScoreNote(pitch, new NoteValue(4), 1, 0, Staff.Treble)], []),
            ]);
    }
}
