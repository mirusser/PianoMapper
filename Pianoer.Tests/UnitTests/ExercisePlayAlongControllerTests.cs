using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Audio;
using Pianoer.Web.Playback;
using Pianoer.Web.Practice;

namespace Pianoer.Tests.UnitTests;

public sealed class ExercisePlayAlongControllerTests
{
    private static readonly TimeSpan Tolerance = TimeSpan.FromMilliseconds(60);

    [Fact]
    public async Task StartAsync_PlayAlongExercise_StartsTheCountInOnTheExerciseScore()
    {
        Fixture fixture = CreateFixture();

        await fixture.Controller.StartAsync(Tolerance);

        Assert.Equal(PracticeSessionState.CountingIn, fixture.Practice.State);
        Assert.True(fixture.Controller.IsRunning);
        // 4/4 at 120 pulses: the one-measure count-in is 2 s, from the audio clock plus the 50 ms scheduling lead.
        Assert.Equal(TimeSpan.FromSeconds(12.05), fixture.Practice.PracticeAnchor);
        Assert.Equal(SightReadingExercisePhase.Active, fixture.Exercise.Phase);
    }

    [Fact]
    public async Task UpdateAsync_CountInOnly_SilencesTheClickWhenTheGradedRunStarts()
    {
        Fixture fixture = CreateFixture();
        fixture.Exercise.SetMetronome(ExerciseMetronome.CountInOnly);

        await fixture.Controller.StartAsync(Tolerance);

        Assert.Empty(fixture.Audio.ScheduledEvents);
        Assert.Equal(PracticeSessionState.CountingIn, fixture.Practice.State);
        Assert.Equal(1, fixture.MetronomeAudio.Volume);

        fixture.Audio.CurrentTime = fixture.Practice.PracticeAnchor;
        await fixture.Controller.UpdateAsync();

        Assert.Equal(PracticeSessionState.Running, fixture.Practice.State);
        Assert.Equal(0, fixture.MetronomeAudio.Volume);
    }

    /// <summary>The run is timed by the metronome's beats, so they go on without their sound.</summary>
    [Fact]
    public async Task StartAsync_MetronomeOff_CountsInOnTheSameBeatsWithoutSound()
    {
        Fixture fixture = CreateFixture();
        fixture.Exercise.SetMetronome(ExerciseMetronome.Off);

        await fixture.Controller.StartAsync(Tolerance);

        Assert.Equal(PracticeSessionState.CountingIn, fixture.Practice.State);
        Assert.Equal(TimeSpan.FromSeconds(12.05), fixture.Practice.PracticeAnchor);
        Assert.Equal(TimeSpan.FromSeconds(10.05), fixture.MetronomeAudio.Anchor);
        Assert.Equal(0, fixture.MetronomeAudio.Volume);
    }

    [Theory]
    [InlineData(NoteReadingMode.PitchAndHold, ExerciseMetronome.On, false)]
    [InlineData(NoteReadingMode.PitchAndHold, ExerciseMetronome.Off, true)]
    // Nothing counts a wait-for-me run in.
    [InlineData(NoteReadingMode.PitchAndRhythm, ExerciseMetronome.CountInOnly, true)]
    // The metronome beside a pitch-only exercise is the learner's own.
    [InlineData(NoteReadingMode.PitchAndOrder, ExerciseMetronome.Off, false)]
    public void IsClickSilent_WaitForMeRun_FollowsTheChoiceUntilTheRunEnds(
        NoteReadingMode mode, ExerciseMetronome choice, bool expected)
    {
        Fixture fixture = CreateFixture(mode, pacing: ExercisePacing.WaitForMe);
        fixture.Exercise.SetMetronome(choice);

        Assert.Equal(expected, fixture.Controller.IsClickSilent);

        fixture.Exercise.End();
        Assert.False(fixture.Controller.IsClickSilent);
    }

