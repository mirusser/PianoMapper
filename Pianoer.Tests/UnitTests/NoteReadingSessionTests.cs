using System.Collections.Immutable;
using Microsoft.Extensions.Time.Testing;
using Pianoer.Music;
using Pianoer.Practice;

namespace Pianoer.Tests.UnitTests;

public sealed class NoteReadingSessionTests
{
    [Theory]
    [InlineData(250, Verdict.TooShort)]
    [InlineData(750, Verdict.Correct)]
    [InlineData(1500, Verdict.TooLong)]
    public void PracticeCursor_DelayedSwitch_WaitsForTheRightPitchAndGradesActualHold(
        int holdMilliseconds,
        Verdict expectedVerdict)
    {
        ScoreNote first = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 1);
        ScoreNote second = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 3);
        Score score = CreateScore([first, second]) with { Tempo = new Tempo(80) };
        var session = new NoteReadingSession();
        session.Reset(score, NoteReadingMode.PitchAndHoldWithCursor, TimeSpan.FromMilliseconds(60));

        TimeSpan firstAttack = TimeSpan.FromSeconds(10);
        TimeSpan secondAttack = TimeSpan.FromSeconds(20);
        Assert.Equal(1, session.PracticeCursor!.Value.GetBeats(firstAttack, score.Tempo));
        Assert.True(session.Check(first.Pitch, firstAttack).DidAdvance);
        Assert.Equal(1.5, session.PracticeCursor!.Value.GetBeats(firstAttack + TimeSpan.FromMilliseconds(375), score.Tempo));
        Assert.Equal(Verdict.Correct, session.Release(first.Pitch, firstAttack + TimeSpan.FromMilliseconds(750)).DurationVerdict);
        Assert.Equal(3, session.PracticeCursor!.Value.GetBeats(secondAttack, score.Tempo));
        Assert.False(session.Check(first.Pitch, secondAttack).IsCorrect);
        Assert.Equal(3, session.PracticeCursor!.Value.GetBeats(secondAttack, score.Tempo));

        Assert.Equal(Verdict.Correct, session.Check(second.Pitch, secondAttack).Verdict);
        Assert.Equal(3.5, session.PracticeCursor!.Value.GetBeats(secondAttack + TimeSpan.FromMilliseconds(375), score.Tempo));
        Assert.Equal(4, session.PracticeCursor!.Value.GetBeats(secondAttack + TimeSpan.FromSeconds(5), score.Tempo));
        Assert.Equal(expectedVerdict, session.Release(second.Pitch, secondAttack + TimeSpan.FromMilliseconds(holdMilliseconds)).DurationVerdict);
        Assert.Null(session.PracticeCursor);
    }

    [Fact]
    public void PracticeCursor_PartialChordAndEarlySwitch_WaitsForTheChordAndKeepsLongerHolds()
    {
        ScoreNote bass = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0, Staff.Bass, new NoteValue(2));
        ScoreNote treble = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        ScoreNote next = CreateNote(NoteLetter.G, measureIndex: 0, beatOffset: 0.5, noteValue: new NoteValue(8));
        Score score = CreateScore([bass, treble, next]);
        var session = new NoteReadingSession();
        session.Reset(score, NoteReadingMode.PitchAndHoldWithCursor, TimeSpan.FromMilliseconds(60));

        Assert.False(session.Check(bass.Pitch, TimeSpan.Zero).DidAdvance);
        Assert.Equal(0, session.PracticeCursor!.Value.GetBeats(TimeSpan.FromMilliseconds(100), score.Tempo));
        Assert.True(session.Check(treble.Pitch, TimeSpan.FromMilliseconds(100)).DidAdvance);
        Assert.Equal(0.25, session.PracticeCursor!.Value.GetBeats(TimeSpan.FromMilliseconds(225), score.Tempo));
        Assert.Equal(Verdict.Correct, session.Check(next.Pitch, TimeSpan.FromMilliseconds(225)).Verdict);
        Assert.Equal(0.5, session.PracticeCursor!.Value.GetBeats(TimeSpan.FromMilliseconds(225), score.Tempo));
        Assert.Equal(2, session.PracticeCursor.Value.EndBeats);

        Assert.Equal(Verdict.Correct, session.Release(next.Pitch, TimeSpan.FromMilliseconds(475)).DurationVerdict);
        Assert.Equal(Verdict.Correct, session.Release(treble.Pitch, TimeSpan.FromMilliseconds(600)).DurationVerdict);
        Assert.True(session.Release(bass.Pitch, TimeSpan.FromSeconds(1)).IsComplete);
        Assert.Equal(0, session.TimingMistakeCount);
    }

    [Fact]
    public void CurrentPromptPitches_HeldNoteAndRepeatedNextNote_ReportsOnlyTheNewPrompt()
    {
        var first = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var second = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession(new FakeTimeProvider());
        session.Reset(CreateScore([first, second]), NoteReadingMode.PitchAndHold, TimeSpan.FromMilliseconds(60));

        Assert.Equal([first.Pitch], session.CurrentPromptPitches);
        session.Check(first.Pitch, TimeSpan.Zero);
        Assert.Equal([second.Pitch], session.CurrentPromptPitches);
        Assert.Contains(first, session.ExpectedNotes);
    }

    [Theory]
    [InlineData(NoteReadingMode.PitchAndOrder)]
    [InlineData(NoteReadingMode.PitchAndHold)]
    [InlineData(NoteReadingMode.PitchHoldAndRhythm)]
    public void Check_RepeatedScore_FollowsEndingsAndMapsCurrentPass(NoteReadingMode mode)
    {
        Score written = RepeatTestScores.Parse("|:m m [1 m:|] [2 m] m");
        ScorePerformance performance = ScorePerformance.Create(written, written, 0, 4);
        var session = new NoteReadingSession(new FakeTimeProvider());
        session.Reset(performance.Played, mode, TimeSpan.FromMilliseconds(60));

        for (int beat = 0; beat < 28; beat++)
        {
            int writtenMeasure = performance.WrittenMeasures[beat / 4];
            Assert.Equal(writtenMeasure * 4 + beat % 4, performance.ToWrittenBeats(session.CurrentOnsetBeats!.Value));
            Assert.Same(written.Measures[writtenMeasure].Notes[beat % 4],
                Assert.Single(PerformanceMarkMapper.MapNotes(performance, session.ExpectedNotes)));
            if (beat == 12)
            {
                Assert.DoesNotContain(written.Measures[0].Notes[0],
                    PerformanceMarkMapper.MapVerdicts(performance, session.Verdicts, session.CurrentOnsetBeats).Keys);
            }

            Pitch pitch = performance.Played.Measures[beat / 4].Notes[beat % 4].Pitch;
            TimeSpan start = TimeSpan.FromSeconds(beat * 0.5);
            Assert.True(session.Check(pitch, start).IsCorrect);
            session.Release(pitch, start + TimeSpan.FromSeconds(0.5));
        }

        Assert.True(session.IsComplete);
        Assert.Equal(28, session.CompletedPromptCount);
    }

    [Fact]
    public void Check_CorrectPitch_MarksNoteCorrectAndAdvancesExpectedNote()
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession(new FakeTimeProvider());
        session.Reset(CreateScore([firstNote, secondNote]));

        NoteReadingSession.CheckResult result = session.Check(firstNote.Pitch);

        Assert.True(result.IsCorrect);
        Assert.True(result.DidAdvance);
        Assert.False(result.IsComplete);
        Assert.Equal(Verdict.Correct, session.Verdicts[firstNote]);
        Assert.Equal(1, session.CurrentOnsetBeats);
        Assert.Equal(secondNote, Assert.Single(session.ExpectedNotes));
        Assert.Equal(1, session.CompletedPromptCount);
        Assert.Equal(1, session.FirstTryCorrectCount);
        Assert.Equal(100, session.FirstTryAccuracyPercent);
    }

    [Fact]
    public void Check_WrongThenCorrectPitch_RecordsMistakeAndCompletesPrompt()
    {
        var expectedNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var timeProvider = new FakeTimeProvider();
        var session = new NoteReadingSession(timeProvider);
        session.Reset(CreateScore([expectedNote]));
        timeProvider.Advance(TimeSpan.FromSeconds(3));

        NoteReadingSession.CheckResult wrongResult = session.Check(new Pitch(NoteLetter.D, 0, 4));

        Assert.False(wrongResult.IsCorrect);
        Assert.False(wrongResult.DidAdvance);
        Assert.False(wrongResult.IsComplete);
        Assert.Equal(Verdict.WrongPitch, wrongResult.Verdict);
        Assert.Equal(0, session.CurrentOnsetBeats);
        Assert.DoesNotContain(expectedNote, session.Verdicts.Keys);
        Assert.Equal(expectedNote, Assert.Single(session.ExpectedNotes));
        Assert.Equal(1, session.WrongAttemptCount);

        timeProvider.Advance(TimeSpan.FromSeconds(2));
        NoteReadingSession.CheckResult correctResult = session.Check(expectedNote.Pitch);

        Assert.True(correctResult.IsCorrect);
        Assert.True(correctResult.IsComplete);
        Assert.Equal(Verdict.Correct, session.Verdicts[expectedNote]);
        Assert.Equal(1, session.CompletedPromptCount);
        Assert.Equal(0, session.FirstTryCorrectCount);
        Assert.Equal(0, session.FirstTryAccuracyPercent);
        Assert.Equal(TimeSpan.FromSeconds(2), session.ElapsedTime);
    }

    [Fact]
    public void Check_EnharmonicPitch_MarksExpectedNoteCorrect()
    {
        var expectedNote = new ScoreNote(
            new Pitch(NoteLetter.D, -1, 4),
            new NoteValue(4),
            MeasureIndex: 0,
            BeatOffset: 0,
            Staff.Treble);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([expectedNote]));

        NoteReadingSession.CheckResult result = session.Check(new Pitch(NoteLetter.C, 1, 4));

        Assert.True(result.IsCorrect);
        Assert.True(result.IsComplete);
        Assert.Equal(Verdict.Correct, session.Verdicts[expectedNote]);
    }

    [Fact]
    public void Check_CorrectChordPitchesInAnyOrder_AdvancesAfterChordIsComplete()
    {
        var lowerChordNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var upperChordNote = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var nextNote = CreateNote(NoteLetter.G, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([lowerChordNote, upperChordNote, nextNote]));

        NoteReadingSession.CheckResult firstResult = session.Check(upperChordNote.Pitch);

        Assert.True(firstResult.IsCorrect);
        Assert.False(firstResult.DidAdvance);
        Assert.Equal(0, session.CurrentOnsetBeats);
        Assert.Equal(Verdict.Correct, session.Verdicts[upperChordNote]);
        Assert.Equal(lowerChordNote, Assert.Single(session.ExpectedNotes));

        NoteReadingSession.CheckResult secondResult = session.Check(lowerChordNote.Pitch);

        Assert.True(secondResult.IsCorrect);
        Assert.True(secondResult.DidAdvance);
        Assert.Equal(1, session.CurrentOnsetBeats);
        Assert.Equal(nextNote, Assert.Single(session.ExpectedNotes));
    }

    [Fact]
    public void Release_CrossStaffChordBeforeCompletion_RequiresReleasedPitchAgain()
    {
        var trebleNote = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0, Staff.Treble);
        var bassNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0, Staff.Bass);
        var nextNote = CreateNote(NoteLetter.G, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([trebleNote, bassNote, nextNote]));

        session.Check(trebleNote.Pitch);
        session.Release(trebleNote.Pitch);
        NoteReadingSession.CheckResult bassResult = session.Check(bassNote.Pitch);

        Assert.True(bassResult.IsCorrect);
        Assert.False(bassResult.DidAdvance);
        Assert.Equal(0, session.CurrentOnsetBeats);
        Assert.Equal(trebleNote, Assert.Single(session.ExpectedNotes));
        Assert.DoesNotContain(trebleNote, session.Verdicts.Keys);

        NoteReadingSession.CheckResult trebleResult = session.Check(trebleNote.Pitch);

        Assert.True(trebleResult.DidAdvance);
        Assert.Equal(1, session.CurrentOnsetBeats);
        Assert.Equal(nextNote, Assert.Single(session.ExpectedNotes));
    }

    [Fact]
    public void ReleaseAll_PartialChord_RestoresEveryExpectedNote()
    {
        var trebleNote = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0, Staff.Treble);
        var bassNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0, Staff.Bass);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([trebleNote, bassNote]));
        session.Check(trebleNote.Pitch);

        session.ReleaseAll();

        Assert.Empty(session.Verdicts);
        Assert.Equal(2, session.ExpectedNotes.Count);
        Assert.Contains(trebleNote, session.ExpectedNotes);
        Assert.Contains(bassNote, session.ExpectedNotes);
    }

    [Fact]
    public void Check_FinalCorrectPitch_CompletesSequence()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([note]));

        NoteReadingSession.CheckResult result = session.Check(note.Pitch);

        Assert.True(result.IsCorrect);
        Assert.True(result.DidAdvance);
        Assert.True(result.IsComplete);
        Assert.True(session.IsComplete);
        Assert.Null(session.CurrentOnsetBeats);
        Assert.Empty(session.ExpectedNotes);
    }

    [Fact]
    public void Reset_CompletedSequence_ClearsProgressAndRestoresFirstExpectedNote()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        Score score = CreateScore([note]);
        var session = new NoteReadingSession(new FakeTimeProvider());
        session.Reset(score);
        session.Check(new Pitch(NoteLetter.D, 0, 4));
        session.Check(note.Pitch);

        session.Reset(score);

        Assert.Empty(session.Verdicts);
        Assert.Equal(0, session.CurrentOnsetBeats);
        Assert.Equal(note, Assert.Single(session.ExpectedNotes));
        Assert.Equal(1, session.PromptCount);
        Assert.Equal(0, session.CompletedPromptCount);
        Assert.Equal(0, session.FirstTryCorrectCount);
        Assert.Equal(0, session.WrongAttemptCount);
        Assert.False(session.IsComplete);
        Assert.Equal(TimeSpan.Zero, session.ElapsedTime);
    }

    [Fact]
    public void Release_PitchAndOrderAfterPromptAdvance_KeepsCorrectVerdict()
    {
        var bassNote = CreateNote(
            NoteLetter.C,
            measureIndex: 0,
            beatOffset: 0,
            Staff.Bass,
            new NoteValue(2));
        var trebleNote = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var nextNote = CreateNote(NoteLetter.G, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([bassNote, trebleNote, nextNote]));

        session.Check(bassNote.Pitch);
        session.Check(trebleNote.Pitch);
        session.Release(bassNote.Pitch);

        Assert.Equal(Verdict.Correct, session.Verdicts[bassNote]);
        Assert.Equal(1, session.CurrentOnsetBeats);
        Assert.Equal(nextNote, Assert.Single(session.ExpectedNotes));
    }

    [Fact]
    public void Release_PitchAndHoldLongBassNoteTooSoon_MarksTooShortAfterTrebleAdvances()
    {
        var bassNote = CreateNote(
            NoteLetter.C,
            measureIndex: 0,
            beatOffset: 0,
            Staff.Bass,
            new NoteValue(2));
        var firstTrebleNote = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var secondTrebleNote = CreateNote(NoteLetter.G, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([bassNote, firstTrebleNote, secondTrebleNote]),
            NoteReadingMode.PitchAndHold,
            TimeSpan.FromMilliseconds(60));

        session.Check(bassNote.Pitch, TimeSpan.Zero);
        session.Check(firstTrebleNote.Pitch, TimeSpan.Zero);
        session.Check(secondTrebleNote.Pitch, TimeSpan.FromMilliseconds(300));
        NoteReadingSession.ReleaseResult result = session.Release(
            bassNote.Pitch,
            TimeSpan.FromMilliseconds(400));

        Assert.True(result.WasTracked);
        Assert.Equal(Verdict.TooShort, result.Verdict);
        Assert.Equal(Verdict.TooShort, session.Verdicts[bassNote]);
        Assert.DoesNotContain(bassNote, session.ExpectedNotes);
        Assert.Equal(1, session.WrongAttemptCount);
    }

    [Fact]
    public void Release_PitchAndHoldLongBassNoteForWrittenDuration_MarksCorrect()
    {
        var bassNote = CreateNote(
            NoteLetter.C,
            measureIndex: 0,
            beatOffset: 0,
            Staff.Bass,
            new NoteValue(2));
        var trebleNote = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([bassNote, trebleNote]),
            NoteReadingMode.PitchAndHold,
            TimeSpan.FromMilliseconds(60));

        session.Check(bassNote.Pitch, TimeSpan.Zero);
        session.Check(trebleNote.Pitch, TimeSpan.Zero);
        session.Release(trebleNote.Pitch, TimeSpan.FromMilliseconds(500));
        NoteReadingSession.ReleaseResult result = session.Release(
            bassNote.Pitch,
            TimeSpan.FromSeconds(1));

        Assert.Equal(Verdict.Correct, result.Verdict);
        Assert.Equal(Verdict.Correct, session.Verdicts[bassNote]);
        Assert.True(result.IsComplete);
        Assert.True(session.IsComplete);
    }

    [Fact]
    public void Release_PitchAndHoldFinalNoteTooLate_MarksTooLongAndCompletes()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([note]),
            NoteReadingMode.PitchAndHold,
            TimeSpan.FromMilliseconds(60));

        NoteReadingSession.CheckResult checkResult = session.Check(note.Pitch, TimeSpan.Zero);

        Assert.False(checkResult.IsComplete);
        Assert.Contains(note, session.ExpectedNotes);

        NoteReadingSession.ReleaseResult releaseResult = session.Release(
            note.Pitch,
            TimeSpan.FromMilliseconds(800));

        Assert.Equal(Verdict.TooLong, releaseResult.Verdict);
        Assert.Equal(Verdict.TooLong, session.Verdicts[note]);
        Assert.True(releaseResult.IsComplete);
        Assert.Equal(0, session.FirstTryCorrectCount);
    }

    [Fact]
    public void Release_PitchAndHoldTiedNotes_UsesCombinedDuration()
    {
        var firstNote = CreateNote(
            NoteLetter.C,
            measureIndex: 0,
            beatOffset: 0,
            noteValue: new NoteValue(4),
            tiesToNext: true);
        var tiedNote = CreateNote(
            NoteLetter.C,
            measureIndex: 0,
            beatOffset: 1,
            noteValue: new NoteValue(4));
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstNote, tiedNote]),
            NoteReadingMode.PitchAndHold,
            TimeSpan.FromMilliseconds(60));

        session.Check(firstNote.Pitch, TimeSpan.Zero);
        session.Release(firstNote.Pitch, TimeSpan.FromMilliseconds(400));

        Assert.Equal(Verdict.TooShort, session.Verdicts[firstNote]);
        Assert.Equal(Verdict.TooShort, session.Verdicts[tiedNote]);
    }

    [Theory]
    [InlineData(400, Verdict.Early)]
    [InlineData(500, Verdict.Correct)]
    [InlineData(600, Verdict.Late)]
    public void Check_PitchHoldAndRhythmSecondOnset_ClassifiesTiming(
        int secondOnsetMilliseconds,
        Verdict expectedVerdict)
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstNote, secondNote]),
            NoteReadingMode.PitchHoldAndRhythm,
            TimeSpan.FromMilliseconds(60));

        session.Check(firstNote.Pitch, TimeSpan.FromSeconds(10));
        session.Release(firstNote.Pitch, TimeSpan.FromSeconds(10.5));
        NoteReadingSession.CheckResult result = session.Check(
            secondNote.Pitch,
            TimeSpan.FromSeconds(10) + TimeSpan.FromMilliseconds(secondOnsetMilliseconds));

        Assert.True(result.IsCorrect);
        Assert.Equal(expectedVerdict, result.Verdict);
    }

    [Fact]
    public void ReleaseAll_PitchAndHoldActiveNotes_GradesEveryHoldAtReleaseTime()
    {
        var bassNote = CreateNote(
            NoteLetter.C,
            measureIndex: 0,
            beatOffset: 0,
            Staff.Bass,
            new NoteValue(2));
        var trebleNote = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([bassNote, trebleNote]),
            NoteReadingMode.PitchAndHold,
            TimeSpan.FromMilliseconds(60));
        session.Check(bassNote.Pitch, TimeSpan.Zero);
        session.Check(trebleNote.Pitch, TimeSpan.Zero);

        session.ReleaseAll(TimeSpan.FromMilliseconds(400));

        Assert.Equal(Verdict.TooShort, session.Verdicts[bassNote]);
        Assert.Equal(Verdict.Correct, session.Verdicts[trebleNote]);
        Assert.True(session.IsComplete);
    }

    [Fact]
    public void Release_PitchAndHoldChordToneBeforeChordCompletes_RequiresPitchAgain()
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstNote, secondNote]),
            NoteReadingMode.PitchAndHold,
            TimeSpan.FromMilliseconds(60));

        session.Check(firstNote.Pitch, TimeSpan.Zero);
        session.Release(firstNote.Pitch, TimeSpan.FromMilliseconds(500));
        NoteReadingSession.CheckResult secondResult = session.Check(
            secondNote.Pitch,
            TimeSpan.FromMilliseconds(500));

        Assert.False(secondResult.DidAdvance);
        Assert.Equal(firstNote, Assert.Single(session.ExpectedNotes, note => note == firstNote));

        NoteReadingSession.CheckResult retryResult = session.Check(
            firstNote.Pitch,
            TimeSpan.FromMilliseconds(500));

        Assert.True(retryResult.DidAdvance);
    }

    [Fact]
    public void Check_PitchHoldAndRhythmWrongPitchBeforeNonzeroFirstOnset_DoesNotMoveAnchor()
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 1);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 2);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstNote, secondNote]),
            NoteReadingMode.PitchHoldAndRhythm,
            TimeSpan.FromMilliseconds(60));

        session.Check(new Pitch(NoteLetter.G, 0, 4), TimeSpan.FromSeconds(9));
        session.Check(firstNote.Pitch, TimeSpan.FromSeconds(10));
        session.Release(firstNote.Pitch, TimeSpan.FromSeconds(10.5));
        NoteReadingSession.CheckResult result = session.Check(
            secondNote.Pitch,
            TimeSpan.FromSeconds(10.5));

        Assert.Equal(Verdict.Correct, result.Verdict);
    }

    [Fact]
    public void Release_PitchHoldAndRhythmEarlyOnsetAndShortHold_ReportsBothVerdicts()
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstNote, secondNote]),
            NoteReadingMode.PitchHoldAndRhythm,
            TimeSpan.FromMilliseconds(60));
        session.Check(firstNote.Pitch, TimeSpan.FromSeconds(10));
        session.Release(firstNote.Pitch, TimeSpan.FromSeconds(10.5));
        session.Check(secondNote.Pitch, TimeSpan.FromSeconds(10.4));

        NoteReadingSession.ReleaseResult result = session.Release(
            secondNote.Pitch,
            TimeSpan.FromSeconds(10.5));

        Assert.Equal(Verdict.TooShort, result.Verdict);
        Assert.Equal(Verdict.Early, result.OnsetVerdict);
        Assert.Equal(Verdict.TooShort, result.DurationVerdict);
        Assert.Equal(Verdict.TooShort, session.Verdicts[secondNote]);
        Assert.Equal(1, session.WrongAttemptCount);
    }

    [Fact]
    public void CompletedPromptCount_PitchAndHoldLongNote_RemainsPendingUntilRelease()
    {
        var note = CreateNote(
            NoteLetter.C,
            measureIndex: 0,
            beatOffset: 0,
            noteValue: new NoteValue(2));
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([note]),
            NoteReadingMode.PitchAndHold,
            TimeSpan.FromMilliseconds(60));

        session.Check(note.Pitch, TimeSpan.Zero);

        Assert.Equal(0, session.CompletedPromptCount);
        Assert.Equal(0, session.FirstTryCorrectCount);

        session.Release(note.Pitch, TimeSpan.FromSeconds(1));

        Assert.Equal(1, session.CompletedPromptCount);
        Assert.Equal(1, session.FirstTryCorrectCount);
        Assert.Equal(100, session.FirstTryAccuracyPercent);
    }

    /// <summary>
    /// The quarter note lasts 500 ms at 120 BPM. A hold may be from half to one and a half times as long, edges included,
    /// and a timed run judges it the same.
    /// </summary>
    [Theory]
    [InlineData(249, Verdict.TooShort)]
    [InlineData(250, Verdict.Correct)]
    [InlineData(750, Verdict.Correct)]
    [InlineData(751, Verdict.TooLong)]
    public void Release_PitchAndHoldAtToleranceBoundary_IsJudgedAsInATimedRun(
        int releaseMilliseconds,
        Verdict expectedVerdict)
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        Score score = CreateScore([note]);
        TimeSpan timingTolerance = TimeSpan.FromMilliseconds(60);
        TimeSpan releaseTime = TimeSpan.FromMilliseconds(releaseMilliseconds);
        var session = new NoteReadingSession();
        session.Reset(score, NoteReadingMode.PitchAndHold, timingTolerance);
        session.Check(note.Pitch, TimeSpan.Zero);

        NoteReadingSession.ReleaseResult result = session.Release(note.Pitch, releaseTime);
        GradingResult timedResult = Grader.Grade(
            [new ScoreEvent(note.Pitch, 0, 1, Staff.Treble, [note])],
            score.Tempo,
            [new PerformedNote { Pitch = note.Pitch, StartTime = TimeSpan.Zero, ReleaseTime = releaseTime }],
            TimeSpan.Zero,
            TimeSpan.FromSeconds(2),
            GradingOptions.ForMode(NoteReadingMode.PitchAndHold, timingTolerance));

        Assert.Equal(expectedVerdict, result.Verdict);
        Assert.Equal(expectedVerdict, Assert.Single(timedResult.Events).Verdict);
    }

    [Theory]
    [InlineData(3, Verdict.Correct)]
    [InlineData(2, Verdict.TooShort)]
    [InlineData(122, Verdict.Correct)]
    [InlineData(123, Verdict.TooLong)]
    public void Release_PitchAndHoldVeryShortNote_NeverGetsWindowBelowOnsetTolerance(
        int releaseMilliseconds,
        Verdict expectedVerdict)
    {
        // A thirty-second note lasts 62.5 ms at 120 BPM; half of that is only about 31 ms, so the 60 ms floor applies.
        var note = CreateNote(
            NoteLetter.C,
            measureIndex: 0,
            beatOffset: 0,
            noteValue: new NoteValue(32));
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([note]),
            NoteReadingMode.PitchAndHold,
            TimeSpan.FromMilliseconds(60));
        session.Check(note.Pitch, TimeSpan.Zero);

        NoteReadingSession.ReleaseResult result = session.Release(
            note.Pitch,
            TimeSpan.FromMilliseconds(releaseMilliseconds));

        Assert.Equal(expectedVerdict, result.Verdict);
    }

    [Fact]
    public void Check_PitchHoldAndRhythmOnsetNearProportionalWindow_StillUsesOnsetTolerance()
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstNote, secondNote]),
            NoteReadingMode.PitchHoldAndRhythm,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));
        session.Check(firstNote.Pitch, TimeSpan.FromSeconds(10));
        session.Release(firstNote.Pitch, TimeSpan.FromMilliseconds(10_500));

        NoteReadingSession.CheckResult result = session.Check(
            secondNote.Pitch,
            TimeSpan.FromMilliseconds(10_600));

        Assert.Equal(Verdict.Late, result.Verdict);
    }

    [Fact]
    public void Release_PitchAndHoldSameOnsetUnison_GradesBothScoreNotesFromOneKey()
    {
        var trebleNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0, Staff.Treble);
        var bassNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0, Staff.Bass);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([trebleNote, bassNote]),
            NoteReadingMode.PitchAndHold,
            TimeSpan.FromMilliseconds(60));

        session.Check(trebleNote.Pitch, TimeSpan.Zero);
        session.Release(trebleNote.Pitch, TimeSpan.FromMilliseconds(500));

        Assert.Equal(Verdict.Correct, session.Verdicts[trebleNote]);
        Assert.Equal(Verdict.Correct, session.Verdicts[bassNote]);
        Assert.True(session.IsComplete);
    }

    /// <summary>
    /// A staccato quarter is written to be let go early, and one under a fermata to be held on: neither release is a mistake,
    /// as neither is in a timed run.
    /// </summary>
    [Theory]
    [InlineData(ScoreArticulation.Staccato, null, 100, Verdict.Correct)]
    [InlineData(ScoreArticulation.Staccato, null, 1200, Verdict.TooLong)]
    [InlineData(null, ScoreFermata.Upright, 3000, Verdict.Correct)]
    [InlineData(null, ScoreFermata.Upright, 100, Verdict.TooShort)]
    [InlineData(null, null, 100, Verdict.TooShort)]
    public void Release_StaccatoOrFermata_JudgesTheHoldAsWritten(
        ScoreArticulation? articulation,
        ScoreFermata? fermata,
        int holdMilliseconds,
        Verdict expectedVerdict)
    {
        ScoreNote note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0) with
        {
            Articulation = articulation,
            Fermata = fermata,
        };
        var session = new NoteReadingSession();
        session.Reset(CreateScore([note]), NoteReadingMode.PitchAndHold, TimeSpan.FromMilliseconds(60));
        session.Check(note.Pitch, TimeSpan.Zero);

        NoteReadingSession.ReleaseResult result = session.Release(note.Pitch, TimeSpan.FromMilliseconds(holdMilliseconds));

        Assert.Equal(expectedVerdict, result.Verdict);
        Assert.Equal(expectedVerdict == Verdict.Correct ? 0 : 1, session.TimingMistakeCount);
    }

    /// <summary>
    /// Grace notes are optional in every mode: their keys, before the beat or just after it, are no mistake and leave the
    /// prompts as they are, and a run without them is as complete.
    /// </summary>
    [Theory]
    [InlineData(NoteReadingMode.PitchAndOrder, true)]
    [InlineData(NoteReadingMode.PitchAndOrder, false)]
    [InlineData(NoteReadingMode.PitchAndHold, true)]
    [InlineData(NoteReadingMode.PitchAndHoldWithCursor, true)]
    [InlineData(NoteReadingMode.PitchHoldAndRhythm, true)]
    [InlineData(NoteReadingMode.PitchHoldAndRhythm, false)]
    public void Check_GraceNotesPlayedOrSkipped_CountOnlyTheMainNotes(NoteReadingMode mode, bool arePlayed)
    {
        var graceKey = new Pitch(NoteLetter.E, 0, 4);
        var lastGraceKey = new Pitch(NoteLetter.F, 0, 4);
        var first = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var second = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        Score score = CreateScore([first, second]);
        score = score with
        {
            Measures =
            [
                score.Measures[0] with
                {
                    GraceNotes =
                    [
                        new ScoreGraceNote(graceKey, new NoteValue(8), 1, Staff.Treble, HasSlash: true),
                        new ScoreGraceNote(lastGraceKey, new NoteValue(8), 4, Staff.Treble),
                    ],
                },
            ],
        };
        var session = new NoteReadingSession();
        session.Reset(score, mode, TimeSpan.FromMilliseconds(60));

        void PlayGraceNote(Pitch key, double milliseconds)
        {
            if (!arePlayed)
            {
                return;
            }

            NoteReadingSession.CheckResult result = session.Check(key, TimeSpan.FromMilliseconds(milliseconds));
            Assert.True(result.IsGraceNote);
            Assert.Null(result.Verdict);
            Assert.False(session.Release(key, TimeSpan.FromMilliseconds(milliseconds + 60)).WasTracked);
        }

        session.Check(first.Pitch, TimeSpan.Zero);
        PlayGraceNote(graceKey, 400);
        session.Release(first.Pitch, TimeSpan.FromMilliseconds(480));
        session.Check(second.Pitch, TimeSpan.FromMilliseconds(500));
        PlayGraceNote(graceKey, 520);
        PlayGraceNote(lastGraceKey, 900);
        session.Release(second.Pitch, TimeSpan.FromMilliseconds(1000));

        Assert.True(session.IsComplete);
        Assert.Equal((2, 2, 0), (session.PromptCount, session.FirstTryCorrectCount, session.WrongAttemptCount));
        Assert.Equal([Verdict.Correct, Verdict.Correct], [session.Verdicts[first], session.Verdicts[second]]);
    }

    [Fact]
    public void Check_GraceNoteOfAnotherBeat_IsAWrongKey()
    {
        var graceKey = new Pitch(NoteLetter.E, 0, 4);
        Score score = CreateScore(
            [CreateNote(NoteLetter.C, 0, 0), CreateNote(NoteLetter.D, 0, 1), CreateNote(NoteLetter.C, 0, 2)]);
        score = score with
        {
            Measures =
            [
                score.Measures[0] with
                {
                    GraceNotes = [new ScoreGraceNote(graceKey, new NoteValue(8), 2, Staff.Treble, HasSlash: true)],
                },
            ],
        };
        var session = new NoteReadingSession();
        session.Reset(score);

        NoteReadingSession.CheckResult result = session.Check(graceKey);

        Assert.False(result.IsGraceNote);
        Assert.Equal(Verdict.WrongPitch, result.Verdict);
        Assert.Equal(1, session.WrongAttemptCount);
    }

    [Fact]
    public void Reset_ActiveHoldAndRhythmAnchor_ClearsModeProgress()
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        Score score = CreateScore([firstNote, secondNote]);
        var session = new NoteReadingSession();
        session.Reset(
            score,
            NoteReadingMode.PitchHoldAndRhythm,
            TimeSpan.FromMilliseconds(60));
        session.Check(firstNote.Pitch, TimeSpan.FromSeconds(10));

        session.Reset(score, NoteReadingMode.Off, TimeSpan.FromMilliseconds(60));

        Assert.Empty(session.ExpectedNotes);
        Assert.Empty(session.Verdicts);
        Assert.Equal(0, session.PromptCount);
        Assert.True(session.IsComplete);
    }

    [Fact]
    public void Check_WrongPitchDuringFinalHold_RecordsMistakeAgainstPendingPrompt()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([note]),
            NoteReadingMode.PitchAndHold,
            TimeSpan.FromMilliseconds(60));
        session.Check(note.Pitch, TimeSpan.Zero);

        NoteReadingSession.CheckResult wrongResult = session.Check(
            new Pitch(NoteLetter.D, 0, 4),
            TimeSpan.FromMilliseconds(250));
        session.Release(note.Pitch, TimeSpan.FromMilliseconds(500));

        Assert.Equal(Verdict.WrongPitch, wrongResult.Verdict);
        Assert.Equal(1, session.WrongAttemptCount);
        Assert.Equal(0, session.FirstTryCorrectCount);
    }

    [Fact]
    public void Release_PitchAndHoldOverlappingSamePitchVoices_UsesOneCombinedHold()
    {
        var bassNote = CreateNote(
            NoteLetter.C,
            measureIndex: 0,
            beatOffset: 0,
            Staff.Bass,
            new NoteValue(2));
        var trebleNote = CreateNote(
            NoteLetter.C,
            measureIndex: 0,
            beatOffset: 1,
            Staff.Treble,
            new NoteValue(4));
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([bassNote, trebleNote]),
            NoteReadingMode.PitchAndHold,
            TimeSpan.FromMilliseconds(60));

        NoteReadingSession.CheckResult checkResult = session.Check(bassNote.Pitch, TimeSpan.Zero);
        NoteReadingSession.ReleaseResult releaseResult = session.Release(
            bassNote.Pitch,
            TimeSpan.FromSeconds(1));

        Assert.True(checkResult.DidAdvance);
        Assert.Equal(1, session.PromptCount);
        Assert.Equal(Verdict.Correct, releaseResult.Verdict);
        Assert.Equal(Verdict.Correct, session.Verdicts[bassNote]);
        Assert.Equal(Verdict.Correct, session.Verdicts[trebleNote]);
    }

    [Fact]
    public void Check_PitchHoldAndRhythmFirstChordMember_AnchorsAMemberTooFarBehind()
    {
        var firstChordNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondChordNote = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstChordNote, secondChordNote]),
            NoteReadingMode.PitchHoldAndRhythm,
            TimeSpan.FromMilliseconds(60));

        session.Check(firstChordNote.Pitch, TimeSpan.FromSeconds(10));
        NoteReadingSession.CheckResult result = session.Check(
            secondChordNote.Pitch,
            TimeSpan.FromSeconds(10.2));

        Assert.True(result.DidAdvance);
        Assert.Equal(Verdict.Late, result.Verdict);
    }

    [Fact]
    public void Reset_ChordOnsetsWithinToleranceBoundary_FormOneStepRequiringBothPitches()
    {
        var lowerChordNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var upperChordNote = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 1e-9);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([lowerChordNote, upperChordNote]));

        Assert.Equal(1, session.PromptCount);

        NoteReadingSession.CheckResult firstResult = session.Check(upperChordNote.Pitch);
        Assert.True(firstResult.IsCorrect);
        Assert.False(firstResult.DidAdvance);

        NoteReadingSession.CheckResult secondResult = session.Check(lowerChordNote.Pitch);
        Assert.True(secondResult.DidAdvance);
        Assert.True(secondResult.IsComplete);
    }

    [Fact]
    public void Reset_OnsetsBeyondToleranceBoundary_FormSeparateSequentialSteps()
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 2e-9);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([firstNote, secondNote]));

        Assert.Equal(2, session.PromptCount);

        NoteReadingSession.CheckResult firstResult = session.Check(firstNote.Pitch);
        Assert.True(firstResult.DidAdvance);
        Assert.False(firstResult.IsComplete);
        Assert.Equal(2e-9, session.CurrentOnsetBeats);

        NoteReadingSession.CheckResult secondResult = session.Check(secondNote.Pitch);
        Assert.True(secondResult.DidAdvance);
        Assert.True(secondResult.IsComplete);
    }

    [Fact]
    public void Reset_HoldModeSamePitchSecondOnsetEqualsFirstEnd_RemainsSeparateSteps()
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstNote, secondNote]),
            NoteReadingMode.PitchAndHold,
            TimeSpan.FromMilliseconds(60));

        Assert.Equal(2, session.PromptCount);

        session.Check(firstNote.Pitch, TimeSpan.Zero);
        NoteReadingSession.ReleaseResult firstRelease = session.Release(
            firstNote.Pitch,
            TimeSpan.FromMilliseconds(500));
        Assert.Equal(Verdict.Correct, firstRelease.Verdict);

        NoteReadingSession.CheckResult secondCheck = session.Check(
            secondNote.Pitch,
            TimeSpan.FromMilliseconds(500));
        Assert.True(secondCheck.IsCorrect);
        Assert.True(secondCheck.DidAdvance);
    }

    [Fact]
    public void Reset_CompoundMeterDottedAndTupletNoteValues_GradesEachPromptInOrder()
    {
        var dottedQuarterNote = CreateNote(
            NoteLetter.C,
            measureIndex: 0,
            beatOffset: 0,
            noteValue: new NoteValue(4, dots: 1));
        var tripletEighthNote = CreateNote(
            NoteLetter.D,
            measureIndex: 0,
            beatOffset: 3,
            noteValue: new NoteValue(8, tupletActualNotes: 3, tupletNormalNotes: 2));
        var followingEighthNote = CreateNote(
            NoteLetter.E,
            measureIndex: 0,
            beatOffset: 3 + (2.0 / 3.0));
        var score = new Score(
            "test",
            new TimeSignature(6, new NoteValue(8)),
            new Tempo(120),
            0,
            [new ScoreMeasure([dottedQuarterNote, tripletEighthNote, followingEighthNote], [])]);
        var session = new NoteReadingSession();
        session.Reset(score);

        Assert.Equal(3, session.PromptCount);

        session.Check(dottedQuarterNote.Pitch);
        session.Check(tripletEighthNote.Pitch);
        NoteReadingSession.CheckResult finalResult = session.Check(followingEighthNote.Pitch);

        Assert.True(finalResult.DidAdvance);
        Assert.True(finalResult.IsComplete);
    }

    [Fact]
    public void Reset_InvalidNoteReadingMode_ThrowsArgumentOutOfRangeException()
    {
        var session = new NoteReadingSession();
        Score score = CreateScore([CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0)]);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => session.Reset(score, (NoteReadingMode)999, TimeSpan.FromMilliseconds(60)));
    }

    [Fact]
    public void Reset_NegativeTimingTolerance_ThrowsArgumentOutOfRangeException()
    {
        var session = new NoteReadingSession();
        Score score = CreateScore([CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0)]);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => session.Reset(score, NoteReadingMode.PitchAndOrder, TimeSpan.FromMilliseconds(-1)));
    }

    [Fact]
    public void Reset_NullScore_ProducesEmptyCompletedSession()
    {
        var session = new NoteReadingSession();

        session.Reset(null);

        Assert.Equal(0, session.PromptCount);
        Assert.True(session.IsComplete);
        Assert.Empty(session.ExpectedNotes);
        Assert.Empty(session.Verdicts);
    }

    [Fact]
    public void Reset_EmptyScore_ProducesEmptyCompletedSession()
    {
        var session = new NoteReadingSession();
        var emptyScore = new Score("test", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0, []);

        session.Reset(emptyScore);

        Assert.Equal(0, session.PromptCount);
        Assert.True(session.IsComplete);
        Assert.Empty(session.ExpectedNotes);
    }

    [Fact]
    public void Check_AfterSequenceComplete_ReturnsIncompleteResultWithoutRecordingMistake()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([note]));
        session.Check(note.Pitch);
        int wrongAttemptsBeforeExtraInput = session.WrongAttemptCount;

        NoteReadingSession.CheckResult result = session.Check(new Pitch(NoteLetter.D, 0, 4));

        Assert.False(result.IsCorrect);
        Assert.False(result.DidAdvance);
        Assert.True(result.IsComplete);
        Assert.Equal(wrongAttemptsBeforeExtraInput, session.WrongAttemptCount);
    }

    [Theory]
    [InlineData(NoteReadingMode.PitchAndOrder)]
    [InlineData(NoteReadingMode.PitchAndHold)]
    public void Release_UnknownPitch_ReturnsNotTrackedWithoutThrowing(NoteReadingMode mode)
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([note]),
            mode,
            TimeSpan.FromMilliseconds(60));

        NoteReadingSession.ReleaseResult result = session.Release(
            new Pitch(NoteLetter.D, 0, 4),
            TimeSpan.FromMilliseconds(100));

        Assert.False(result.WasTracked);
        Assert.Null(result.Verdict);
    }

    [Fact]
    public void ReleaseAll_NoTrackedNotes_DoesNotThrowOrChangeState()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([note]));

        session.ReleaseAll();

        Assert.Empty(session.Verdicts);
        Assert.Equal(note, Assert.Single(session.ExpectedNotes));
    }

    [Fact]
    public void ReleaseAll_CalledTwiceAfterHoldAlreadyReleased_IsIdempotent()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([note]),
            NoteReadingMode.PitchAndHold,
            TimeSpan.FromMilliseconds(60));
        session.Check(note.Pitch, TimeSpan.Zero);
        session.ReleaseAll(TimeSpan.FromMilliseconds(500));

        session.ReleaseAll(TimeSpan.FromMilliseconds(600));

        Assert.True(session.IsComplete);
        Assert.Equal(Verdict.Correct, session.Verdicts[note]);
    }

    [Fact]
    public void Check_WrongPitchWithinChordThenCorrect_RecordsMistakeAndCompletesChord()
    {
        var lowerChordNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var upperChordNote = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([lowerChordNote, upperChordNote]));

        NoteReadingSession.CheckResult wrongResult = session.Check(new Pitch(NoteLetter.D, 0, 4));
        Assert.Equal(Verdict.WrongPitch, wrongResult.Verdict);

        session.Check(lowerChordNote.Pitch);
        NoteReadingSession.CheckResult finalResult = session.Check(upperChordNote.Pitch);

        Assert.True(finalResult.DidAdvance);
        Assert.True(finalResult.IsComplete);
        Assert.Equal(1, session.WrongAttemptCount);
        Assert.Equal(0, session.FirstTryCorrectCount);
    }

    [Fact]
    public void PromptResults_SingleNoteCorrectFirstTry_PublishesCompletedFirstTryResult()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession(new FakeTimeProvider());
        session.Reset(CreateScore([note]));

        session.Check(note.Pitch);

        NoteReadingPromptResult result = Assert.Single(session.PromptResults);
        Assert.Equal(0, result.PromptIndex);
        Assert.Equal(0, result.OnsetBeats);
        Assert.Equal(note, Assert.Single(result.ExpectedSourceNotes));
        Assert.Equal(note.Pitch, Assert.Single(result.ExpectedPitches));
        Assert.Empty(result.WrongPlayedPitches);
        Assert.Equal(0, result.WrongAttemptCount);
        Assert.True(result.IsFirstTryCorrect);
        Assert.True(result.IsComplete);
        Assert.NotNull(result.CompletedAt);
    }

    [Fact]
    public void PromptResults_WrongThenCorrectPitch_RecordsWrongPlayedPitchAndFirstTryFailure()
    {
        var expectedNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession(new FakeTimeProvider());
        session.Reset(CreateScore([expectedNote]));
        var wrongPitch = new Pitch(NoteLetter.D, 0, 4);

        session.Check(wrongPitch);
        session.Check(expectedNote.Pitch);

        NoteReadingPromptResult result = Assert.Single(session.PromptResults);
        Assert.Equal(wrongPitch, Assert.Single(result.WrongPlayedPitches));
        Assert.Equal(1, result.WrongAttemptCount);
        Assert.False(result.IsFirstTryCorrect);
        Assert.True(result.IsComplete);
    }

    [Fact]
    public void PromptResults_ChordPrompt_ExposesBothExpectedSourceNotesAndPitches()
    {
        var lowerChordNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var upperChordNote = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([lowerChordNote, upperChordNote]));

        session.Check(upperChordNote.Pitch);
        session.Check(lowerChordNote.Pitch);

        NoteReadingPromptResult result = Assert.Single(session.PromptResults);
        Assert.Equal(2, result.ExpectedSourceNotes.Length);
        Assert.Contains(lowerChordNote, result.ExpectedSourceNotes);
        Assert.Contains(upperChordNote, result.ExpectedSourceNotes);
        Assert.Equal(2, result.ExpectedPitches.Length);
        Assert.True(result.IsComplete);
    }

    [Fact]
    public void PromptResults_TiedNotes_ExpectedSourceNotesIncludesBothTiedScoreNotes()
    {
        var firstNote = CreateNote(
            NoteLetter.C,
            measureIndex: 0,
            beatOffset: 0,
            noteValue: new NoteValue(4),
            tiesToNext: true);
        var tiedNote = CreateNote(
            NoteLetter.C,
            measureIndex: 0,
            beatOffset: 1,
            noteValue: new NoteValue(4));
        var session = new NoteReadingSession();
        session.Reset(CreateScore([firstNote, tiedNote]));

        session.Check(firstNote.Pitch);

        NoteReadingPromptResult result = Assert.Single(session.PromptResults);
        Assert.Equal(2, result.ExpectedSourceNotes.Length);
        Assert.Contains(firstNote, result.ExpectedSourceNotes);
        Assert.Contains(tiedNote, result.ExpectedSourceNotes);
    }

    [Fact]
    public void PromptResults_HoldModeDurationMistake_RecordsWrongAttemptWithoutWrongPitch()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([note]),
            NoteReadingMode.PitchAndHold,
            TimeSpan.FromMilliseconds(60));

        session.Check(note.Pitch, TimeSpan.Zero);
        session.Release(note.Pitch, TimeSpan.FromMilliseconds(800));

        NoteReadingPromptResult result = Assert.Single(session.PromptResults);
        Assert.Equal(1, result.WrongAttemptCount);
        Assert.Empty(result.WrongPlayedPitches);
        Assert.False(result.IsFirstTryCorrect);
        Assert.True(result.IsComplete);
    }

    [Fact]
    public void PromptResults_WrongAttemptOnInProgressPrompt_PublishesIncompleteResult()
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([firstNote, secondNote]));

        session.Check(new Pitch(NoteLetter.G, 0, 4));

        NoteReadingPromptResult result = Assert.Single(session.PromptResults);
        Assert.Equal(0, result.PromptIndex);
        Assert.False(result.IsComplete);
        Assert.Null(result.CompletedAt);
        Assert.Equal(1, result.WrongAttemptCount);
    }

    [Fact]
    public void PromptResults_PublishedResult_CannotBeMutatedByCaller()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([note]));
        session.Check(note.Pitch);

        NoteReadingPromptResult result = Assert.Single(session.PromptResults);
        int originalCount = result.ExpectedSourceNotes.Length;
        ImmutableArray<ScoreNote> mutationAttempt = result.ExpectedSourceNotes.Add(
            CreateNote(NoteLetter.G, measureIndex: 0, beatOffset: 2));

        Assert.Equal(originalCount, result.ExpectedSourceNotes.Length);
        Assert.NotEqual(originalCount, mutationAttempt.Length);
    }

    [Fact]
    public void ElapsedTime_BeforeFirstAttempt_RemainsZeroDespiteTimePassing()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var timeProvider = new FakeTimeProvider();
        var session = new NoteReadingSession(timeProvider);
        session.Reset(CreateScore([note]));

        timeProvider.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal(TimeSpan.Zero, session.ElapsedTime);
    }

    [Fact]
    public void ElapsedTime_MeasuredFromFirstAttemptNotFromReset()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var timeProvider = new FakeTimeProvider();
        var session = new NoteReadingSession(timeProvider);
        session.Reset(CreateScore([note]));
        timeProvider.Advance(TimeSpan.FromSeconds(10));

        session.Check(new Pitch(NoteLetter.D, 0, 4));
        timeProvider.Advance(TimeSpan.FromSeconds(2));
        session.Check(note.Pitch);

        Assert.Equal(TimeSpan.FromSeconds(2), session.ElapsedTime);
    }

    [Fact]
    public void ElapsedTime_AfterRetryReset_StartsFromZeroAgain()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        Score score = CreateScore([note]);
        var timeProvider = new FakeTimeProvider();
        var session = new NoteReadingSession(timeProvider);
        session.Reset(score);
        session.Check(note.Pitch);
        timeProvider.Advance(TimeSpan.FromSeconds(5));

        session.Reset(score);

        Assert.Equal(TimeSpan.Zero, session.ElapsedTime);
    }

    [Theory]
    [InlineData(9939, Verdict.Early)]
    [InlineData(9940, Verdict.Correct)]
    [InlineData(10060, Verdict.Correct)]
    [InlineData(10061, Verdict.Late)]
    public void Reset_ExplicitAnchorAtToleranceBoundary_ClassifiesInclusively(
        int eventTimeMilliseconds,
        Verdict expectedVerdict)
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([note]),
            NoteReadingMode.PitchHoldAndRhythm,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));

        NoteReadingSession.CheckResult result = session.Check(
            note.Pitch,
            TimeSpan.FromMilliseconds(eventTimeMilliseconds));

        Assert.Equal(expectedVerdict, result.Verdict);
    }

    [Fact]
    public void Reset_ExplicitAnchorWithNonzeroFirstScoreOnset_GradesAgainstAnchorPlusOnsetOffset()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 2);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([note]),
            NoteReadingMode.PitchHoldAndRhythm,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));

        // Score onset is beat 2; at 120 BPM (500 ms/beat) the expected onset is 10s + 1s = 11s.
        NoteReadingSession.CheckResult onTimeResult = session.Check(note.Pitch, TimeSpan.FromSeconds(11));

        Assert.Equal(Verdict.Correct, onTimeResult.Verdict);
    }

    [Fact]
    public void Reset_ExplicitAnchorInCompoundMeter_GradesAgainstEighthNoteBeatUnit()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 3);
        Score score = new(
            "test",
            new TimeSignature(6, new NoteValue(8)),
            new Tempo(120),
            0,
            [new ScoreMeasure([note], [])]);
        var session = new NoteReadingSession();
        session.Reset(
            score,
            NoteReadingMode.PitchHoldAndRhythm,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));

        // Beat unit is the eighth note; onset beat 3 at 120 (eighth notes)/minute = 500 ms each, so 1.5s after anchor.
        NoteReadingSession.CheckResult onTimeResult = session.Check(note.Pitch, TimeSpan.FromSeconds(11.5));

        Assert.Equal(Verdict.Correct, onTimeResult.Verdict);
    }

    [Fact]
    public void Reset_WithoutExplicitAnchor_PreservesLazyAnchoringForFirstOnset()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([note]),
            NoteReadingMode.PitchHoldAndRhythm,
            TimeSpan.FromMilliseconds(60));

        // With no explicit anchor, the first played event always establishes the anchor and grades on-time,
        // regardless of when it's played.
        NoteReadingSession.CheckResult result = session.Check(note.Pitch, TimeSpan.FromSeconds(37));

        Assert.Equal(Verdict.Correct, result.Verdict);
    }

    [Fact]
    public void RhythmAnchor_WithoutExplicitAnchor_IsUnsetUntilTheFirstCorrectNoteThenIsBeatZeroOfThatNote()
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 1);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 2);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstNote, secondNote]),
            NoteReadingMode.PitchAndRhythm,
            TimeSpan.FromMilliseconds(60));
        Assert.Null(session.RhythmAnchor);

        session.Check(new Pitch(NoteLetter.G, 0, 4), TimeSpan.FromSeconds(9));
        Assert.Null(session.RhythmAnchor);

        session.Check(firstNote.Pitch, TimeSpan.FromSeconds(10));

        // The first note sits one beat into the score, so beat zero is one beat (500 ms at 120 BPM) before it.
        Assert.Equal(TimeSpan.FromSeconds(9.5), session.RhythmAnchor);
    }

    /// <summary>The learner started the metronome first: the first key is graded against its beat closest to the key.</summary>
    [Theory]
    [InlineData(12.05, 12, Verdict.Correct)]
    [InlineData(11.8, 12, Verdict.Early)]
    [InlineData(12.2, 12, Verdict.Late)]
    public void Check_FirstKeyWithARunningClick_CountsFromTheClickNearestToIt(double key, double beatOfTheKey, Verdict expected)
    {
        ScoreNote wrong = CreateNote(NoteLetter.G, measureIndex: 0, beatOffset: 0);
        ScoreNote firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 1);
        ScoreNote secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 2);
        Score score = CreateScore([firstNote, secondNote]);
        var click = new MetronomeGrid(TimeSpan.FromSeconds(10), score.Tempo, score.TimeSignature);
        var session = new NoteReadingSession();
        session.Reset(score, NoteReadingMode.PitchAndRhythm, TimeSpan.FromMilliseconds(60));
        session.Check(wrong.Pitch, TimeSpan.FromSeconds(11.3), click);
        Assert.Null(session.RhythmAnchor);

        NoteReadingSession.CheckResult first = session.Check(firstNote.Pitch, TimeSpan.FromSeconds(key), click);
        NoteReadingSession.CheckResult second = session.Check(secondNote.Pitch, TimeSpan.FromSeconds(beatOfTheKey + 0.5), click);

        // The note is on beat 2, half a second after the beat the run counts from.
        Assert.Equal(TimeSpan.FromSeconds(beatOfTheKey - 0.5), session.RhythmAnchor);
        Assert.Equal((expected, Verdict.Correct), (first.Verdict, second.Verdict));
    }

    /// <summary>They count from the first key too, for their click, but where a key lands is no mistake: only its hold is timed.</summary>
    [Theory]
    [InlineData(NoteReadingMode.PitchAndHold)]
    [InlineData(NoteReadingMode.PitchAndHoldWithCursor)]
    public void Check_HoldModeWithARunningClick_CountsFromTheClickNearestToTheFirstKeyAndGradesNoOnset(NoteReadingMode mode)
    {
        ScoreNote wrong = CreateNote(NoteLetter.G, measureIndex: 0, beatOffset: 0);
        ScoreNote firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 1);
        ScoreNote secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 2);
        Score score = CreateScore([firstNote, secondNote]);
        var click = new MetronomeGrid(TimeSpan.FromSeconds(10), score.Tempo, score.TimeSignature);
        var session = new NoteReadingSession();
        session.Reset(score, mode, TimeSpan.FromMilliseconds(60));
        session.Check(wrong.Pitch, TimeSpan.FromSeconds(11.3), click);
        Assert.Null(session.RhythmAnchor);

        foreach ((ScoreNote note, double key) in new[] { (firstNote, 11.8), (secondNote, 13.7) })
        {
            Assert.Equal(Verdict.Correct, session.Check(note.Pitch, TimeSpan.FromSeconds(key), click).Verdict);
            Assert.Equal(Verdict.Correct, session.Release(note.Pitch, TimeSpan.FromSeconds(key + 0.5)).Verdict);
        }

        Assert.Equal(TimeSpan.FromSeconds(11.5), session.RhythmAnchor);
        Assert.Equal(0, session.TimingMistakeCount);
        Assert.All(session.PromptResults, result => Assert.Null(result.OnsetDeviation));
    }

    [Fact]
    public void RhythmAnchor_WithExplicitAnchor_IsThatAnchor()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([note]),
            NoteReadingMode.PitchAndRhythm,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));

        Assert.Equal(TimeSpan.FromSeconds(10), session.RhythmAnchor);
    }

    [Fact]
    public void RhythmAnchor_AfterAResetWithoutAnAnchor_IsUnsetAgain()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        Score score = CreateScore([note]);
        var session = new NoteReadingSession();
        session.Reset(score, NoteReadingMode.PitchAndRhythm, TimeSpan.FromMilliseconds(60));
        session.Check(note.Pitch, TimeSpan.FromSeconds(10));

        session.Reset(score, NoteReadingMode.PitchAndRhythm, TimeSpan.FromMilliseconds(60));

        Assert.Null(session.RhythmAnchor);
    }

    [Fact]
    public void Reset_CalledAgainWithoutExplicitAnchor_ClearsPreviousExplicitAnchor()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        Score score = CreateScore([note]);
        var session = new NoteReadingSession();
        session.Reset(
            score,
            NoteReadingMode.PitchHoldAndRhythm,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));

        session.Reset(score, NoteReadingMode.PitchHoldAndRhythm, TimeSpan.FromMilliseconds(60));
        NoteReadingSession.CheckResult result = session.Check(note.Pitch, TimeSpan.FromSeconds(999));

        Assert.Equal(Verdict.Correct, result.Verdict);
    }

    [Fact]
    public void Check_PitchOnlyMode_LeavesTimingOutcomesNull()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([note]));

        session.Check(note.Pitch, TimeSpan.FromSeconds(3));

        NoteReadingPromptResult result = Assert.Single(session.PromptResults);
        Assert.True(result.IsPitchFirstTryCorrect);
        Assert.True(result.IsFirstTryCorrect);
        Assert.Null(result.OnsetVerdict);
        Assert.Null(result.DurationVerdict);
        Assert.Null(result.OnsetDeviation);
        Assert.Equal(0, session.PitchMistakeCount);
        Assert.Equal(0, session.TimingMistakeCount);
    }

    [Fact]
    public void Check_WrongThenCorrectPitchOnTime_RecordsPitchMistakeButCorrectOnset()
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstNote, secondNote]),
            NoteReadingMode.PitchHoldAndRhythm,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));
        session.Check(firstNote.Pitch, TimeSpan.FromSeconds(10));
        session.Release(firstNote.Pitch, TimeSpan.FromSeconds(10.5));

        session.Check(new Pitch(NoteLetter.G, 0, 4), TimeSpan.FromSeconds(10.45));
        session.Check(secondNote.Pitch, TimeSpan.FromSeconds(10.5));
        session.Release(secondNote.Pitch, TimeSpan.FromSeconds(11));

        NoteReadingPromptResult result = session.PromptResults[1];
        Assert.False(result.IsPitchFirstTryCorrect);
        Assert.False(result.IsFirstTryCorrect);
        Assert.Equal(Verdict.Correct, result.OnsetVerdict);
        Assert.Equal(TimeSpan.Zero, result.OnsetDeviation);
        Assert.Equal(1, session.PitchMistakeCount);
        Assert.Equal(0, session.TimingMistakeCount);
        Assert.Equal(session.WrongAttemptCount, session.PitchMistakeCount + session.TimingMistakeCount);
    }

    [Fact]
    public void Check_RightPitchLate_KeepsPitchCorrectAndRecordsLateOnset()
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstNote, secondNote]),
            NoteReadingMode.PitchHoldAndRhythm,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));
        session.Check(firstNote.Pitch, TimeSpan.FromSeconds(10));
        session.Release(firstNote.Pitch, TimeSpan.FromSeconds(10.5));

        session.Check(secondNote.Pitch, TimeSpan.FromMilliseconds(10_585));
        session.Release(secondNote.Pitch, TimeSpan.FromMilliseconds(11_085));

        NoteReadingPromptResult result = session.PromptResults[1];
        Assert.True(result.IsPitchFirstTryCorrect);
        Assert.False(result.IsFirstTryCorrect);
        Assert.Equal(Verdict.Late, result.OnsetVerdict);
        Assert.Equal(TimeSpan.FromMilliseconds(85), result.OnsetDeviation);
        Assert.Equal(Verdict.Correct, result.DurationVerdict);
        Assert.Equal(0, session.PitchMistakeCount);
        Assert.Equal(1, session.TimingMistakeCount);
        Assert.Equal(session.WrongAttemptCount, session.PitchMistakeCount + session.TimingMistakeCount);
    }

    [Fact]
    public void Release_PitchAndHoldNoteLiftedTooSoon_RecordsDurationOnly()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([note]),
            NoteReadingMode.PitchAndHold,
            TimeSpan.FromMilliseconds(60));
        session.Check(note.Pitch, TimeSpan.FromSeconds(1));

        NoteReadingPromptResult beforeRelease = Assert.Single(session.PromptResults);
        Assert.Null(beforeRelease.OnsetVerdict);
        Assert.Null(beforeRelease.DurationVerdict);

        session.Release(note.Pitch, TimeSpan.FromSeconds(1.2));

        NoteReadingPromptResult result = Assert.Single(session.PromptResults);
        Assert.True(result.IsPitchFirstTryCorrect);
        Assert.False(result.IsFirstTryCorrect);
        Assert.Null(result.OnsetVerdict);
        Assert.Null(result.OnsetDeviation);
        Assert.Equal(Verdict.TooShort, result.DurationVerdict);
        Assert.Equal(0, session.PitchMistakeCount);
        Assert.Equal(1, session.TimingMistakeCount);
    }

    [Fact]
    public void Release_PitchHoldAndRhythmEarlyAndShort_CountsOneTimingMistakePerAttempt()
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstNote, secondNote]),
            NoteReadingMode.PitchHoldAndRhythm,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));
        session.Check(firstNote.Pitch, TimeSpan.FromSeconds(10));
        session.Release(firstNote.Pitch, TimeSpan.FromSeconds(10.5));
        session.Check(secondNote.Pitch, TimeSpan.FromSeconds(10.4));
        session.Release(secondNote.Pitch, TimeSpan.FromSeconds(10.5));

        NoteReadingPromptResult result = session.PromptResults[1];
        Assert.Equal(Verdict.Early, result.OnsetVerdict);
        Assert.Equal(TimeSpan.FromMilliseconds(-100), result.OnsetDeviation);
        Assert.Equal(Verdict.TooShort, result.DurationVerdict);
        Assert.True(result.IsPitchFirstTryCorrect);
        Assert.Equal(1, session.TimingMistakeCount);
    }

    [Fact]
    public void Check_RhythmChordWithLateMember_ReportsWorstOnsetOfTheChord()
    {
        var lowerNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var upperNote = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([lowerNote, upperNote]),
            NoteReadingMode.PitchHoldAndRhythm,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));

        session.Check(lowerNote.Pitch, TimeSpan.FromMilliseconds(10_010));
        session.Check(upperNote.Pitch, TimeSpan.FromMilliseconds(10_170));
        session.Release(lowerNote.Pitch, TimeSpan.FromSeconds(10.5));
        session.Release(upperNote.Pitch, TimeSpan.FromSeconds(10.5));

        NoteReadingPromptResult result = Assert.Single(session.PromptResults);
        Assert.Equal(Verdict.Late, result.OnsetVerdict);
        Assert.Equal(TimeSpan.FromMilliseconds(170), result.OnsetDeviation);
        Assert.True(result.IsPitchFirstTryCorrect);
        Assert.Equal(1, session.TimingMistakeCount);
    }

    /// <summary>The fingers never land together: a chord is on time, or late, as a whole, with its first key.</summary>
    [Theory]
    [InlineData(null, 0, Verdict.Correct, 0)]
    [InlineData(10_000, 0, Verdict.Correct, 0)]
    [InlineData(10_000, 50, Verdict.Correct, 0)]
    [InlineData(10_000, 80, Verdict.Late, 1)]
    [InlineData(10_000, -80, Verdict.Early, 1)]
    public void Check_ChordKeysShortlyAfterEachOther_AreGradedAsOneWithTheFirst(
        int? anchorMilliseconds,
        int firstKeyMilliseconds,
        Verdict expectedVerdict,
        int expectedMistakes)
    {
        ScoreNote[] chord =
        [
            CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0),
            CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0),
            CreateNote(NoteLetter.G, measureIndex: 0, beatOffset: 0),
            CreateNote(NoteLetter.B, measureIndex: 0, beatOffset: 0),
        ];
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore(chord),
            NoteReadingMode.PitchAndRhythm,
            TimeSpan.FromMilliseconds(60),
            anchorMilliseconds is { } anchor ? TimeSpan.FromMilliseconds(anchor) : null);

        Assert.All(chord.Index(), item => Assert.Equal(
            expectedVerdict,
            session.Check(item.Item.Pitch, TimeSpan.FromMilliseconds(10_000 + firstKeyMilliseconds + (item.Index * 45))).Verdict));

        NoteReadingPromptResult result = Assert.Single(session.PromptResults);
        Assert.Equal(expectedVerdict, result.OnsetVerdict);
        Assert.Equal(TimeSpan.FromMilliseconds(firstKeyMilliseconds), result.OnsetDeviation);
        Assert.Equal(expectedMistakes, session.TimingMistakeCount);
        Assert.Equal(expectedMistakes, result.WrongAttemptCount);
        Assert.Equal(TimeSpan.FromSeconds(10), session.RhythmAnchor);
    }

    [Fact]
    public void Check_ChordLetGoAndPlayedAgain_IsGradedWhereItIsPlayedAgain()
    {
        var lower = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var upper = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([lower, upper]),
            NoteReadingMode.PitchAndRhythm,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));
        session.Check(lower.Pitch, TimeSpan.FromSeconds(10));
        session.Release(lower.Pitch, TimeSpan.FromMilliseconds(10_050));

        Assert.Equal(Verdict.Late, session.Check(upper.Pitch, TimeSpan.FromMilliseconds(10_100)).Verdict);
        Assert.Equal(Verdict.Late, session.Check(lower.Pitch, TimeSpan.FromMilliseconds(10_140)).Verdict);

        Assert.Equal(1, session.TimingMistakeCount);
    }

    [Fact]
    public void Check_PitchOnlyMode_RecordsResponseTimeFromPreviousAttackToFirstCorrectAttack()
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([firstNote, secondNote]));

        session.Check(firstNote.Pitch, TimeSpan.FromSeconds(5));
        session.Check(new Pitch(NoteLetter.G, 0, 4), TimeSpan.FromSeconds(6));
        session.Check(secondNote.Pitch, TimeSpan.FromSeconds(7.5));

        Assert.Null(session.PromptResults[0].ResponseTime);
        Assert.Equal(TimeSpan.FromSeconds(2.5), session.PromptResults[1].ResponseTime);
    }

    [Fact]
    public void Check_RhythmMode_LeavesResponseTimeNull()
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstNote, secondNote]),
            NoteReadingMode.PitchHoldAndRhythm,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));

        session.Check(firstNote.Pitch, TimeSpan.FromSeconds(10));
        session.Release(firstNote.Pitch, TimeSpan.FromSeconds(10.5));
        session.Check(secondNote.Pitch, TimeSpan.FromSeconds(10.5));

        Assert.All(session.PromptResults, result => Assert.Null(result.ResponseTime));
    }

    [Fact]
    public void Reset_AfterMistakes_ClearsMistakeCounts()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        Score score = CreateScore([note]);
        var session = new NoteReadingSession();
        session.Reset(score);
        session.Check(new Pitch(NoteLetter.D, 0, 4));

        session.Reset(score);

        Assert.Equal(0, session.PitchMistakeCount);
        Assert.Equal(0, session.TimingMistakeCount);
    }

    [Fact]
    public void Check_PitchAndRhythmLateRightPitch_RecordsOnsetVerdictWithoutHoldTracking()
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstNote, secondNote]),
            NoteReadingMode.PitchAndRhythm,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));

        session.Check(firstNote.Pitch, TimeSpan.FromSeconds(10));
        NoteReadingSession.CheckResult late = session.Check(secondNote.Pitch, TimeSpan.FromMilliseconds(10_600));

        Assert.Equal(Verdict.Late, late.Verdict);
        Assert.True(session.IsComplete);
        Assert.Equal(Verdict.Late, session.Verdicts[secondNote]);
        NoteReadingPromptResult result = session.PromptResults[1];
        Assert.True(result.IsPitchFirstTryCorrect);
        Assert.Equal(Verdict.Late, result.OnsetVerdict);
        Assert.Equal(TimeSpan.FromMilliseconds(100), result.OnsetDeviation);
        Assert.Null(result.DurationVerdict);
        Assert.Equal(1, session.TimingMistakeCount);
        Assert.Equal(0, session.PitchMistakeCount);
    }

    [Fact]
    public void Release_PitchAndRhythm_DoesNotTrackHolds()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([note]),
            NoteReadingMode.PitchAndRhythm,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));
        session.Check(note.Pitch, TimeSpan.FromSeconds(10));

        NoteReadingSession.ReleaseResult release = session.Release(note.Pitch, TimeSpan.FromMilliseconds(10_050));

        Assert.False(release.WasTracked);
        Assert.Equal(Verdict.Correct, session.Verdicts[note]);
    }

    [Fact]
    public void Check_PitchAndRhythmWrongKey_IsAPitchMistakeAndOnsetStaysGraded()
    {
        var note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([note]),
            NoteReadingMode.PitchAndRhythm,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));

        NoteReadingSession.CheckResult wrong = session.Check(new Pitch(NoteLetter.E, 0, 4), TimeSpan.FromSeconds(10));
        session.Check(note.Pitch, TimeSpan.FromMilliseconds(10_010));

        Assert.Equal(Verdict.WrongPitch, wrong.Verdict);
        NoteReadingPromptResult result = Assert.Single(session.PromptResults);
        Assert.False(result.IsPitchFirstTryCorrect);
        Assert.Equal(Verdict.Correct, result.OnsetVerdict);
    }

    [Fact]
    public void Release_PitchAndRhythmChordMemberBeforeCompletion_UnmatchesItLikePitchOnly()
    {
        var lower = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var upper = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([lower, upper]),
            NoteReadingMode.PitchAndRhythm,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));
        session.Check(lower.Pitch, TimeSpan.FromSeconds(10));

        session.Release(lower.Pitch, TimeSpan.FromMilliseconds(10_020));

        Assert.Contains(lower, session.ExpectedNotes);
        Assert.False(session.IsComplete);
    }

    [Fact]
    public void Check_RhythmOnlyAnyKey_MatchesTheNextEventAndNeverRecordsAWrongPitch()
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstNote, secondNote]),
            NoteReadingMode.RhythmOnly,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));

        NoteReadingSession.CheckResult first = session.Check(new Pitch(NoteLetter.A, 0, 2), TimeSpan.FromSeconds(10));
        NoteReadingSession.CheckResult second = session.Check(new Pitch(NoteLetter.G, 1, 6), TimeSpan.FromMilliseconds(10_430));

        Assert.True(first.IsCorrect);
        Assert.True(first.DidAdvance);
        Assert.Equal(Verdict.Correct, first.Verdict);
        Assert.True(second.IsCorrect);
        Assert.Equal(Verdict.Early, second.Verdict);
        Assert.True(session.IsComplete);
        Assert.Equal(0, session.PitchMistakeCount);
        Assert.Equal(1, session.TimingMistakeCount);
        Assert.All(session.PromptResults, result =>
        {
            Assert.True(result.IsPitchFirstTryCorrect);
            Assert.Empty(result.WrongPlayedPitches);
            Assert.Null(result.DurationVerdict);
            Assert.Null(result.ResponseTime);
        });
        Assert.Equal(TimeSpan.FromMilliseconds(-70), session.PromptResults[1].OnsetDeviation);
        Assert.Equal(Verdict.Early, session.Verdicts[secondNote]);
    }

    // 120 BPM: a beat (the click pulse) is 500 ms. A key is judged against the pulse nearest to where its note belongs,
    // so its deviation is never more than half a beat, however far it is from the note's place in the score; how many
    // whole beats it moved (against the previous key) is its beat shift. The second note is on beat one, so on the 10 s
    // anchor its own slot is 10 500 ms.
    [Theory]
    [InlineData(10_500, Verdict.Correct, 0, 0)]
    [InlineData(10_740, Verdict.Late, 240, 0)]
    [InlineData(10_760, Verdict.Late, -240, 1)]
    [InlineData(9_900, Verdict.Early, -100, -1)]
    [InlineData(11_500, Verdict.Late, 0, 2)]
    [InlineData(11_650, Verdict.Late, 150, 2)]
    [InlineData(23_200, Verdict.Late, 200, 25)]
    [InlineData(23_300, Verdict.Late, -200, 26)]
    public void Check_RhythmOnlyKey_IsGradedAgainstTheNearestPulseWhereverItLands(
        int secondNoteMilliseconds,
        Verdict expectedVerdict,
        int expectedDeviationMilliseconds,
        int expectedBeatShift)
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstNote, secondNote]),
            NoteReadingMode.RhythmOnly,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));
        session.Check(firstNote.Pitch, TimeSpan.FromSeconds(10));

        NoteReadingSession.CheckResult second = session.Check(
            secondNote.Pitch,
            TimeSpan.FromMilliseconds(secondNoteMilliseconds));

        Assert.Equal(expectedVerdict, second.Verdict);
        Assert.Equal(expectedBeatShift, second.BeatShift);
        Assert.Equal(TimeSpan.FromMilliseconds(expectedDeviationMilliseconds), session.PromptResults[1].OnsetDeviation);
        Assert.Equal(expectedBeatShift, session.PromptResults[1].BeatShift);
    }

    [Theory]
    [InlineData(NoteReadingMode.RhythmOnly)]
    [InlineData(NoteReadingMode.PitchAndRhythm)]
    [InlineData(NoteReadingMode.PitchHoldAndRhythm)]
    public void Check_AfterALongPause_GradesTheKeyAgainstTheLastPulseNotAFreeOnTime(NoteReadingMode mode)
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstNote, secondNote]),
            mode,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));
        session.Check(firstNote.Pitch, TimeSpan.FromSeconds(10));
        session.Release(firstNote.Pitch, TimeSpan.FromSeconds(10.5));

        // 12.7 s after its written beat: 200 ms after a pulse, not "on time" and not 12.7 s late.
        NoteReadingSession.CheckResult second = session.Check(secondNote.Pitch, TimeSpan.FromMilliseconds(23_200));

        Assert.Equal(Verdict.Late, second.Verdict);
        Assert.Equal(TimeSpan.FromMilliseconds(200), session.PromptResults[1].OnsetDeviation);
        Assert.Equal(25, session.PromptResults[1].BeatShift);
        Assert.Equal(1, session.TimingMistakeCount);
    }

    [Fact]
    public void Check_RhythmOnlyAfterALongPause_KeepsTheAnchorSoTheClickAndTheGradingStayOneGrid()
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var thirdNote = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 2);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstNote, secondNote, thirdNote]),
            NoteReadingMode.RhythmOnly,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));
        session.Check(firstNote.Pitch, TimeSpan.FromSeconds(10));
        session.Check(secondNote.Pitch, TimeSpan.FromMilliseconds(23_200));

        // The third key is on a pulse of the grid the first key fixed (23 500 ms = 10 000 ms + 27 beats).
        NoteReadingSession.CheckResult third = session.Check(thirdNote.Pitch, TimeSpan.FromMilliseconds(23_500));

        Assert.Equal(Verdict.Correct, third.Verdict);
        Assert.Equal(TimeSpan.Zero, session.PromptResults[2].OnsetDeviation);
        Assert.Equal(TimeSpan.FromSeconds(10), session.RhythmAnchor);
    }

    [Theory]
    [InlineData(5_000)]
    [InlineData(7_100)]
    [InlineData(11_600)]
    [InlineData(12_900)]
    [InlineData(17_250)]
    [InlineData(30_001)]
    public void Check_KeyAnywhere_NeverMovesTheAnchorAndStaysWithinHalfABeatOfAPulse(int secondNoteMilliseconds)
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        var originalAnchor = TimeSpan.FromSeconds(10);
        session.Reset(
            CreateScore([firstNote, secondNote]),
            NoteReadingMode.RhythmOnly,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: originalAnchor);
        session.Check(firstNote.Pitch, originalAnchor);

        session.Check(secondNote.Pitch, TimeSpan.FromMilliseconds(secondNoteMilliseconds));

        Assert.Equal(originalAnchor, session.RhythmAnchor);
        Assert.InRange(session.PromptResults[1].OnsetDeviation!.Value.Duration(), TimeSpan.Zero, TimeSpan.FromMilliseconds(250));
    }

    [Fact]
    public void Check_LearnerBehindTheClick_ReadsTheSameSmallOffsetOnEveryKeyInsteadOfAGrowingLag()
    {
        // 600 ms per note against a 500 ms beat: the written grid falls 100 ms further behind with every key, but each
        // key is only ever read against the pulse nearest to it, so the offsets cycle around the beat instead of growing.
        var notes = Enumerable.Range(0, 6)
            .Select(index => CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: index))
            .ToArray();
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore(notes),
            NoteReadingMode.RhythmOnly,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));

        for (int index = 0; index < notes.Length; index++)
        {
            session.Check(notes[index].Pitch, TimeSpan.FromMilliseconds(10_000 + (index * 600)));
        }

        // Behind the grid by 0, 100, 200, 300, 400, 500 ms: 300 and 400 are nearer the next pulse (-200, -100).
        Assert.Equal(
            [0, 100, 200, -200, -100, 0],
            session.PromptResults.Select(result => (int)result.OnsetDeviation!.Value.TotalMilliseconds));
        Assert.Equal(TimeSpan.FromSeconds(10), session.RhythmAnchor);
    }

    [Theory]
    [InlineData(10_750, Verdict.Correct, 0, 0)]
    [InlineData(10_800, Verdict.Late, 50, 0)]
    [InlineData(10_700, Verdict.Early, -50, 0)]
    [InlineData(11_250, Verdict.Late, 0, 1)]
    public void Check_OffBeatEighth_KeepsItsHalfBeatPlaceWithinTheBeat(
        int secondNoteMilliseconds,
        Verdict expectedVerdict,
        int expectedDeviationMilliseconds,
        int expectedBeatShift)
    {
        // Beat 1.5 is off the pulse: its slots are 10 750, 11 250, ... so a key a pulse later is exactly on a slot but
        // a beat after where the note belongs.
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1.5);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([firstNote, secondNote]),
            NoteReadingMode.RhythmOnly,
            TimeSpan.FromMilliseconds(40),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));
        session.Check(firstNote.Pitch, TimeSpan.FromSeconds(10));

        NoteReadingSession.CheckResult second = session.Check(
            secondNote.Pitch,
            TimeSpan.FromMilliseconds(secondNoteMilliseconds));

        Assert.Equal(expectedVerdict, second.Verdict);
        Assert.Equal(expectedBeatShift, second.BeatShift);
        Assert.Equal(TimeSpan.FromMilliseconds(expectedDeviationMilliseconds), session.PromptResults[1].OnsetDeviation);
    }

    [Theory]
    [InlineData(10_550, Verdict.Correct, 50, 0)]
    [InlineData(11_000, Verdict.Late, 500, 0)]
    [InlineData(12_050, Verdict.Late, 50, 1)]
    [InlineData(13_550, Verdict.Late, 50, 2)]
    public void Check_SixEightKey_PreservesItsSubdivisionWithinTheDottedQuarterPulse(
        int secondNoteMilliseconds,
        Verdict expectedVerdict,
        int expectedDeviationMilliseconds,
        int expectedBeatShift)
    {
        var firstNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var secondNote = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        Score score = new(
            "test",
            new TimeSignature(6, new NoteValue(8)),
            new Tempo(120),
            0,
            [new ScoreMeasure([firstNote, secondNote], [])]);
        var session = new NoteReadingSession();
        session.Reset(
            score,
            NoteReadingMode.RhythmOnly,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));
        session.Check(firstNote.Pitch, TimeSpan.FromSeconds(10));

        // Eighth subdivisions last 500 ms, main beats 1500 ms. The second note belongs on the second
        // subdivision, so its equivalent slots are 10 500, 12 000, 13 500 ms, never 11 000 ms.
        NoteReadingSession.CheckResult second = session.Check(
            secondNote.Pitch,
            TimeSpan.FromMilliseconds(secondNoteMilliseconds));

        Assert.Equal(expectedVerdict, second.Verdict);
        Assert.Equal(expectedBeatShift, second.BeatShift);
        Assert.Equal(TimeSpan.FromMilliseconds(expectedDeviationMilliseconds), session.PromptResults[1].OnsetDeviation);
        Assert.Equal(TimeSpan.FromSeconds(10), session.RhythmAnchor);
    }

    [Theory]
    [InlineData(1, 500, Verdict.Late)]
    [InlineData(3, 500, Verdict.Late)]
    [InlineData(3, -500, Verdict.Early)]
    public void Check_CompoundNotesStayOnWrongSubdivision_ContinuesToMarkTimingErrors(
        int onsetSpacing,
        int deviationMilliseconds,
        Verdict expectedVerdict)
    {
        Score score = CreateCompoundScore(onsetSpacing);
        var session = new NoteReadingSession();
        session.Reset(score, NoteReadingMode.RhythmOnly, TimeSpan.FromMilliseconds(60), TimeSpan.FromSeconds(10));
        Pitch pitch = score.Measures[0].Notes[0].Pitch;
        session.Check(pitch, TimeSpan.FromSeconds(10));

        for (int index = 1; index < 4; index++)
        {
            NoteReadingSession.CheckResult result = session.Check(
                pitch,
                TimeSpan.FromMilliseconds(10_000 + index * onsetSpacing * 500 + deviationMilliseconds));

            Assert.Equal(expectedVerdict, result.Verdict);
            Assert.Equal(0, result.BeatShift);
            Assert.Equal(TimeSpan.FromMilliseconds(deviationMilliseconds), session.PromptResults[index].OnsetDeviation);
        }

        Assert.Equal(1, session.FirstTryCorrectCount);
        Assert.Equal(3, session.TimingMistakeCount);
        Assert.Equal(TimeSpan.FromSeconds(10), session.RhythmAnchor);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void Check_CompoundNotesReturnFromWrongSubdivisionToWrittenOnset_GradesRecoveryCorrect(int onsetSpacing)
    {
        Score score = CreateCompoundScore(onsetSpacing);
        var session = new NoteReadingSession();
        session.Reset(score, NoteReadingMode.RhythmOnly, TimeSpan.FromMilliseconds(60), TimeSpan.FromSeconds(10));
        Pitch pitch = score.Measures[0].Notes[0].Pitch;
        session.Check(pitch, TimeSpan.FromSeconds(10));
        session.Check(pitch, TimeSpan.FromMilliseconds(10_000 + onsetSpacing * 500 + 500));

        NoteReadingSession.CheckResult recovered = session.Check(
            pitch, TimeSpan.FromMilliseconds(10_000 + 2 * onsetSpacing * 500));

        Assert.Equal(Verdict.Correct, recovered.Verdict);
        Assert.Equal(0, recovered.BeatShift);
        Assert.Equal(TimeSpan.Zero, session.PromptResults[2].OnsetDeviation);
        Assert.Equal(1, session.TimingMistakeCount);
    }

    [Fact]
    public void Check_CompoundNotesStayOneMainBeatBehind_ReportsOneBeatSlipAndKeepsRecovery()
    {
        Score score = CreateCompoundScore(onsetSpacing: 3);
        var session = new NoteReadingSession();
        session.Reset(score, NoteReadingMode.RhythmOnly, TimeSpan.FromMilliseconds(60), TimeSpan.FromSeconds(10));
        Pitch pitch = score.Measures[0].Notes[0].Pitch;
        session.Check(pitch, TimeSpan.FromSeconds(10));
        session.Check(pitch, TimeSpan.FromSeconds(13));
        session.Check(pitch, TimeSpan.FromSeconds(14.5));
        session.Check(pitch, TimeSpan.FromSeconds(16));

        Assert.Equal([0, 1, 0, 0], session.PromptResults.Select(result => result.BeatShift));
        Assert.Equal([Verdict.Correct, Verdict.Late, Verdict.Correct, Verdict.Correct],
            session.PromptResults.Select(result => result.OnsetVerdict));
        Assert.Equal(1, session.TimingMistakeCount);
    }

    // The "wrong beat" mark: a key that lands a different whole number of beats from its written place than the key
    // before it did. A lagging learner is marked once, where they slipped, not on every note after it.
    [Fact]
    public void Check_KeyAWholeBeatEarlierThanWritten_IsMarkedAnEarlyWrongBeatEvenOnThePulse()
    {
        var first = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0, noteValue: new NoteValue(2));
        var second = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 2);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([first, second]),
            NoteReadingMode.RhythmOnly,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));
        session.Check(first.Pitch, TimeSpan.FromSeconds(10));

        // The half note should hold for two beats (1000 ms); the learner came in after one, exactly on a pulse.
        NoteReadingSession.CheckResult result = session.Check(second.Pitch, TimeSpan.FromMilliseconds(10_500));

        Assert.Equal(Verdict.Early, result.Verdict);
        Assert.Equal(-1, result.BeatShift);
        Assert.Equal(TimeSpan.Zero, session.PromptResults[1].OnsetDeviation);
        Assert.Equal(-1, session.PromptResults[1].BeatShift);
        Assert.Equal(Verdict.Early, session.Verdicts[second]);
        Assert.Equal(1, session.TimingMistakeCount);
        Assert.False(session.PromptResults[1].IsFirstTryCorrect);
    }

    [Fact]
    public void Check_LearnerStaysABeatBehind_IsMarkedOnlyWhereTheySlipped()
    {
        var notes = Enumerable.Range(0, 4)
            .Select(index => CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: index))
            .ToArray();
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore(notes),
            NoteReadingMode.RhythmOnly,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));

        // 120 BPM: the first note on time, then every note exactly one beat (500 ms) after where it is written.
        session.Check(notes[0].Pitch, TimeSpan.FromSeconds(10));
        session.Check(notes[1].Pitch, TimeSpan.FromMilliseconds(11_000));
        session.Check(notes[2].Pitch, TimeSpan.FromMilliseconds(11_500));
        session.Check(notes[3].Pitch, TimeSpan.FromMilliseconds(12_000));

        Assert.Equal([0, 1, 0, 0], session.PromptResults.Select(result => result.BeatShift));
        Assert.Equal(1, session.TimingMistakeCount);
    }

    [Fact]
    public void Check_NotesPlayedOnTheirWrittenBeats_AreNeverMarked()
    {
        var notes = Enumerable.Range(0, 4)
            .Select(index => CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: index))
            .ToArray();
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore(notes),
            NoteReadingMode.RhythmOnly,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));

        for (int index = 0; index < notes.Length; index++)
        {
            session.Check(notes[index].Pitch, TimeSpan.FromMilliseconds(10_000 + (index * 500) + 20));
        }

        Assert.All(session.PromptResults, result => Assert.Equal(0, result.BeatShift));
        Assert.Equal(0, session.TimingMistakeCount);
    }

    [Theory]
    [InlineData(NoteReadingMode.PitchAndRhythm)]
    [InlineData(NoteReadingMode.PitchHoldAndRhythm)]
    public void Check_PitchModesWithRhythm_MarkAWrongBeatToo(NoteReadingMode mode)
    {
        var first = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var second = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([first, second]),
            mode,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));
        session.Check(first.Pitch, TimeSpan.FromSeconds(10));
        session.Release(first.Pitch, TimeSpan.FromMilliseconds(10_500));

        // The second note belongs at 10 500 ms; 12 000 ms is three beats (1500 ms) after that.
        NoteReadingSession.CheckResult result = session.Check(second.Pitch, TimeSpan.FromMilliseconds(12_000));

        Assert.Equal(Verdict.Late, result.Verdict);
        Assert.Equal(3, result.BeatShift);
    }

    [Fact]
    public void Check_ChordKeysTogether_MarkTheChordOnceWhereTheLearnerSlipped()
    {
        var single = CreateNote(NoteLetter.A, measureIndex: 0, beatOffset: 0);
        var lower = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 1);
        var upper = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([single, lower, upper]),
            NoteReadingMode.RhythmOnly,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));
        session.Check(single.Pitch, TimeSpan.FromSeconds(10));

        session.Check(lower.Pitch, TimeSpan.FromMilliseconds(11_000));
        NoteReadingSession.CheckResult secondKey = session.Check(upper.Pitch, TimeSpan.FromMilliseconds(11_000));

        Assert.Equal(0, secondKey.BeatShift);
        Assert.Equal(Verdict.Late, secondKey.Verdict);
        Assert.Equal(1, session.TimingMistakeCount);
        Assert.Equal(1, session.PromptResults[1].BeatShift);
        Assert.Equal(Verdict.Late, session.PromptResults[1].OnsetVerdict);
    }

    [Fact]
    public void Reset_ForgetsWhereThePreviousRunHadSlipped()
    {
        var first = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var second = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        Score score = CreateScore([first, second]);
        var session = new NoteReadingSession();
        session.Reset(score, NoteReadingMode.RhythmOnly, TimeSpan.FromMilliseconds(60), TimeSpan.FromSeconds(10));
        session.Check(first.Pitch, TimeSpan.FromMilliseconds(11_000));
        session.Reset(score, NoteReadingMode.RhythmOnly, TimeSpan.FromMilliseconds(60), TimeSpan.FromSeconds(10));

        NoteReadingSession.CheckResult result = session.Check(first.Pitch, TimeSpan.FromMilliseconds(11_000));

        Assert.Equal(2, result.BeatShift);
    }

    [Fact]
    public void Check_RhythmOnlyChordStep_CompletesByPressCount()
    {
        var lower = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var upper = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([lower, upper]),
            NoteReadingMode.RhythmOnly,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));

        NoteReadingSession.CheckResult first = session.Check(new Pitch(NoteLetter.A, 0, 3), TimeSpan.FromSeconds(10));
        Assert.True(first.IsCorrect);
        Assert.False(first.DidAdvance);
        Assert.False(session.IsComplete);

        NoteReadingSession.CheckResult second = session.Check(new Pitch(NoteLetter.B, 0, 3), TimeSpan.FromSeconds(10));
        Assert.True(second.DidAdvance);
        Assert.True(session.IsComplete);
    }

    [Fact]
    public void Release_RhythmOnlyUnfinishedChordStep_UnmatchesThePressedKey()
    {
        var lower = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var upper = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(
            CreateScore([lower, upper]),
            NoteReadingMode.RhythmOnly,
            TimeSpan.FromMilliseconds(60),
            explicitRhythmAnchor: TimeSpan.FromSeconds(10));
        var pressedKey = new Pitch(NoteLetter.A, 0, 3);
        session.Check(pressedKey, TimeSpan.FromSeconds(10));
        Assert.Single(session.ExpectedNotes);

        session.Release(pressedKey, TimeSpan.FromMilliseconds(10_030));

        Assert.Equal(2, session.ExpectedNotes.Count);
        session.Check(new Pitch(NoteLetter.B, 0, 3), TimeSpan.FromMilliseconds(10_040));
        Assert.False(session.IsComplete);
        session.Check(new Pitch(NoteLetter.D, 0, 4), TimeSpan.FromMilliseconds(10_050));
        Assert.True(session.IsComplete);
    }

    [Fact]
    public void Reset_UndefinedMode_ThrowsForUndefinedValue()
    {
        var session = new NoteReadingSession();
        Score score = CreateScore([CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0)]);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => session.Reset(score, (NoteReadingMode)999, TimeSpan.FromMilliseconds(60)));
    }

    [Theory]
    [InlineData(NoteReadingMode.PitchAndOrder)]
    [InlineData(NoteReadingMode.PitchAndHold)]
    [InlineData(NoteReadingMode.PitchAndRhythm)]
    [InlineData(NoteReadingMode.PitchHoldAndRhythm)]
    [InlineData(NoteReadingMode.RhythmOnly)]
    public void RecentPresses_RightKeyInEveryMode_LastsFromPressUntilTheNextRightKeyAfterItsRelease(NoteReadingMode mode)
    {
        var first = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var second = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession(new FakeTimeProvider());
        session.Reset(CreateScore([first, second]), mode, TimeSpan.FromMilliseconds(60));
        Assert.Empty(session.RecentPresses);

        session.Check(first.Pitch, TimeSpan.FromSeconds(10));
        Assert.Equal([Press(first, TimeSpan.FromSeconds(10))], Presses(session));

        session.Release(first.Pitch, TimeSpan.FromSeconds(10.3));
        var released = Press(first, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10.3));
        Assert.Equal([released], Presses(session));

        session.Check(second.Pitch, TimeSpan.FromSeconds(11));
        Assert.Equal([Press(second, TimeSpan.FromSeconds(11))], Presses(session));
    }

    [Fact]
    public void RecentPresses_KeyStillHeldWhenTheNextIsPressed_KeepsBoth()
    {
        var first = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var second = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession(new FakeTimeProvider());
        session.Reset(CreateScore([first, second]));

        session.Check(first.Pitch, TimeSpan.FromSeconds(10));
        session.Check(second.Pitch, TimeSpan.FromSeconds(11));
        session.Release(first.Pitch, TimeSpan.FromSeconds(11.1));

        Assert.Equal(
            [
                Press(first, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(11.1)),
                Press(second, TimeSpan.FromSeconds(11)),
            ],
            Presses(session));
    }

    [Fact]
    public void RecentPresses_WrongKey_IsNeitherAddedNorClearsTheRightOnes()
    {
        var first = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var second = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var wrongKey = new Pitch(NoteLetter.G, 0, 4);
        var session = new NoteReadingSession(new FakeTimeProvider());
        session.Reset(CreateScore([first, second]));
        session.Check(first.Pitch, TimeSpan.FromSeconds(10));
        session.Release(first.Pitch, TimeSpan.FromSeconds(10.3));

        session.Check(wrongKey, TimeSpan.FromSeconds(11));
        session.Release(wrongKey, TimeSpan.FromSeconds(11.5));

        Assert.Equal(
            [Press(first, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10.3))],
            Presses(session));
    }

    [Fact]
    public void RecentPresses_RhythmOnlyWithAnotherKey_HoldsTheWrittenNoteUntilThatKeyIsReleased()
    {
        var written = CreateNote(NoteLetter.B, measureIndex: 0, beatOffset: 0);
        var pressedKey = new Pitch(NoteLetter.F, 0, 3);
        var session = new NoteReadingSession(new FakeTimeProvider());
        session.Reset(CreateScore([written]), NoteReadingMode.RhythmOnly, TimeSpan.FromMilliseconds(60));

        session.Check(pressedKey, TimeSpan.FromSeconds(10));
        session.Release(written.Pitch, TimeSpan.FromSeconds(10.2));
        Assert.Null(Assert.Single(session.RecentPresses).ReleasedAt);

        session.Release(pressedKey, TimeSpan.FromSeconds(10.4));
        Assert.Equal(
            [Press(written, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10.4))],
            Presses(session));
    }

    [Theory]
    [InlineData(NoteReadingMode.PitchAndOrder)]
    [InlineData(NoteReadingMode.PitchAndHold)]
    public void RecentPresses_ReleaseAllThenReset_ReleasesEveryKeyThenForgetsThem(NoteReadingMode mode)
    {
        var first = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var second = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        Score score = CreateScore([first, second]);
        var session = new NoteReadingSession(new FakeTimeProvider());
        session.Reset(score, mode, TimeSpan.FromMilliseconds(60));
        session.Check(first.Pitch, TimeSpan.FromSeconds(10));
        session.Check(second.Pitch, TimeSpan.FromSeconds(11));

        session.ReleaseAll(TimeSpan.FromSeconds(12));
        Assert.Equal(2, session.RecentPresses.Count);
        Assert.All(session.RecentPresses, press => Assert.Equal(TimeSpan.FromSeconds(12), press.ReleasedAt));

        session.Reset(score, mode, TimeSpan.FromMilliseconds(60));
        Assert.Empty(session.RecentPresses);
    }

    [Fact]
    public void RecentPresses_TiedNotes_AreOnePressOfThemAll()
    {
        var first = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0) with { TiesToNext = true };
        var second = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession(new FakeTimeProvider());
        session.Reset(CreateScore([first, second]));

        session.Check(first.Pitch, TimeSpan.FromSeconds(10));

        Assert.Equal([first, second], Assert.Single(session.RecentPresses).Notes);
    }

    [Theory]
    [InlineData(NoteReadingMode.PitchAndOrder)]
    [InlineData(NoteReadingMode.PitchAndHold)]
    [InlineData(NoteReadingMode.PitchAndRhythm)]
    [InlineData(NoteReadingMode.PitchHoldAndRhythm)]
    [InlineData(NoteReadingMode.RhythmOnly)]
    public void ActiveOnsetBeats_PromptPlayed_StaysOnItUntilItsLastKeyIsReleased(NoteReadingMode mode)
    {
        var lower = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var upper = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var next = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession(new FakeTimeProvider());
        session.Reset(CreateScore([lower, upper, next]), mode, TimeSpan.FromMilliseconds(60));
        Assert.Equal(0, session.ActiveOnsetBeats);

        session.Check(lower.Pitch, TimeSpan.FromSeconds(10));
        session.Check(upper.Pitch, TimeSpan.FromSeconds(10));
        Assert.Equal((0, 1), (session.ActiveOnsetBeats, session.CurrentOnsetBeats));

        session.Release(lower.Pitch, TimeSpan.FromSeconds(10.4));
        Assert.Equal(0, session.ActiveOnsetBeats);

        session.Release(upper.Pitch, TimeSpan.FromSeconds(10.5));
        Assert.Equal(1, session.ActiveOnsetBeats);
    }

    // Keys that overlap, and a wrong key, start the next prompt although the one before is still held.
    [Theory]
    [InlineData(NoteLetter.D)]
    [InlineData(NoteLetter.G)]
    public void ActiveOnsetBeats_NextKeyPressedWhileTheLastIsHeld_MovesOnAndDoesNotComeBack(NoteLetter nextKey)
    {
        var first = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var lower = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var upper = CreateNote(NoteLetter.F, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession(new FakeTimeProvider());
        session.Reset(CreateScore([first, lower, upper]));
        session.Check(first.Pitch, TimeSpan.FromSeconds(10));

        session.Check(new Pitch(nextKey, 0, 4), TimeSpan.FromSeconds(11));
        Assert.Equal(1, session.ActiveOnsetBeats);

        session.Release(new Pitch(nextKey, 0, 4), TimeSpan.FromSeconds(11.2));
        Assert.Equal(1, session.ActiveOnsetBeats);
    }

    [Fact]
    public void ActiveOnsetBeats_ReleaseAllOrReset_MovesOn()
    {
        var first = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var second = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession(new FakeTimeProvider());
        session.Reset(CreateScore([first, second]));
        session.Check(first.Pitch, TimeSpan.FromSeconds(10));

        session.ReleaseAll(TimeSpan.FromSeconds(11));
        Assert.Equal(1, session.ActiveOnsetBeats);

        session.Reset(CreateScore([first, second]));
        session.Check(first.Pitch, TimeSpan.FromSeconds(12));
        session.Reset(CreateScore([second]));
        Assert.Equal(1, session.ActiveOnsetBeats);
    }

    private static (ScoreNote Note, TimeSpan PressedAt, TimeSpan? ReleasedAt) Press(
        ScoreNote note, TimeSpan pressedAt, TimeSpan? releasedAt = null) => (note, pressedAt, releasedAt);

    private static IEnumerable<(ScoreNote, TimeSpan, TimeSpan?)> Presses(NoteReadingSession session) =>
        session.RecentPresses.Select(press => Press(Assert.Single(press.Notes), press.PressedAt, press.ReleasedAt));

    private static Score CreateCompoundScore(int onsetSpacing)
    {
        ScoreNote[] notes = Enumerable.Range(0, 4)
            .Select(index => CreateNote(
                NoteLetter.C,
                measureIndex: index * onsetSpacing / 6,
                beatOffset: index * onsetSpacing % 6,
                noteValue: onsetSpacing == 3 ? new NoteValue(4, dots: 1) : new NoteValue(8)))
            .ToArray();
        return new Score(
            "compound",
            new TimeSignature(6, new NoteValue(8)),
            new Tempo(120),
            0,
            notes.GroupBy(note => note.MeasureIndex)
                .Select(group => new ScoreMeasure(group.ToArray(), []))
                .ToArray());
    }

    private static ScoreNote CreateNote(
        NoteLetter letter,
        int measureIndex,
        double beatOffset,
        Staff staff = Staff.Treble,
        NoteValue? noteValue = null,
        bool tiesToNext = false) =>
        new(
            new Pitch(letter, 0, 4),
            noteValue ?? new NoteValue(4),
            measureIndex,
            beatOffset,
            staff,
            tiesToNext);

    private static Score CreateScore(IReadOnlyList<ScoreNote> notes) =>
        new(
            "test",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [new ScoreMeasure(notes, [])]);

    [Fact]
    public void Reset_TiedNotes_FormOnePromptWithBothSourceNotesAndOnePitch()
    {
        var first = new ScoreNote(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 1, Staff.Treble, TiesToNext: true);
        var continuation = new ScoreNote(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 2, Staff.Treble);
        var after = new ScoreNote(new Pitch(NoteLetter.G, 0, 4), new NoteValue(4), 0, 3, Staff.Treble);
        var session = new NoteReadingSession();

        session.Reset(CreateScore([first, continuation, after]));
        session.Check(first.Pitch);

        Assert.Equal(2, session.PromptCount);
        NoteReadingPromptResult tiedPrompt = session.PromptResults[0];
        Assert.Equal([first.Pitch], tiedPrompt.ExpectedPitches.ToArray());
        Assert.Equal([first, continuation], tiedPrompt.ExpectedSourceNotes.ToArray());
        Assert.Equal(1, tiedPrompt.OnsetBeats);
    }

    [Fact]
    public void Release_TiedNotesInHoldMode_AreHeldForTheirSummedDuration()
    {
        // CreateScore runs at 120 beats per minute, so each quarter note is 0.5 s and the tied pair is 1.0 s.
        var first = new ScoreNote(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 0, Staff.Treble, TiesToNext: true);
        var continuation = new ScoreNote(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 1, Staff.Treble);
        Score score = CreateScore([first, continuation]);
        var held = new NoteReadingSession();
        var lifted = new NoteReadingSession();
        held.Reset(score, NoteReadingMode.PitchAndHold, TimeSpan.FromMilliseconds(60));
        lifted.Reset(score, NoteReadingMode.PitchAndHold, TimeSpan.FromMilliseconds(60));

        held.Check(first.Pitch, TimeSpan.Zero);
        held.Release(first.Pitch, TimeSpan.FromSeconds(1));
        lifted.Check(first.Pitch, TimeSpan.Zero);
        lifted.Release(first.Pitch, TimeSpan.FromSeconds(0.4));

        Assert.Equal(Verdict.Correct, held.PromptResults[0].DurationVerdict);
        Assert.Equal(Verdict.TooShort, lifted.PromptResults[0].DurationVerdict);
    }

    /// <summary>A quarter lasts half a second here and has to be held for at least a quarter of a second.</summary>
    [Theory]
    [InlineData(100, Verdict.TooShort)]
    [InlineData(200, Verdict.TooShort)]
    [InlineData(300, Verdict.Correct)]
    [InlineData(2_000, Verdict.Correct)]
    public void Release_PitchAndHoldKeyLiftedEarlyUnderThePedal_IsGradedWhenThePedalComesUp(
        int pedalUpMilliseconds,
        Verdict expectedVerdict)
    {
        ScoreNote note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([note]), NoteReadingMode.PitchAndHold, TimeSpan.FromMilliseconds(60));
        session.Check(note.Pitch, TimeSpan.Zero);

        NoteReadingSession.ReleaseResult released = session.Release(
            note.Pitch, TimeSpan.FromMilliseconds(100), isHeldByPedal: true);

        Assert.True(released.WasTracked);
        Assert.Null(released.Verdict);
        Assert.False(session.IsComplete);
        // The key is up, so it is no key to press or to keep down any more.
        Assert.Empty(session.ExpectedNotes);

        NoteReadingSession.ReleaseResult lifted = session.LiftPedal(TimeSpan.FromMilliseconds(pedalUpMilliseconds));

        Assert.Equal(expectedVerdict, lifted.Verdict);
        Assert.True(lifted.IsComplete);
        Assert.Equal(expectedVerdict, session.Verdicts[note]);
        Assert.Equal(expectedVerdict, session.PromptResults[0].DurationVerdict);
        Assert.Equal(expectedVerdict == Verdict.Correct ? 0 : 1, session.TimingMistakeCount);
    }

    /// <summary>The pedal lengthens a note but does not excuse a key that stays down, so nothing waits for the pedal then.</summary>
    [Theory]
    [InlineData(400, Verdict.Correct)]
    [InlineData(900, Verdict.TooLong)]
    public void Release_PitchAndHoldKeyHeldLongEnoughUnderThePedal_IsGradedAtOnce(int keyUpMilliseconds, Verdict expectedVerdict)
    {
        ScoreNote note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([note]), NoteReadingMode.PitchAndHold, TimeSpan.FromMilliseconds(60));
        session.Check(note.Pitch, TimeSpan.Zero);

        NoteReadingSession.ReleaseResult released = session.Release(
            note.Pitch, TimeSpan.FromMilliseconds(keyUpMilliseconds), isHeldByPedal: true);

        Assert.Equal(expectedVerdict, released.Verdict);
        Assert.True(released.IsComplete);
        Assert.False(session.LiftPedal(TimeSpan.FromSeconds(3)).WasTracked);
    }

    /// <summary>Under a pedal that stays down, a note is graded by the next key once it has lasted long enough.</summary>
    [Fact]
    public void Check_NextKeyUnderThePedal_GradesTheNoteThatHasRungLongEnough()
    {
        ScoreNote first = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        ScoreNote second = CreateNote(NoteLetter.D, measureIndex: 0, beatOffset: 1);
        ScoreNote third = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 2);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([first, second, third]), NoteReadingMode.PitchHoldAndRhythm, TimeSpan.FromMilliseconds(60));

        session.Check(first.Pitch, TimeSpan.Zero);
        session.Release(first.Pitch, TimeSpan.FromMilliseconds(100), isHeldByPedal: true);
        Assert.Equal(0, session.CompletedPromptCount);
        session.Check(second.Pitch, TimeSpan.FromMilliseconds(500));

        Assert.Equal(1, session.CompletedPromptCount);
        Assert.Equal(Verdict.Correct, session.Verdicts[first]);
        Assert.Equal(0, session.WrongAttemptCount);
    }

    /// <summary>The string is struck again, so the first note ends there. The key was up: pressing it is no mistake.</summary>
    [Theory]
    [InlineData(500, Verdict.Correct)]
    [InlineData(200, Verdict.TooShort)]
    public void Check_SameKeyAgainUnderThePedal_EndsTheFirstNoteThere(int secondPressMilliseconds, Verdict expectedVerdict)
    {
        ScoreNote first = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        ScoreNote second = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 1);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([first, second]), NoteReadingMode.PitchAndHold, TimeSpan.FromMilliseconds(60));
        session.Check(first.Pitch, TimeSpan.Zero);
        session.Release(first.Pitch, TimeSpan.FromMilliseconds(100), isHeldByPedal: true);

        NoteReadingSession.CheckResult repeated = session.Check(
            second.Pitch, TimeSpan.FromMilliseconds(secondPressMilliseconds));

        Assert.True(repeated.IsCorrect);
        Assert.Equal(0, session.PitchMistakeCount);
        Assert.Equal(expectedVerdict, session.Verdicts[first]);
    }

    /// <summary>A chord too wide for one hand is played with the pedal, one key after the other.</summary>
    [Theory]
    [InlineData(NoteReadingMode.PitchAndOrder)]
    [InlineData(NoteReadingMode.PitchAndRhythm)]
    [InlineData(NoteReadingMode.PitchAndHold)]
    [InlineData(NoteReadingMode.PitchHoldAndRhythm)]
    [InlineData(NoteReadingMode.RhythmOnly)]
    public void Release_ChordKeyUnderThePedal_StaysPartOfTheChord(NoteReadingMode mode)
    {
        ScoreNote lower = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        ScoreNote upper = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([lower, upper]), mode, TimeSpan.FromMilliseconds(60));
        session.Check(lower.Pitch, TimeSpan.Zero);
        session.Release(lower.Pitch, TimeSpan.FromMilliseconds(30), isHeldByPedal: true);
        Assert.Equal([upper], session.ExpectedNotes);

        NoteReadingSession.CheckResult completed = session.Check(upper.Pitch, TimeSpan.FromMilliseconds(50));
        session.Release(upper.Pitch, TimeSpan.FromMilliseconds(500), isHeldByPedal: true);

        Assert.True(completed.DidAdvance);
        Assert.True(session.IsComplete);
        Assert.Equal(1, session.FirstTryCorrectCount);
        Assert.Equal(Verdict.Correct, session.Verdicts[lower]);
    }

    /// <summary>Long enough or not, a note of an unfinished chord is not over: its key would be asked for again.</summary>
    [Fact]
    public void Release_ChordKeyHeldLongEnoughUnderThePedal_WaitsForTheRestOfItsChord()
    {
        ScoreNote lower = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        ScoreNote upper = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([lower, upper]), NoteReadingMode.PitchAndHold, TimeSpan.FromMilliseconds(60));
        session.Check(lower.Pitch, TimeSpan.Zero);
        session.Release(lower.Pitch, TimeSpan.FromMilliseconds(400), isHeldByPedal: true);

        Assert.True(session.Check(upper.Pitch, TimeSpan.FromMilliseconds(500)).DidAdvance);

        session.Release(upper.Pitch, TimeSpan.FromMilliseconds(900));
        Assert.True(session.IsComplete);
        Assert.Equal(1, session.FirstTryCorrectCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LiftPedal_OneNoteOfAChordTooShort_ReturnsThatVerdict(bool pressesLongNoteFirst)
    {
        ScoreNote longNote = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0, noteValue: new NoteValue(1));
        ScoreNote shortNote = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        ScoreNote[] chord = pressesLongNoteFirst ? [longNote, shortNote] : [shortNote, longNote];
        var session = new NoteReadingSession();
        session.Reset(CreateScore([longNote, shortNote]), NoteReadingMode.PitchAndHold, TimeSpan.FromMilliseconds(60));
        foreach (ScoreNote note in chord)
        {
            session.Check(note.Pitch, TimeSpan.Zero);
        }

        foreach (ScoreNote note in chord)
        {
            session.Release(note.Pitch, TimeSpan.FromMilliseconds(100), isHeldByPedal: true);
        }

        NoteReadingSession.ReleaseResult lifted = session.LiftPedal(TimeSpan.FromMilliseconds(500));

        Assert.Equal(Verdict.TooShort, lifted.Verdict);
        Assert.Equal(Verdict.Correct, session.Verdicts[shortNote]);
        Assert.Equal(Verdict.TooShort, session.Verdicts[longNote]);
    }

    [Theory]
    [InlineData(NoteReadingMode.PitchAndOrder)]
    [InlineData(NoteReadingMode.PitchAndHold)]
    [InlineData(NoteReadingMode.RhythmOnly)]
    public void LiftPedal_UnfinishedChord_AsksForItsKeysAgain(NoteReadingMode mode)
    {
        ScoreNote lower = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        ScoreNote upper = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([lower, upper]), mode, TimeSpan.FromMilliseconds(60));
        session.Check(lower.Pitch, TimeSpan.Zero);
        session.Release(lower.Pitch, TimeSpan.FromMilliseconds(300), isHeldByPedal: true);

        session.LiftPedal(TimeSpan.FromMilliseconds(400));

        Assert.Equal(2, session.ExpectedNotes.Count);
        Assert.True(session.Check(upper.Pitch, TimeSpan.FromMilliseconds(500)).IsCorrect);
        Assert.True(session.Check(lower.Pitch, TimeSpan.FromMilliseconds(500)).DidAdvance);
    }

    /// <summary>One key struck twice is still one key: with the pedal down it does not play a chord by itself.</summary>
    [Theory]
    [InlineData(NoteReadingMode.PitchAndOrder)]
    [InlineData(NoteReadingMode.RhythmOnly)]
    public void Check_SameChordKeyAgainUnderThePedal_CountsOnce(NoteReadingMode mode)
    {
        ScoreNote lower = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        ScoreNote upper = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([lower, upper]), mode, TimeSpan.FromMilliseconds(60));
        session.Check(lower.Pitch, TimeSpan.Zero);
        session.Release(lower.Pitch, TimeSpan.FromMilliseconds(100), isHeldByPedal: true);

        NoteReadingSession.CheckResult again = session.Check(lower.Pitch, TimeSpan.FromMilliseconds(200));

        Assert.True(again.IsCorrect);
        Assert.False(again.DidAdvance);
        Assert.Single(session.ExpectedNotes);
    }

    /// <summary>What the staff shows is the fingers: the length bar stops filling and the row moves on with the key.</summary>
    [Fact]
    public void Release_KeyUnderThePedal_EndsItsPressOnTheStaff()
    {
        ScoreNote note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([note]), NoteReadingMode.PitchAndHold, TimeSpan.FromMilliseconds(60));
        session.Check(note.Pitch, TimeSpan.Zero);

        session.Release(note.Pitch, TimeSpan.FromMilliseconds(100), isHeldByPedal: true);

        Assert.Equal([Press(note, TimeSpan.Zero, TimeSpan.FromMilliseconds(100))], Presses(session));
        Assert.Null(session.ActiveOnsetBeats);
    }

    /// <summary>On a lost focus or connection no pedal-up will come, so nothing may be left waiting for it.</summary>
    [Fact]
    public void ReleaseAll_KeyUnderThePedal_GradesItThereAndForgetsIt()
    {
        ScoreNote note = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        var session = new NoteReadingSession();
        session.Reset(CreateScore([note]), NoteReadingMode.PitchAndHold, TimeSpan.FromMilliseconds(60));
        session.Check(note.Pitch, TimeSpan.Zero);
        session.Release(note.Pitch, TimeSpan.FromMilliseconds(100), isHeldByPedal: true);

        session.ReleaseAll(TimeSpan.FromMilliseconds(400));

        Assert.True(session.IsComplete);
        Assert.Equal(Verdict.Correct, session.Verdicts[note]);
        Assert.False(session.LiftPedal(TimeSpan.FromSeconds(1)).WasTracked);
    }

    [Fact]
    public void Reset_KeyUnderThePedal_IsForgotten()
    {
        ScoreNote lower = CreateNote(NoteLetter.C, measureIndex: 0, beatOffset: 0);
        ScoreNote upper = CreateNote(NoteLetter.E, measureIndex: 0, beatOffset: 0);
        Score score = CreateScore([lower, upper]);
        var session = new NoteReadingSession();
        session.Reset(score, NoteReadingMode.PitchAndOrder, TimeSpan.FromMilliseconds(60));
        session.Check(lower.Pitch, TimeSpan.Zero);
        session.Release(lower.Pitch, TimeSpan.FromMilliseconds(100), isHeldByPedal: true);

        session.Reset(score, NoteReadingMode.PitchAndOrder, TimeSpan.FromMilliseconds(60));
        session.Check(lower.Pitch, TimeSpan.FromMilliseconds(200));

        Assert.False(session.LiftPedal(TimeSpan.FromMilliseconds(300)).WasTracked);
        Assert.Single(session.ExpectedNotes);
    }
}
