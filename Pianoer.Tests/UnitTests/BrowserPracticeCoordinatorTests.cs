using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Playback;
using Pianoer.Web.Practice;

namespace Pianoer.Tests.UnitTests;

public sealed class BrowserPracticeCoordinatorTests
{
    [Fact]
    public async Task UpdateAsync_RepeatedMeasures_GradesEachPassAndHintsTheJump()
    {
        Score written = RepeatTestScores.Parse("|:m m:| m");
        ScorePerformance performance = ScorePerformance.Create(written, written, 0, 2);
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var timeline = new NoteTimeline();
        var coordinator = new BrowserPracticeCoordinator(audio, timeline);
        await StartAsync(coordinator, audio, performance.Played);

        for (int beat = 0; beat < 20; beat++)
        {
            TimeSpan start = coordinator.PracticeAnchor + TimeSpan.FromSeconds(beat * 0.5);
            audio.CurrentTime = start;
            await coordinator.UpdateAsync();
            if (beat == 8)
            {
                Assert.Equal(RepeatTestScores.GetPitch(0), Assert.Single(coordinator.GetNextPitches()));
            }

            if (beat == 0)
            {
                continue;
            }

            Pitch pitch = performance.Played.Measures[beat / 4].Notes[beat % 4].Pitch;
            PerformedNote performed = timeline.Start(pitch, start);
            timeline.Complete(performed, start + TimeSpan.FromSeconds(0.5));
            audio.CurrentTime = performed.ReleaseTime!.Value;
            await coordinator.UpdateAsync();
        }

        audio.CurrentTime = coordinator.PracticeAnchor + TimeSpan.FromSeconds(12);
        await coordinator.UpdateAsync();
        Assert.Equal(PracticeSessionState.Finished, coordinator.State);
        Assert.Equal(19, coordinator.Result?.Summary.Counts[Verdict.Correct]);
        Assert.Equal(1, coordinator.Result?.Summary.Counts[Verdict.Missed]);
        IReadOnlyDictionary<ScoreNote, Verdict> shown = PerformanceMarkMapper.MapVerdicts(
            performance, coordinator.GetVisibleVerdicts(), playedBeats: null);
        Assert.Equal(Verdict.Missed, shown[written.Measures[0].Notes[0]]);
    }

    [Fact]
    public async Task StartAsync_Score_DoesNotScheduleItsOwnCountInClicks()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var coordinator = new BrowserPracticeCoordinator(audio, new NoteTimeline());
        var score = CreateScore();

        await StartAsync(coordinator, audio, score);