    [Fact]
    public async Task StartAsync_MetronomeOn_OneClickTrackAnchoredAtThePracticeStart()
    {
        Fixture fixture = CreateFixture();

        await fixture.Controller.StartAsync(Tolerance);

        // One click track: the practice schedules no beeps of its own and the metronome grid starts exactly where
        // the practice started, so the beat after the one-measure count-in is the graded anchor.
        Assert.Empty(fixture.Audio.ScheduledEvents);
        Assert.True(fixture.Click.IsRunning);
        TimeSpan practiceStart = fixture.Practice.PracticeAnchor - TimeSpan.FromSeconds(2);
        Assert.Equal(practiceStart, fixture.MetronomeAudio.Anchor);
        Assert.Equal(TimeSpan.FromMilliseconds(500), fixture.MetronomeAudio.BeatDuration);
        Assert.Equal(4, fixture.MetronomeAudio.BeatsPerMeasure);
    }

    [Fact]
    public async Task StartAsync_MetronomeOn_ClickBeatsAndTheGradedAnchorNeverDrift()
    {
        Fixture fixture = CreateFixture(tempoPulses: 90);
        await fixture.Controller.StartAsync(Tolerance);
        MetronomeGrid grid = fixture.Metronome.Grid!;

        TimeSpan anchorBeat = grid.GetBeatTime(fixture.Exercise.Score!.TimeSignature.Numerator);

        Assert.Equal(fixture.Practice.PracticeAnchor, anchorBeat);
        Assert.Equal(TimeSpan.Zero, grid.GetDeviation(fixture.Practice.PracticeAnchor));
        for (int promptBeat = 0; promptBeat < 12; promptBeat++)
        {
            TimeSpan expectedOnset = fixture.Practice.PracticeAnchor +
                MusicalTime.BeatsToDuration(promptBeat, fixture.Exercise.Score.Tempo);
            // At 90 pulses a beat is 666.67 ms, which is not a whole number of ticks: allow the rounding, no more.
            Assert.True(grid.GetDeviation(expectedOnset).Duration() < TimeSpan.FromMicroseconds(1));
        }
    }

    [Fact]
    public async Task StartAsync_MetronomeOn_FinishingTheRunStopsTheClick()
    {
        Fixture fixture = CreateFixture();
        await fixture.Controller.StartAsync(Tolerance);

        await fixture.PlayAsync(skippedPromptIndex: null, states: []);

        Assert.Equal(SightReadingExercisePhase.Review, fixture.Exercise.Phase);
        Assert.False(fixture.Click.IsRunning);
        Assert.False(fixture.MetronomeAudio.IsRunning);
    }

    [Fact]
    public async Task AbortAsync_WithTheClickRunning_StopsTheClick()
    {
        Fixture fixture = CreateFixture();
        await fixture.Controller.StartAsync(Tolerance);

        await fixture.Controller.AbortAsync();

        Assert.False(fixture.Click.IsRunning);
        Assert.False(fixture.MetronomeAudio.IsRunning);
    }

    [Fact]
    public async Task AbortAsync_ManualMetronomeStartedMeanwhile_IsLeftRunning()
    {
        Fixture fixture = CreateFixture();
        await fixture.Controller.StartAsync(Tolerance);
        await fixture.Metronome.StopAsync();
        await fixture.Metronome.StartAsync(new TimeSignature(3, new NoteValue(4)), new Tempo(100));

        await fixture.Controller.AbortAsync();

        Assert.True(fixture.Metronome.IsRunning);
    }

    [Fact]
    public async Task UpdateAsync_FullPerfectRun_FinishesMapsResultsAndMovesTheExerciseToReview()
    {
        Fixture fixture = CreateFixture();
        await fixture.Controller.StartAsync(Tolerance);
        var states = new List<PracticeSessionState> { fixture.Practice.State };

        await fixture.PlayAsync(skippedPromptIndex: null, states);

        Assert.Equal(
            [PracticeSessionState.CountingIn, PracticeSessionState.Running, PracticeSessionState.Finished],
            states.Distinct());
        Assert.Equal(SightReadingExercisePhase.Review, fixture.Exercise.Phase);
        Assert.Equal(fixture.Exercise.PromptCount, fixture.Exercise.PromptResults.Count);
        Assert.All(fixture.Exercise.PromptResults, result => Assert.True(result.IsFirstTryCorrect));
        Assert.False(fixture.Controller.IsRunning);
        Assert.False(fixture.Exercise.HasMissedPrompts);
        SightReadingSessionSummary? summary = fixture.Exercise.ConsumeCompletionSummary();
        Assert.Equal("playAlong", summary?.Pacing);
    }

