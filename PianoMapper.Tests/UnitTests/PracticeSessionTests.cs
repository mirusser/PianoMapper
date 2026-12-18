using Microsoft.Extensions.Time.Testing;
using PianoMapper.Music;
using PianoMapper.Practice;

namespace PianoMapper.Tests.UnitTests;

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
    public void PromptCount_MelodyWithAChord_CountsEachEntranceOnce()
    {
        var session = new PracticeSession(CreateMelodyScore(), new FakeTimeProvider());

        Assert.Equal(3, session.PromptCount);
    }

    [Fact]
    public void IsVerdictDue_OnsetWindowCloses_ReturnsTrue()
    {
        var time = new FakeTimeProvider();
        var session = new PracticeSession(CreateScore(), time);
        session.Start(TimeSpan.Zero);
        time.Advance(TimeSpan.FromSeconds(4));
        session.Update();
        var expected = Assert.Single(ScoreDerivation.Flatten(CreateScore()));

        Assert.False(session.IsVerdictDue(expected));
        time.Advance(TimeSpan.FromMilliseconds(200));
        Assert.True(session.IsVerdictDue(expected));
    }

    [Fact]
    public void SummarizeDueVerdicts_RunningWithNotesStillAhead_CountsOnlyDueNotesAndExtras()
    {
        var time = new FakeTimeProvider();
        var session = new PracticeSession(CreateMelodyScore(), time);
        session.Start(TimeSpan.Zero);
        time.Advance(TimeSpan.FromMilliseconds(5500));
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

        // C4 and D4 are due 1.5 s after the anchor; E4 and G4 are still ahead and must not count as missed.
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