        Assert.Equal(PracticeSessionState.CountingIn, coordinator.State);
        Assert.Equal(TimeSpan.FromSeconds(12.05), coordinator.PracticeAnchor);
        Assert.Empty(audio.ScheduledEvents);
    }

    [Fact]
    public async Task StartAsync_CountInStartsLaterThanAsked_RunFollowsItsFirstClick()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var coordinator = new BrowserPracticeCoordinator(audio, new NoteTimeline());
        int stopCountAtCountIn = 0;

        await coordinator.StartAsync(CreateScore(), new GradingOptions(), _ =>
        {
            stopCountAtCountIn = audio.StopCount;
            return ValueTask.FromResult(TimeSpan.FromSeconds(10.4));
        });

        // A one-measure count-in of 2 s from the click that sounded, not from the clock when the start was asked for.
        Assert.Equal(TimeSpan.FromSeconds(12.4), coordinator.PracticeAnchor);
        Assert.Equal(PracticeSessionState.CountingIn, coordinator.State);
        // Stopping the notes of the last run clears the FP-10's output, so it must not come after the first click.
        Assert.Equal(1, stopCountAtCountIn);
        Assert.Equal(1, audio.StopCount);
    }

    [Fact]
    public async Task PlayAccompanimentAsync_CountingIn_SchedulesTheOtherStaffFromTheFirstBeat()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var coordinator = new BrowserPracticeCoordinator(audio, new NoteTimeline());
        Score score = CreateTwoStaffScore();
        await StartAsync(coordinator, audio, ScorePracticeSelection.FilterStaff(score, Staff.Treble));

        await coordinator.PlayAccompanimentAsync(score, Staff.Bass);

        // The first beat is the 50 ms scheduling lead and a 4/4 count-in at 120 BPM (2 s) after 10 s; a beat lasts 0.5 s.
        Assert.Equal(
            new[]
            {
                (new Pitch(NoteLetter.C, 0, 3).Frequency, TimeSpan.FromSeconds(12.05), TimeSpan.FromSeconds(1)),
                (new Pitch(NoteLetter.G, 0, 2).Frequency, TimeSpan.FromSeconds(13.05), TimeSpan.FromSeconds(0.5)),
                (new Pitch(NoteLetter.C, 0, 3).Frequency, TimeSpan.FromSeconds(14.55), TimeSpan.FromSeconds(0.5)),
            },
            audio.ScheduledEvents.Select(scheduledEvent =>
                (scheduledEvent.Frequency, scheduledEvent.StartTime, scheduledEvent.Duration)));
    }

    [Fact]
    public async Task PlayAccompanimentAsync_WrittenPedal_KeepsTheOtherStaffsNotesSounding()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var coordinator = new BrowserPracticeCoordinator(audio, new NoteTimeline());
        Score score = CreateTwoStaffScore();
        score = score with
        {
            Measures =
            [
                score.Measures[0] with { Directions = [new ScoreDirection(ScoreDirectionKind.PedalStart, 0, Staff.Treble)] },
                score.Measures[1] with { Directions = [new ScoreDirection(ScoreDirectionKind.PedalStop, 0, Staff.Treble)] },
            ],
        };
        await StartAsync(coordinator, audio, ScorePracticeSelection.FilterStaff(score, Staff.Treble));

        await coordinator.PlayAccompanimentAsync(score, Staff.Bass);

        Assert.Equal([2, 1, 0.5], audio.ScheduledEvents.Select(scheduledEvent => scheduledEvent.Duration.TotalSeconds));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0.3)]
    public async Task PlayAccompanimentAsync_Volume_SchedulesTheOtherStaffAtThatVolume(double volume)
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var coordinator = new BrowserPracticeCoordinator(audio, new NoteTimeline());
        Score score = CreateTwoStaffScore();
        await StartAsync(coordinator, audio, ScorePracticeSelection.FilterStaff(score, Staff.Treble));

        await coordinator.PlayAccompanimentAsync(score, Staff.Bass, volume);

        Assert.Equal(volume, audio.ScheduledVolume);
    }

    [Fact]
    public async Task PlayAccompanimentAsync_RunAbortedFirst_SchedulesNothing()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var coordinator = new BrowserPracticeCoordinator(audio, new NoteTimeline());
        Score score = CreateTwoStaffScore();
        await StartAsync(coordinator, audio, ScorePracticeSelection.FilterStaff(score, Staff.Treble));
        await coordinator.AbortAsync();

        await coordinator.PlayAccompanimentAsync(score, Staff.Bass);

        Assert.Empty(audio.ScheduledEvents);
    }

    [Fact]
    public async Task AbortAsync_AccompanimentPlaying_StopsTheScoreAudio()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var coordinator = new BrowserPracticeCoordinator(audio, new NoteTimeline());
        Score score = CreateTwoStaffScore();
        await StartAsync(coordinator, audio, ScorePracticeSelection.FilterStaff(score, Staff.Bass));
        await coordinator.PlayAccompanimentAsync(score, Staff.Treble);
        int stopCount = audio.StopCount;

        await coordinator.AbortAsync();

        Assert.Equal(stopCount + 1, audio.StopCount);
    }

    [Fact]
    public async Task UpdateAsync_RunningWithCorrectNote_ReturnsCorrectGrading()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var timeline = new NoteTimeline();
        var coordinator = new BrowserPracticeCoordinator(audio, timeline);
        await StartAsync(coordinator, audio, CreateScore());
        var performed = timeline.Start(new Pitch(NoteLetter.C, 0, 4), coordinator.PracticeAnchor);
        timeline.Complete(performed, coordinator.PracticeAnchor + TimeSpan.FromSeconds(0.5));
        audio.CurrentTime = performed.ReleaseTime!.Value;

        await coordinator.UpdateAsync();

        Assert.Equal(PracticeSessionState.Running, coordinator.State);
        Assert.Equal(1, coordinator.Result?.Summary.Counts[Verdict.Correct]);
        Assert.Equal(100, coordinator.Result?.Summary.AccuracyPercent);
    }

    [Fact]
    public async Task UpdateAsync_ClockAdvances_ReusesGradingUntilInputChanges()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var timeline = new NoteTimeline();
        var coordinator = new BrowserPracticeCoordinator(audio, timeline);
        Score score = CreateScore();
        await StartAsync(coordinator, audio, score);
        audio.CurrentTime = coordinator.PracticeAnchor;
        await coordinator.UpdateAsync();
        GradingResult? initialResult = coordinator.Result;
        Assert.Empty(coordinator.GetVisibleVerdicts());

        // A quarter at 120 BPM closes after half a second.
        audio.CurrentTime += TimeSpan.FromMilliseconds(500);
        await coordinator.UpdateAsync();
        Assert.Same(initialResult, coordinator.Result);
        ScoreNote expected = Assert.Single(score.Measures[0].Notes);
        Assert.Equal(Verdict.Missed, coordinator.GetVisibleVerdicts()[expected]);

        var performed = timeline.Start(expected.Pitch, coordinator.PracticeAnchor);
        await coordinator.UpdateAsync();
        Assert.NotSame(initialResult, coordinator.Result);

        audio.CurrentTime = coordinator.PracticeAnchor + TimeSpan.FromMilliseconds(550);
        timeline.Complete(performed, audio.CurrentTime);
        await coordinator.UpdateAsync();
        Assert.Equal(Verdict.Correct, coordinator.GetVisibleVerdicts()[expected]);
    }

    /// <summary>A right key showed "too short" from the moment it was pressed until half its length had passed.</summary>
    [Fact]
    public async Task UpdateAsync_HeldNote_IsCorrectUntilItIsHeldTooLong()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var timeline = new NoteTimeline();
        var coordinator = new BrowserPracticeCoordinator(audio, timeline);
        Score score = CreateScore();
        await StartAsync(coordinator, audio, score);
        TimeSpan anchor = coordinator.PracticeAnchor;
        timeline.Start(new Pitch(NoteLetter.C, 0, 4), anchor);

        // A quarter at 120 BPM lasts 0.5 s; longer than 0.75 s is too long.
        audio.CurrentTime = anchor;
        await coordinator.UpdateAsync();
        GradingResult correct = Assert.IsType<GradingResult>(coordinator.Result);
        Assert.Equal(Verdict.Correct, coordinator.GetVisibleVerdicts()[score.Measures[0].Notes[0]]);
        Assert.Equal(1, coordinator.Summary?.Counts[Verdict.Correct]);
        audio.CurrentTime = anchor + TimeSpan.FromSeconds(0.7);
        await coordinator.UpdateAsync();
        Assert.Same(correct, coordinator.Result);

        audio.CurrentTime = anchor + TimeSpan.FromSeconds(0.8);
        await coordinator.UpdateAsync();
        Assert.Equal(Verdict.TooLong, coordinator.Result?.Events[0].Verdict);
    }

    [Theory]
    [InlineData(0.3, Verdict.TooShort)]
    [InlineData(0.8, Verdict.Correct)]
    public async Task UpdateAsync_HeldNoteReleased_GradesTheHoldAndKeepsThatVerdict(double holdSeconds, Verdict expectedVerdict)
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var timeline = new NoteTimeline();
        var coordinator = new BrowserPracticeCoordinator(audio, timeline);
        await StartAsync(coordinator, audio, CreateLongScore(noteCount: 2));
        TimeSpan anchor = coordinator.PracticeAnchor;
        PerformedNote performed = timeline.Start(new Pitch(NoteLetter.C, 0, 4), anchor);
        audio.CurrentTime = anchor + TimeSpan.FromSeconds(0.2);
        await coordinator.UpdateAsync();
        Assert.Equal(Verdict.Correct, coordinator.Result?.Events[0].Verdict);

        // A quarter at 60 BPM: right when held between half a second and a second and a half.
        timeline.Complete(performed, anchor + TimeSpan.FromSeconds(holdSeconds));
        audio.CurrentTime = anchor + TimeSpan.FromSeconds(holdSeconds + 0.1);
        await coordinator.UpdateAsync();
        GradingResult released = Assert.IsType<GradingResult>(coordinator.Result);
        Assert.Equal(expectedVerdict, released.Events[0].Verdict);
        audio.CurrentTime = anchor + TimeSpan.FromSeconds(1.7);
        await coordinator.UpdateAsync();

        Assert.Same(released, coordinator.Result);
    }

    /// <summary>The key is up after a fifth of a second; at 60 BPM the note has to last half a second.</summary>
    [Theory]
    [InlineData(0.3, Verdict.TooShort)]
    [InlineData(0.8, Verdict.Correct)]
    public async Task UpdateAsync_KeyReleasedUnderThePedal_IsGradedAgainWhenThePedalComesUp(
        double pedalUpSeconds,
        Verdict expectedVerdict)
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var timeline = new NoteTimeline();
        var coordinator = new BrowserPracticeCoordinator(audio, timeline);
        await StartAsync(coordinator, audio, CreateLongScore(noteCount: 2));
        TimeSpan anchor = coordinator.PracticeAnchor;
        PerformedNote performed = timeline.Start(new Pitch(NoteLetter.C, 0, 4), anchor);
        timeline.Complete(performed, anchor + TimeSpan.FromSeconds(0.2), isHeldByPedal: true);
        audio.CurrentTime = anchor + TimeSpan.FromSeconds(0.25);
        await coordinator.UpdateAsync();
        Assert.Equal(Verdict.Correct, coordinator.Result?.Events[0].Verdict);

        timeline.EndPedalSound(performed, anchor + TimeSpan.FromSeconds(pedalUpSeconds));
        audio.CurrentTime = anchor + TimeSpan.FromSeconds(pedalUpSeconds + 0.05);
        await coordinator.UpdateAsync();

        Assert.Equal(expectedVerdict, coordinator.Result?.Events[0].Verdict);
    }

    /// <summary>A key that is still down holds the end of a run back. The pedal does not: no key is waited for.</summary>
    [Fact]
    public async Task UpdateAsync_PedalStillDownAfterTheLastNote_FinishesTheRun()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var timeline = new NoteTimeline();
        var coordinator = new BrowserPracticeCoordinator(audio, timeline);
        await StartAsync(coordinator, audio, CreateScore());
        PerformedNote performed = timeline.Start(new Pitch(NoteLetter.C, 0, 4), coordinator.PracticeAnchor);
        timeline.Complete(performed, coordinator.PracticeAnchor + TimeSpan.FromSeconds(0.1), isHeldByPedal: true);

        audio.CurrentTime = coordinator.PerformanceCompletionTime + TimeSpan.FromSeconds(0.3);
        await coordinator.UpdateAsync();

        Assert.Equal(PracticeSessionState.Finished, coordinator.State);
        Assert.Equal(Verdict.Correct, coordinator.Result?.Events[0].Verdict);
    }

    /// <summary>
    /// The page's report "Start practice doesn't take the configuration from Note checking": a timed run always judged
    /// pitch, onset and hold. The same loose playing is right wherever the mode doesn't grade what is off.
    /// </summary>
    [Theory]
    // Without note checking there is no mode, and a run judged on everything would be the strictest of all.
    [InlineData(NoteReadingMode.Off, Verdict.Correct, Verdict.Correct)]
    [InlineData(NoteReadingMode.PitchAndOrder, Verdict.Correct, Verdict.Correct)]
    [InlineData(NoteReadingMode.PitchAndHold, Verdict.Correct, Verdict.TooShort)]
    [InlineData(NoteReadingMode.PitchAndHoldWithCursor, Verdict.Correct, Verdict.TooShort)]
    [InlineData(NoteReadingMode.PitchAndRhythm, Verdict.Late, Verdict.Correct)]
    [InlineData(NoteReadingMode.PitchHoldAndRhythm, Verdict.Late, Verdict.TooShort)]
    public async Task UpdateAsync_RunInAMode_GradesWhatTheModeGrades(
        NoteReadingMode mode,
        Verdict lateKeyVerdict,
        Verdict shortKeyVerdict)
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var timeline = new NoteTimeline();
        var coordinator = new BrowserPracticeCoordinator(audio, timeline);
        await StartAsync(
            coordinator,
            audio,
            CreateLongScore(noteCount: 2),
            GradingOptions.ForMode(mode, TimeSpan.FromMilliseconds(60)));
        TimeSpan anchor = coordinator.PracticeAnchor;
        foreach ((double start, double end) in ((double, double)[])[(0.4, 0.95), (1, 1.1)])
        {
            PerformedNote key = timeline.Start(new Pitch(NoteLetter.C, 0, 4), anchor + TimeSpan.FromSeconds(start));
            timeline.Complete(key, anchor + TimeSpan.FromSeconds(end));
        }

        audio.CurrentTime = anchor + TimeSpan.FromSeconds(10);
        await coordinator.UpdateAsync();

        Assert.Equal([lateKeyVerdict, shortKeyVerdict], coordinator.Result?.Events.Select(graded => graded.Verdict));
    }

    [Fact]
    public async Task GetVisibleVerdicts_ClockAdvancesBeforeTheNextNoteIsDue_ReusesTheShownVerdicts()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var coordinator = new BrowserPracticeCoordinator(audio, new NoteTimeline());
        Score score = CreateLongScore(noteCount: 2);
        await StartAsync(coordinator, audio, score);
        TimeSpan anchor = coordinator.PracticeAnchor;

        // At 60 BPM each note is missed one beat after its onset.
        audio.CurrentTime = anchor + TimeSpan.FromSeconds(1.1);
        await coordinator.UpdateAsync();
        IReadOnlyDictionary<ScoreNote, Verdict> firstShown = coordinator.GetVisibleVerdicts();
        audio.CurrentTime = anchor + TimeSpan.FromSeconds(1.9);
        await coordinator.UpdateAsync();
        Assert.Same(firstShown, coordinator.GetVisibleVerdicts());

        audio.CurrentTime = anchor + TimeSpan.FromSeconds(2);
        await coordinator.UpdateAsync();
        IReadOnlyDictionary<ScoreNote, Verdict> bothShown = coordinator.GetVisibleVerdicts();
        Assert.Equal(Verdict.Missed, bothShown[score.Measures[0].Notes[1]]);
        Assert.Equal(2, bothShown.Count);
    }

    [Fact]
    public async Task Summary_RunningWithNotesStillAhead_CountsOnlyTheDueNotes()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var coordinator = new BrowserPracticeCoordinator(audio, new NoteTimeline());
        await StartAsync(coordinator, audio, CreateLongScore(noteCount: 4));

        // At 60 BPM the first two notes have closed 2.3 s after the anchor; the last two can still be played.
        audio.CurrentTime = coordinator.PracticeAnchor + TimeSpan.FromSeconds(2.3);
        await coordinator.UpdateAsync();

        Assert.Equal(4, coordinator.Result?.Summary.Counts[Verdict.Missed]);
        Assert.Equal(2, coordinator.Summary?.Counts[Verdict.Missed]);

        await coordinator.AbortAsync();
        Assert.Null(coordinator.Summary);
    }

    [Fact]
    public async Task GetPlayedBarSpans_KeyPlayedThenAborted_ShowsItOnlyWhileTheRunLasts()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var timeline = new NoteTimeline();
        var coordinator = new BrowserPracticeCoordinator(audio, timeline);
        Score score = CreateScore();
        ScorePerformance performance = ScorePerformance.CreateLinear(score);
        await StartAsync(coordinator, audio, score);
        PerformedNote performed = timeline.Start(new Pitch(NoteLetter.C, 0, 4), coordinator.PracticeAnchor);
        timeline.Complete(performed, coordinator.PracticeAnchor + TimeSpan.FromSeconds(0.25));
        audio.CurrentTime = coordinator.PracticeAnchor + TimeSpan.FromSeconds(0.5);
        await coordinator.UpdateAsync();

        PlayedBarSpan span = Assert.Single(coordinator.GetPlayedBarSpans(performance));
        Assert.Equal((0.0, 0.5), (span.StartBeat, span.EndBeat));
        Assert.Same(score.Measures[0].Notes[0], span.WrittenNote);

        await coordinator.AbortAsync();
        Assert.Empty(coordinator.GetPlayedBarSpans(performance));
    }

    [Fact]
    public async Task GetPlayedBarSpans_KeyHeldIntoTheNextMeasure_KeepsItsBarsUntilTheBarline()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var timeline = new NoteTimeline();
        var coordinator = new BrowserPracticeCoordinator(audio, timeline);
        Score score = CreateLongScore(noteCount: 8);
        ScorePerformance performance = ScorePerformance.CreateLinear(score);
        await StartAsync(coordinator, audio, score);
        TimeSpan anchor = coordinator.PracticeAnchor;
        timeline.Start(new Pitch(NoteLetter.C, 0, 4), anchor + TimeSpan.FromSeconds(3));

        // At 60 BPM the first measure ends four seconds after the anchor; the held quarter is graded correct from 3.5 s.
        audio.CurrentTime = anchor + TimeSpan.FromSeconds(3.6);
        await coordinator.UpdateAsync();
        IReadOnlyList<PlayedBarSpan> inFirstMeasure = coordinator.GetPlayedBarSpans(performance);
        audio.CurrentTime = anchor + TimeSpan.FromSeconds(3.9);
        await coordinator.UpdateAsync();
        Assert.Same(inFirstMeasure, coordinator.GetPlayedBarSpans(performance));

        audio.CurrentTime = anchor + TimeSpan.FromSeconds(4.1);
        await coordinator.UpdateAsync();
        Assert.Equal([0, 1], coordinator.GetPlayedBarSpans(performance).Select(span => span.WrittenMeasureIndex));
    }

    [Fact]
    public async Task StartAsync_CustomOnTimeTolerance_UsesOptionsForGrading()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var timeline = new NoteTimeline();
        var coordinator = new BrowserPracticeCoordinator(audio, timeline);
        var options = new GradingOptions { OnTimeTolerance = TimeSpan.FromMilliseconds(100) };
        await StartAsync(coordinator, audio, CreateScore(), options);
        TimeSpan startTime = coordinator.PracticeAnchor + TimeSpan.FromMilliseconds(80);
        var performed = timeline.Start(new Pitch(NoteLetter.C, 0, 4), startTime);
        timeline.Complete(performed, startTime + TimeSpan.FromSeconds(0.5));
        audio.CurrentTime = performed.ReleaseTime!.Value;

        await coordinator.UpdateAsync();

        var result = Assert.IsType<GradingResult>(coordinator.Result);
        Assert.Equal(Verdict.Correct, Assert.Single(result.Events).Verdict);
    }

    [Fact]
    public async Task AbortAndStartAsync_ActiveSession_AbortsAndRetriesFromNewClockAnchor()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var coordinator = new BrowserPracticeCoordinator(audio, new NoteTimeline());
        var score = CreateScore();
        await StartAsync(coordinator, audio, score);

        await coordinator.AbortAsync();
        audio.CurrentTime = TimeSpan.FromSeconds(20);
        await StartAsync(coordinator, audio, score);

        Assert.Equal(PracticeSessionState.CountingIn, coordinator.State);
        Assert.Equal(TimeSpan.FromSeconds(22.05), coordinator.PracticeAnchor);
        Assert.Equal(3, audio.StopCount);
    }

    [Fact]
    public async Task GetNextPitches_BeforeStartCountInAndAfterAbort_FollowsSessionLifecycle()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var coordinator = new BrowserPracticeCoordinator(audio, new NoteTimeline());
        Assert.Empty(coordinator.GetNextPitches());

        await StartAsync(coordinator, audio, CreateScore());
        Assert.Equal([60], coordinator.GetNextPitches().Select(pitch => pitch.MidiNumber));

        await coordinator.AbortAsync();
        Assert.Empty(coordinator.GetNextPitches());
    }

    [Fact]
    public async Task UpdateAsync_LongRun_GradesNotesTheTimelineHasPruned()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var timeline = new NoteTimeline();
        var coordinator = new BrowserPracticeCoordinator(audio, timeline);
        Score score = CreateLongScore(noteCount: 20);
        await StartAsync(coordinator, audio, score);

        await PlayPerfectly(coordinator, audio, timeline, noteCount: 20);

        Assert.Equal(PracticeSessionState.Finished, coordinator.State);
        Assert.Equal(20, coordinator.Result?.Summary.Counts[Verdict.Correct]);
        Assert.Equal(0, coordinator.Result?.Summary.Counts[Verdict.Missed]);
    }

    [Fact]
    public async Task UpdateAsync_LongRunWithUnplayedNotes_StillGradesThoseNotesMissed()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var timeline = new NoteTimeline();
        var coordinator = new BrowserPracticeCoordinator(audio, timeline);
        await StartAsync(coordinator, audio, CreateLongScore(noteCount: 20));

        // Notes 4 and 5 are a gap in the performance and note 13 is a lone missed note; all three are older than the
        // timeline's retention window by the time the run finishes, as are the notes that were played.
        await PlayPerfectly(coordinator, audio, timeline, noteCount: 20, skippedNoteIndexes: [4, 5, 13]);

        Assert.Equal(PracticeSessionState.Finished, coordinator.State);
        Assert.Equal(17, coordinator.Result?.Summary.Counts[Verdict.Correct]);
        Assert.Equal(3, coordinator.Result?.Summary.Counts[Verdict.Missed]);
        Assert.Equal(0, coordinator.Result?.Summary.Counts[Verdict.Extra]);
    }

    [Fact]
    public async Task AbortAsync_CapturedNotes_AreNotCarriedIntoTheNextRun()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var timeline = new NoteTimeline();
        var coordinator = new BrowserPracticeCoordinator(audio, timeline);
        Score score = CreateScore();
        await StartAsync(coordinator, audio, score);
        var oldNote = timeline.Start(new Pitch(NoteLetter.C, 0, 4), coordinator.PracticeAnchor);
        timeline.Complete(oldNote, coordinator.PracticeAnchor + TimeSpan.FromSeconds(0.5));
        audio.CurrentTime = oldNote.ReleaseTime!.Value;
        await coordinator.UpdateAsync();
        await coordinator.AbortAsync();
        timeline.Remove([oldNote]);

        audio.CurrentTime = TimeSpan.FromSeconds(40);
        await StartAsync(coordinator, audio, score);
        audio.CurrentTime = coordinator.PracticeAnchor + TimeSpan.FromSeconds(3);
        await coordinator.UpdateAsync();

        Assert.Equal(1, coordinator.Result?.Summary.Counts[Verdict.Missed]);
        Assert.Equal(0, coordinator.Result?.Summary.Counts[Verdict.Extra]);
    }

    internal static Score CreateLongScore(int noteCount) =>
        new(
            "long practice",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(60),
            0,
            Enumerable.Range(0, (noteCount + 3) / 4)
                .Select(measureIndex => new ScoreMeasure(
                    Enumerable.Range(0, 4)
                        .Where(beat => (measureIndex * 4) + beat < noteCount)
                        .Select(beat => new ScoreNote(
                            new Pitch(NoteLetter.C, 0, 4),
                            new NoteValue(4),
                            measureIndex,
                            beat,
                            Staff.Treble))
                        .ToArray(),
                    []))
                .ToArray());

    private static async Task PlayPerfectly(
        BrowserPracticeCoordinator coordinator,
        FakePracticeAudio audio,
        NoteTimeline timeline,
        int noteCount,
        IReadOnlyCollection<int>? skippedNoteIndexes = null)
    {
        TimeSpan anchor = coordinator.PracticeAnchor;
        for (int index = 0; index < noteCount; index++)
        {
            TimeSpan start = anchor + TimeSpan.FromSeconds(index);
            audio.CurrentTime = start;
            await coordinator.UpdateAsync();
            if (skippedNoteIndexes?.Contains(index) == true)
            {
                continue;
            }

            var performed = timeline.Start(new Pitch(NoteLetter.C, 0, 4), start);
            audio.CurrentTime = start + TimeSpan.FromSeconds(0.5);
            timeline.Complete(performed, audio.CurrentTime);
            await coordinator.UpdateAsync();
        }

        audio.CurrentTime = anchor + TimeSpan.FromSeconds(noteCount + 2);
        await coordinator.UpdateAsync();
    }

    private static Score CreateScore() =>
        new(
            "practice",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure(
                    [new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble)],
                    []),
            ]);

    // Treble C5 and E5 on the first beats of two measures; bass C3 (half) and G2 under the first, C3 on beat 2 of the second.
    private static Score CreateTwoStaffScore() =>
        new(
            "two staves",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure(
                    [
                        new ScoreNote(new Pitch(NoteLetter.C, 0, 5), new NoteValue(4), 0, 0, Staff.Treble),
                        new ScoreNote(new Pitch(NoteLetter.C, 0, 3), new NoteValue(2), 0, 0, Staff.Bass),
                        new ScoreNote(new Pitch(NoteLetter.G, 0, 2), new NoteValue(4), 0, 2, Staff.Bass),
                    ],
                    []),
                new ScoreMeasure(
                    [
                        new ScoreNote(new Pitch(NoteLetter.E, 0, 5), new NoteValue(4), 1, 0, Staff.Treble),
                        new ScoreNote(new Pitch(NoteLetter.C, 0, 3), new NoteValue(4), 1, 1, Staff.Bass),
                    ],
                    []),
            ]);

    // As the page starts a run: the count-in's first click is due a moment after the audio clock.
    private static ValueTask StartAsync(
        BrowserPracticeCoordinator coordinator,
        FakePracticeAudio audio,
        Score score,
        GradingOptions? gradingOptions = null) =>
        coordinator.StartAsync(
            score,
            gradingOptions ?? new GradingOptions(),
            _ => ValueTask.FromResult(audio.CurrentTime + TimeSpan.FromMilliseconds(50)));

    private sealed class FakePracticeAudio(TimeSpan currentTime) : IBrowserScoreAudio
    {
        internal TimeSpan CurrentTime { get; set; } = currentTime;

        internal IReadOnlyList<BrowserScoreAudioEvent> ScheduledEvents { get; private set; } = [];

        internal int StopCount { get; private set; }

        public ValueTask<TimeSpan> GetCurrentTimeAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(CurrentTime);

        internal double? ScheduledVolume { get; private set; }

        public ValueTask ScheduleScoreAsync(
            IReadOnlyList<BrowserScoreAudioEvent> events,
            double volume = 1,
            CancellationToken cancellationToken = default)
        {
            ScheduledEvents = events;
            ScheduledVolume = volume;
            return ValueTask.CompletedTask;
        }

        public ValueTask<TimeSpan> ScheduleScoreAheadAsync(
            IReadOnlyList<BrowserScoreAudioEvent> events,
            TimeSpan lead,
            ScoreClick? click = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask StopScoreAsync(CancellationToken cancellationToken = default)
        {
            StopCount++;
            return ValueTask.CompletedTask;
        }
    }
}