    [Fact]
    public async Task UpdateAsync_SkippedNote_IsGradedMissedAndTheRunStillFinishes()
    {
        Fixture fixture = CreateFixture();
        await fixture.Controller.StartAsync(Tolerance);

        await fixture.PlayAsync(skippedPromptIndex: 2, states: []);

        Assert.Equal(SightReadingExercisePhase.Review, fixture.Exercise.Phase);
        NoteReadingPromptResult skipped = fixture.Exercise.PromptResults[2];
        Assert.True(skipped.WasMissed);
        Assert.False(skipped.IsFirstTryCorrect);
        Assert.Equal(1, fixture.Exercise.PromptResults.Count(result => result.WasMissed));
        Assert.True(fixture.Exercise.HasMissedPrompts);
    }

    [Fact]
    public async Task UpdateAsync_LongSlowRun_KeepsEveryEarlyNote()
    {
        Fixture fixture = CreateFixture(tempoPulses: 40, promptCount: 16);
        await fixture.Controller.StartAsync(Tolerance);

        await fixture.PlayAsync(skippedPromptIndex: null, states: []);

        // 16 quarter notes at 40 pulses last 24 s, longer than the timeline retains finished notes.
        Assert.All(fixture.Exercise.PromptResults, result => Assert.True(result.IsFirstTryCorrect));
        Assert.Equal(16, fixture.Exercise.PromptResults.Count);
    }

    [Fact]
    public async Task UpdateAsync_RhythmOnlyMode_AcceptsAnyKey()
    {
        Fixture fixture = CreateFixture(mode: NoteReadingMode.RhythmOnly);
        await fixture.Controller.StartAsync(Tolerance);

        await fixture.PlayAsync(skippedPromptIndex: null, states: [], pitchOverride: new Pitch(NoteLetter.F, 1, 2));

        Assert.All(fixture.Exercise.PromptResults, result =>
        {
            Assert.True(result.IsFirstTryCorrect);
            Assert.Empty(result.WrongPlayedPitches);
        });
    }

    [Fact]
    public async Task UpdateAsync_PitchGradedModeWithWrongKeys_ReportsWrongPlayedPitches()
    {
        Fixture fixture = CreateFixture(mode: NoteReadingMode.PitchAndRhythm);
        await fixture.Controller.StartAsync(Tolerance);

        await fixture.PlayAsync(skippedPromptIndex: null, states: [], pitchOverride: new Pitch(NoteLetter.F, 1, 2));

        Assert.All(fixture.Exercise.PromptResults, result => Assert.False(result.IsPitchFirstTryCorrect));
    }

    [Fact]
    public async Task UpdateAsync_ModeChangedMidRun_GradesTheRunWithTheModeItStartedWith()
    {
        Fixture fixture = CreateFixture(mode: NoteReadingMode.RhythmOnly);
        await fixture.Controller.StartAsync(Tolerance);

        fixture.Exercise.SetMode(NoteReadingMode.PitchAndRhythm);
        await fixture.PlayAsync(skippedPromptIndex: 2, states: []);

        // In rhythm only a skipped note is an onset miss and no pitch miss; a pitch graded mode would count it as both.
        Assert.Equal(SightReadingExercisePhase.Review, fixture.Exercise.Phase);
        NoteReadingPromptResult skipped = fixture.Exercise.PromptResults[2];
        Assert.Equal(Verdict.Missed, skipped.OnsetVerdict);
        Assert.True(skipped.IsPitchFirstTryCorrect);
        Assert.Equal("RhythmOnly", fixture.Exercise.ConsumeCompletionSummary()?.Mode.ToString());
    }

    [Fact]
    public async Task UpdateAsync_PacingChangedMidRun_StillCompletesTheRunAsPlayAlong()
    {
        Fixture fixture = CreateFixture();
        await fixture.Controller.StartAsync(Tolerance);

        fixture.Exercise.SetPacing(ExercisePacing.WaitForMe);
        await fixture.PlayAsync(skippedPromptIndex: 2, states: []);

        Assert.Equal(SightReadingExercisePhase.Review, fixture.Exercise.Phase);
        Assert.True(fixture.Exercise.PromptResults[2].WasMissed);
        Assert.Equal("playAlong", fixture.Exercise.ConsumeCompletionSummary()?.Pacing);
    }

    /// <summary>
    /// Pitch + rhythm does not grade how long a key is held, so a prompt played on time with the right key is correct however
    /// soon it is released, as in Wait for me; a mode that grades holds shows it too short.
    /// </summary>
    [Theory]
    [InlineData(NoteReadingMode.PitchAndRhythm, Verdict.Correct)]
    [InlineData(NoteReadingMode.PitchHoldAndRhythm, Verdict.TooShort)]
    public async Task GetVisibleVerdicts_FinishedRunWithKeysReleasedEarly_JudgesHoldsOnlyWhereTheModeDoes(
        NoteReadingMode mode,
        Verdict expectedVerdict)
    {
        Fixture fixture = CreateFixture(mode: mode);
        await fixture.Controller.StartAsync(Tolerance);
        await fixture.PlayAsync(skippedPromptIndex: 2, states: [], holdFraction: 0.2);

        IReadOnlyDictionary<ScoreNote, Verdict> verdicts = fixture.Practice.GetVisibleVerdicts();

        Assert.Equal(SightReadingExercisePhase.Review, fixture.Exercise.Phase);
        for (int prompt = 0; prompt < fixture.Exercise.PromptResults.Count; prompt++)
        {
            Assert.All(
                fixture.Exercise.PromptResults[prompt].ExpectedSourceNotes,
                note => Assert.Equal(prompt == 2 ? Verdict.Missed : expectedVerdict, verdicts[note]));
        }
    }

    [Fact]
    public async Task VisibleCursorBeats_CountIn_HasNoCursorLine()
    {
        Fixture fixture = CreateFixture();
        await fixture.Controller.StartAsync(Tolerance);
        fixture.Audio.CurrentTime = fixture.Practice.PracticeAnchor - TimeSpan.FromSeconds(1);
        await fixture.Controller.UpdateAsync();

        Assert.Equal(PracticeSessionState.CountingIn, fixture.Controller.State);
        Assert.Null(fixture.Controller.VisibleCursorBeats);
    }

    [Fact]
    public async Task VisibleCursorBeats_WhileTheRunIsGoing_FollowsThePracticeCursor()
    {
        Fixture fixture = CreateFixture();
        await fixture.Controller.StartAsync(Tolerance);
        fixture.Audio.CurrentTime = fixture.Practice.PracticeAnchor + TimeSpan.FromSeconds(1.2);
        await fixture.Controller.UpdateAsync();

        Assert.Equal(PracticeSessionState.Running, fixture.Controller.State);
        Assert.Equal(fixture.Controller.CursorBeats, fixture.Controller.VisibleCursorBeats);
        Assert.True(fixture.Controller.VisibleCursorBeats > 0);
    }

    [Fact]
    public async Task UpdateAsync_PlayAlongInProgress_ReportsEntrancesThatHavePassed()
    {
        Fixture fixture = CreateFixture();
        await fixture.Controller.StartAsync(Tolerance);
        fixture.Audio.CurrentTime = fixture.Practice.PracticeAnchor + TimeSpan.FromSeconds(1.2);

        await fixture.Controller.UpdateAsync();

        Assert.InRange(fixture.Exercise.CompletedPromptCount, 1, fixture.Exercise.PromptCount - 1);
        Assert.Equal(SightReadingExercisePhase.Active, fixture.Exercise.Phase);
    }

    [Fact]
    public async Task UpdateAsync_FinalHeldNote_WaitsForReleaseBeforeCompletingTheRun()
    {
        Fixture fixture = CreateFixture();
        await fixture.Controller.StartAsync(Tolerance);
        Score score = fixture.Exercise.Score!;
        ScoreEvent last = ScoreDerivation.Flatten(score).Last();
        TimeSpan start = fixture.Practice.PracticeAnchor +
            MusicalTime.BeatsToDuration(last.OnsetBeats, score.Tempo);
        PerformedNote held = fixture.Timeline.Start(last.Pitch, start);
        fixture.Audio.CurrentTime = fixture.Practice.PracticeAnchor +
            MusicalTime.BeatsToDuration(last.OnsetBeats + last.DurationBeats, score.Tempo) +
            TimeSpan.FromMilliseconds(200);

        await fixture.Controller.UpdateAsync();

        Assert.Equal(PracticeSessionState.Running, fixture.Practice.State);
        Assert.Equal(SightReadingExercisePhase.Active, fixture.Exercise.Phase);

        fixture.Timeline.Complete(held, fixture.Audio.CurrentTime);
        await fixture.Controller.UpdateAsync();

        Assert.Equal(SightReadingExercisePhase.Review, fixture.Exercise.Phase);
        Assert.Equal(Verdict.Correct, fixture.Exercise.PromptResults[^1].DurationVerdict);
    }

    [Fact]
    public async Task VisibleCursorBeats_OnceTheRunHasFinishedAndTheExerciseIsInReview_HasNoCursorLine()
    {
        // The line used to stay at the end of the score in review.
        Fixture fixture = CreateFixture();
        await fixture.Controller.StartAsync(Tolerance);

        await fixture.PlayAsync(skippedPromptIndex: null, states: []);

        Assert.Equal(PracticeSessionState.Finished, fixture.Controller.State);
        Assert.Equal(SightReadingExercisePhase.Review, fixture.Exercise.Phase);
        Assert.Null(fixture.Controller.VisibleCursorBeats);
    }

    [Fact]
    public async Task AbortAsync_MidRun_ReturnsToIdleWithoutCompletingTheExercise()
    {
        Fixture fixture = CreateFixture();
        await fixture.Controller.StartAsync(Tolerance);
        fixture.Audio.CurrentTime = fixture.Practice.PracticeAnchor + TimeSpan.FromSeconds(1);
        await fixture.Controller.UpdateAsync();

        await fixture.Controller.AbortAsync();

        Assert.Equal(PracticeSessionState.Idle, fixture.Practice.State);
        Assert.False(fixture.Controller.IsRunning);
        Assert.Equal(SightReadingExercisePhase.Active, fixture.Exercise.Phase);
        Assert.Empty(fixture.Exercise.PromptResults);
        Assert.Empty(fixture.Controller.GetNextPitches());
        Assert.Null(fixture.Exercise.ConsumeCompletionSummary());
    }

    [Fact]
    public async Task GetNextPitches_WhileRunning_ExposesTheUpcomingPrompt()
    {
        Fixture fixture = CreateFixture();
        await fixture.Controller.StartAsync(Tolerance);
        ScoreEvent first = ScoreDerivation.Flatten(fixture.Exercise.Score!)[0];

        Assert.Equal([first.Pitch], fixture.Controller.GetNextPitches());

        fixture.Audio.CurrentTime = fixture.Practice.PracticeAnchor + TimeSpan.FromSeconds(0.4);
        await fixture.Controller.UpdateAsync();
        ScoreEvent second = ScoreDerivation.Flatten(fixture.Exercise.Score!)[1];

        Assert.Equal([second.Pitch], fixture.Controller.GetNextPitches());
    }

    [Fact]
    public async Task StartAsync_WithoutExerciseOrWithWaitForMePacing_Throws()
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var practice = new BrowserPracticeCoordinator(audio, new NoteTimeline());
        var exercise = new SightReadingExerciseCoordinator(new NoteReadingSession());
        var controller = new ExercisePlayAlongController(
            practice,
            exercise,
            new ExerciseClick(new BrowserMetronome(new FakeMetronomeAudio(audio))));

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await controller.StartAsync(Tolerance));

        exercise.SetMode(NoteReadingMode.PitchAndOrder);
        exercise.SetPacing(ExercisePacing.PlayAlong);
        exercise.Generate(new Random(3), Tolerance);

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await controller.StartAsync(Tolerance));
        Assert.Equal(PracticeSessionState.Idle, practice.State);
    }

    [Fact]
    public async Task UpdateAsync_AfterCompletion_DoesNotCompleteTheExerciseTwice()
    {
        Fixture fixture = CreateFixture();
        await fixture.Controller.StartAsync(Tolerance);
        await fixture.PlayAsync(skippedPromptIndex: null, states: []);
        fixture.Exercise.ConsumeCompletionSummary();

        bool stillRunning = await fixture.Controller.UpdateAsync();

        Assert.False(stillRunning);
        Assert.Null(fixture.Exercise.ConsumeCompletionSummary());
        Assert.Equal(SightReadingExercisePhase.Review, fixture.Exercise.Phase);
    }

    private static Fixture CreateFixture(
        NoteReadingMode mode = NoteReadingMode.PitchHoldAndRhythm,
        int tempoPulses = 120,
        int promptCount = 8,
        ExercisePacing pacing = ExercisePacing.PlayAlong)
    {
        var audio = new FakePracticeAudio(TimeSpan.FromSeconds(10));
        var timeline = new NoteTimeline();
        var practice = new BrowserPracticeCoordinator(audio, timeline);
        var metronomeAudio = new FakeMetronomeAudio(audio);
        var metronome = new BrowserMetronome(metronomeAudio);
        var click = new ExerciseClick(metronome);
        var exercise = new SightReadingExerciseCoordinator(new NoteReadingSession());
        exercise.SetMode(mode);
        exercise.SetPacing(pacing);
        exercise.SetTempoPulsesPerMinute(tempoPulses);
        exercise.SetPromptCountOption(promptCount);
        exercise.Generate(new Random(5), Tolerance);
        var controller = new ExercisePlayAlongController(practice, exercise, click);
        metronome.IsSilenced = () => controller.IsClickSilent;
        return new Fixture(
            audio,
            timeline,
            practice,
            exercise,
            controller,
            metronomeAudio,
            metronome,
            click);
    }

    private sealed record Fixture(
        FakePracticeAudio Audio,
        NoteTimeline Timeline,
        BrowserPracticeCoordinator Practice,
        SightReadingExerciseCoordinator Exercise,
        ExercisePlayAlongController Controller,
        FakeMetronomeAudio MetronomeAudio,
        BrowserMetronome Metronome,
        ExerciseClick Click)
    {
        /// <summary>Plays the exercise on time, one tick per half beat, optionally skipping a prompt.</summary>
        internal async Task PlayAsync(
            int? skippedPromptIndex,
            List<PracticeSessionState> states,
            Pitch? pitchOverride = null,
            double holdFraction = 1.0)
        {
            Score score = Exercise.Score!;
            IReadOnlyList<IReadOnlyList<ScoreEvent>> prompts =
                ScoreDerivation.GroupByOnset(ScoreDerivation.Flatten(score));
            TimeSpan anchor = Practice.PracticeAnchor;
            TimeSpan beat = MusicalTime.BeatsToDuration(1, score.Tempo);
            var pending = new List<(TimeSpan Start, TimeSpan Release, Pitch Pitch)>();
            for (int index = 0; index < prompts.Count; index++)
            {
                if (index == skippedPromptIndex)
                {
                    continue;
                }

                foreach (ScoreEvent scoreEvent in prompts[index])
                {
                    TimeSpan start = anchor + MusicalTime.BeatsToDuration(scoreEvent.OnsetBeats, score.Tempo);
                    pending.Add((start, start + (MusicalTime.BeatsToDuration(scoreEvent.DurationBeats, score.Tempo) * holdFraction), pitchOverride ?? scoreEvent.Pitch));
                }
            }

            TimeSpan end = anchor + MusicalTime.BeatsToDuration(prompts[^1][0].OnsetBeats + 2, score.Tempo) + TimeSpan.FromSeconds(1);
            var started = new Dictionary<int, PerformedNote>();
            for (TimeSpan now = Audio.CurrentTime; now <= end; now += beat / 2)
            {
                Audio.CurrentTime = now;
                for (int index = 0; index < pending.Count; index++)
                {
                    if (!started.ContainsKey(index) && pending[index].Start <= now)
                    {
                        started[index] = Timeline.Start(pending[index].Pitch, pending[index].Start);
                    }
                    else if (started.TryGetValue(index, out PerformedNote? note) &&
                        note.ReleaseTime is null &&
                        pending[index].Release <= now)
                    {
                        Timeline.Complete(note, pending[index].Release);
                    }
                }

                bool running = await Controller.UpdateAsync();
                states.Add(Practice.State);
                if (!running)
                {
                    break;
                }
            }
        }
    }

    private sealed class FakeMetronomeAudio(FakePracticeAudio clock) : IBrowserMetronomeAudio
    {
        internal bool IsRunning { get; private set; }

        internal TimeSpan? Anchor { get; private set; }

        internal TimeSpan? BeatDuration { get; private set; }

        internal int? BeatsPerMeasure { get; private set; }

        internal double? Volume { get; private set; }

        public ValueTask MoveMetronomeDownbeatAsync(int beats, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;

        public ValueTask StartMetronomeAlongAsync(
            TimeSpan lead,
            IReadOnlyList<MetronomeClickSection> sections,
            double volume,
            MetronomeTimbre timbre,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask<TimeSpan> StartMetronomeRunAsync(
            TimeSpan lead,
            IReadOnlyList<MetronomeClickSection> sections,
            double volume,
            MetronomeTimbre timbre,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Only a loaded score runs in sections.");

        public async ValueTask<TimeSpan> StartMetronomeAheadAsync(
            TimeSpan lead,
            TimeSpan beatDuration,
            int beatsPerMeasure,
            IReadOnlyList<int> groupStartBeatIndices,
            double volume,
            MetronomeTimbre timbre,
            int? beatCount = null,
            CancellationToken cancellationToken = default)
        {
            TimeSpan anchor = clock.CurrentTime + lead;
            await StartMetronomeAsync(
                anchor, beatDuration, beatsPerMeasure, groupStartBeatIndices, volume, timbre, beatCount, cancellationToken);
            return anchor;
        }

        public ValueTask StartMetronomeAsync(
            TimeSpan anchor,
            TimeSpan beatDuration,
            int beatsPerMeasure,
            IReadOnlyList<int> groupStartBeatIndices,
            double volume,
            MetronomeTimbre timbre,
            int? beatCount = null,
            CancellationToken cancellationToken = default)
        {
            IsRunning = true;
            Anchor = anchor;
            BeatDuration = beatDuration;
            BeatsPerMeasure = beatsPerMeasure;
            Volume = volume;
            return ValueTask.CompletedTask;
        }

        public ValueTask StopMetronomeAsync(CancellationToken cancellationToken = default)
        {
            IsRunning = false;
            return ValueTask.CompletedTask;
        }

        public ValueTask SetMetronomeSoundAsync(
            double volume,
            MetronomeTimbre timbre,
            CancellationToken cancellationToken = default)
        {
            Volume = volume;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakePracticeAudio(TimeSpan currentTime) : IBrowserScoreAudio
    {
        internal TimeSpan CurrentTime { get; set; } = currentTime;

        internal IReadOnlyList<BrowserScoreAudioEvent> ScheduledEvents { get; private set; } = [];

        public ValueTask<TimeSpan> GetCurrentTimeAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(CurrentTime);

        public ValueTask ScheduleScoreAsync(
            IReadOnlyList<BrowserScoreAudioEvent> events,
            double volume = 1,
            CancellationToken cancellationToken = default)
        {
            ScheduledEvents = events;
            return ValueTask.CompletedTask;
        }

        public ValueTask<TimeSpan> ScheduleScoreAheadAsync(
            IReadOnlyList<BrowserScoreAudioEvent> events,
            TimeSpan lead,
            ScoreClick? click = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public ValueTask StopScoreAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    }
}
