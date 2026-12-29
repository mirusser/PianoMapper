using PianoMapper.Music;
using PianoMapper.Web.Audio;
using PianoMapper.Web.Playback;

namespace PianoMapper.Tests.UnitTests;

public sealed class BrowserScorePlaybackTests
{
    [Theory]
    [InlineData(null, 2)]
    [InlineData(Staff.Treble, 1)]
    [InlineData(Staff.Bass, 1)]
    public async Task StartAsync_SelectedStaff_SchedulesOnlyItsNotesAndKeepsFullTimeline(Staff? staff, int expectedCount)
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);
        var treble = new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble);
        var bass = new ScoreNote(new Pitch(NoteLetter.C, 0, 3), new NoteValue(4), 0, 3, Staff.Bass);
        var score = new Score("Staff", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0,
            [new ScoreMeasure([treble, bass], [])]);

        await playback.StartAsync(score, staff);

        Assert.Equal(expectedCount, audio.ScheduledEvents.Count);
        if (staff.HasValue)
        {
            Assert.Equal((staff == Staff.Treble ? treble : bass).Pitch.Frequency,
                Assert.Single(audio.ScheduledEvents).Frequency);
        }

        Assert.Equal(12.05, playback.GetCursorAnchor()!.Value.CompletionSeconds, 6);
    }

    [Fact]
    public async Task ResumeAsync_SelectedStaff_KeepsFilteringDuringSilentTail()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);
        var score = new Score("Staff", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0,
            [new ScoreMeasure(
                [new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
                 new ScoreNote(new Pitch(NoteLetter.C, 0, 3), new NoteValue(4), 0, 3, Staff.Bass)], [])]);
        await playback.StartAsync(score, Staff.Treble);
        await playback.PauseAsync(TimeSpan.FromSeconds(11.05));
        audio.PickedAnchor = TimeSpan.FromSeconds(20);

        await playback.ResumeAsync(score, Staff.Treble);

        Assert.Empty(audio.ScheduledEvents);
        Assert.True(playback.IsActive);
        Assert.Equal(21, playback.GetCursorAnchor()!.Value.CompletionSeconds, 6);
    }

    [Fact]
    public async Task StartAsync_EmptySelectedStaff_KeepsTimelineForSilentPassage()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);

        await playback.StartAsync(CreateFourNoteScore(), Staff.Bass);

        Assert.Empty(audio.ScheduledEvents);
        Assert.True(playback.IsActive);
        Assert.Equal(12.05, playback.GetCursorAnchor()!.Value.CompletionSeconds, 6);
    }

    [Fact]
    public async Task StartAsync_SelectedStaff_FollowsWrittenRepeats()
    {
        Score written = RepeatTestScores.Parse("|:m m:| m");
        Score played = ScorePerformance.Create(written, written, 0, 2).Played;
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);

        await playback.StartAsync(played, Staff.Treble);

        Assert.Equal(20, audio.ScheduledEvents.Count);
        Assert.Equal(
            [.. Enumerable.Repeat(RepeatTestScores.GetPitch(0).Frequency, 4),
             .. Enumerable.Repeat(RepeatTestScores.GetPitch(1).Frequency, 4),
             .. Enumerable.Repeat(RepeatTestScores.GetPitch(0).Frequency, 4),
             .. Enumerable.Repeat(RepeatTestScores.GetPitch(1).Frequency, 4),
             .. Enumerable.Repeat(RepeatTestScores.GetPitch(2).Frequency, 4)],
            audio.ScheduledEvents.Select(note => note.Frequency));
    }

    [Fact]
    public async Task ResumeAsync_FinalStaccatoSilence_KeepsCursorRunningWithoutRetriggeringNote()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);
        var score = new Score("Staccato", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0,
        [new ScoreMeasure(
        [new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble,
            Articulation: ScoreArticulation.Staccato)], [])]);

        await playback.StartAsync(score);

        Assert.Equal(TimeSpan.FromSeconds(0.25), Assert.Single(audio.ScheduledEvents).Duration);
        Assert.Equal(10.55, playback.GetCursorAnchor()!.Value.CompletionSeconds, 6);
        await playback.PauseAsync(TimeSpan.FromSeconds(10.4));
        audio.PickedAnchor = TimeSpan.FromSeconds(20);
        await playback.ResumeAsync(score);

        Assert.Empty(audio.ScheduledEvents);
        Assert.True(playback.IsActive);
        Assert.Equal(20.15, playback.GetCursorAnchor()!.Value.CompletionSeconds, 6);
        playback.GetCursorBeats(TimeSpan.FromSeconds(20.16));
        Assert.False(playback.IsActive);
    }

    [Fact]
    public async Task StartAsync_Score_SchedulesEventsAsOffsetsFromTheAnchorTheAudioEnginePicks()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);
        var score = CreateScore(beatOffset: 2);

        TimeSpan anchor = await playback.StartAsync(score);

        Assert.Equal(["stop", "schedule"], audio.Calls);
        Assert.Equal(TimeSpan.FromMilliseconds(30), audio.ScheduledLead);
        var scheduledEvent = Assert.Single(audio.ScheduledEvents);
        Assert.Equal(TimeSpan.FromSeconds(1), scheduledEvent.StartTime);
        Assert.Equal(TimeSpan.FromSeconds(0.5), scheduledEvent.Duration);
        Assert.Equal(TimeSpan.FromSeconds(10.05), anchor);
        Assert.True(playback.IsActive);
    }

    [Fact]
    public async Task StartAsync_AudioEnginePicksALaterAnchor_CursorAndNotesFollowIt()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10))
        {
            PickedAnchor = TimeSpan.FromSeconds(10.4),
        };
        var playback = new BrowserScorePlayback(audio);

        TimeSpan anchor = await playback.StartAsync(CreateScore(beatOffset: 2));

        Assert.Equal(TimeSpan.FromSeconds(10.4), anchor);
        ScoreCursorAnchor cursorAnchor = Assert.IsType<ScoreCursorAnchor>(playback.GetCursorAnchor());
        Assert.Equal(10.4, cursorAnchor.AnchorSeconds, 6);
        Assert.Equal(11.9, cursorAnchor.CompletionSeconds, 6);
        Assert.Empty(playback.GetStartedNotes(TimeSpan.FromSeconds(11.3)));
        PerformedNote note = Assert.Single(playback.GetStartedNotes(TimeSpan.FromSeconds(11.4)));
        Assert.Equal(TimeSpan.FromSeconds(11.4), note.StartTime);
        Assert.Equal(TimeSpan.FromSeconds(11.9), note.ReleaseTime);
    }

    [Fact]
    public async Task StartAsync_OctaveShiftedScore_SchedulesSoundingFrequency()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);
        var score = new MusicXmlScoreReader().Read(Fixture("octave-shift-8va.musicxml"));
        int shiftedEventIndex = ScoreDerivation.Flatten(score)
            .Select((scoreEvent, index) => (Event: scoreEvent, Index: index))
            .First(item => item.Event.SourceNotes[0].SoundingOctavesAboveNotated == 1)
            .Index;

        await playback.StartAsync(score);

        var shiftedAudioEvent = audio.ScheduledEvents[shiftedEventIndex];
        Assert.Equal(new Pitch(NoteLetter.D, 0, 5).Frequency, shiftedAudioEvent.Frequency);
        Assert.NotEqual(new Pitch(NoteLetter.D, 0, 4).Frequency, shiftedAudioEvent.Frequency);
    }

    [Fact]
    public async Task GetCursorBeats_RunningAndCompleted_MapsAnchorAndUpdatesState()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);
        await playback.StartAsync(CreateScore(beatOffset: 2));

        double? runningCursor = playback.GetCursorBeats(TimeSpan.FromSeconds(10.55));
        double? completedCursor = playback.GetCursorBeats(TimeSpan.FromSeconds(11.56));

        Assert.Equal(1, runningCursor);
        Assert.NotNull(completedCursor);
        Assert.False(playback.IsActive);
    }

    [Fact]
    public async Task GetCursorAnchor_AfterStart_ReturnsAudioClockAnchorTempoAndCompletion()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);

        await playback.StartAsync(CreateScore(beatOffset: 2));
        var anchor = playback.GetCursorAnchor();

        Assert.NotNull(anchor);
        Assert.Equal(10.05, anchor.Value.AnchorSeconds, 6);
        Assert.Equal(120, anchor.Value.BeatsPerMinute);
        Assert.Equal(11.55, anchor.Value.CompletionSeconds, 6);
    }

    [Fact]
    public void GetCursorAnchor_BeforeStart_ReturnsNull()
    {
        var playback = new BrowserScorePlayback(new FakeScoreAudio(TimeSpan.FromSeconds(10)));

        Assert.Null(playback.GetCursorAnchor());
    }

    [Fact]
    public async Task GetCursorAnchor_AfterStop_ReturnsNull()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);
        await playback.StartAsync(CreateScore(beatOffset: 0));

        await playback.StopAsync();

        Assert.Null(playback.GetCursorAnchor());
    }

    [Fact]
    public async Task StartAndStopAsync_Restart_ReplacesScheduleAndClearsPlaybackState()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);
        var score = CreateScore(beatOffset: 0);
        await playback.StartAsync(score);

        await playback.StartAsync(score);
        await playback.StopAsync();

        Assert.Equal(["stop", "schedule", "stop", "schedule", "stop"], audio.Calls);
        Assert.False(playback.IsActive);
        Assert.Null(playback.GetCursorBeats(TimeSpan.FromSeconds(11)));
    }

    [Fact]
    public async Task GetStartedNotes_ScheduledScore_ReturnsOnlyNotesWhoseOnsetHasPassed()
    {
        var playback = new BrowserScorePlayback(new FakeScoreAudio(TimeSpan.FromSeconds(10)));
        await playback.StartAsync(CreateScore(beatOffset: 0));

        var beforeOnset = playback.GetStartedNotes(TimeSpan.FromSeconds(10));
        var afterOnset = playback.GetStartedNotes(TimeSpan.FromSeconds(10.1));

        Assert.Empty(beforeOnset);
        var note = Assert.Single(afterOnset);
        Assert.Equal(TimeSpan.FromSeconds(10.05), note.StartTime);
        Assert.Equal(TimeSpan.FromSeconds(10.55), note.ReleaseTime);
    }

    [Fact]
    public async Task PauseAsync_Playing_StopsAudioAndFreezesTheCursorAtTheCurrentBeat()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);
        await playback.StartAsync(CreateFourNoteScore());
        audio.Calls.Clear();

        await playback.PauseAsync(TimeSpan.FromSeconds(11.05));

        Assert.Equal(["stop"], audio.Calls);
        Assert.True(playback.IsPaused);
        Assert.True(playback.IsActive);
        Assert.Equal(2, playback.GetCursorAnchor()!.Value.PausedBeats);
        Assert.Equal(2, playback.GetCursorBeats(TimeSpan.FromSeconds(50)));
        Assert.Empty(playback.GetStartedNotes(TimeSpan.FromSeconds(50)));
    }

    [Fact]
    public async Task PauseAsync_NothingPlaying_DoesNothing()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);

        await playback.PauseAsync(TimeSpan.FromSeconds(11));

        Assert.Empty(audio.Calls);
        Assert.False(playback.IsPaused);
        Assert.False(playback.IsActive);
    }

    [Fact]
    public async Task ResumeAsync_PausedMidNote_SchedulesWhatIsLeftFromThePausedPosition()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);
        var score = CreateFourNoteScore();
        await playback.StartAsync(score);
        await playback.PauseAsync(TimeSpan.FromSeconds(10.8));
        audio.PickedAnchor = TimeSpan.FromSeconds(20.05);

        TimeSpan scoreStart = await playback.ResumeAsync(score);

        // 0.75 s in: the first note is over, the second has 0.25 s left (struck again), two more follow.
        Assert.Equal(
            [TimeSpan.Zero, TimeSpan.FromSeconds(0.25), TimeSpan.FromSeconds(0.75)],
            audio.ScheduledEvents.Select(scheduledEvent => scheduledEvent.StartTime));
        Assert.Equal(
            [TimeSpan.FromSeconds(0.25), TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(0.5)],
            audio.ScheduledEvents.Select(scheduledEvent => scheduledEvent.Duration));
        // Beat zero lies 0.75 s before the resumed audio, so the cursor carries on from where it paused.
        Assert.Equal(TimeSpan.FromSeconds(19.3), scoreStart);
        Assert.False(playback.IsPaused);
        Assert.True(playback.IsActive);
        Assert.Equal(1.5, playback.GetCursorBeats(TimeSpan.FromSeconds(20.05)));
        ScoreCursorAnchor cursorAnchor = playback.GetCursorAnchor()!.Value;
        Assert.Null(cursorAnchor.PausedBeats);
        Assert.Equal(19.3, cursorAnchor.AnchorSeconds, 6);
        Assert.Equal(21.3, cursorAnchor.CompletionSeconds, 6);
        Assert.Equal(TimeSpan.FromSeconds(20.05), Assert.Single(playback.GetStartedNotes(TimeSpan.FromSeconds(20.1))).StartTime);
    }

    /// <summary>The sound follows the pedal, but the keys on the on-screen piano come up when the notes are let go.</summary>
    [Fact]
    public async Task StartAsync_NoteUnderAWrittenPedal_SoundsOnAfterItsKeyComesUp()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);

        await playback.StartAsync(CreatePedalScore());

        Assert.Equal([1.5, 1, 0.5], audio.ScheduledEvents.Select(note => note.Duration.TotalSeconds));
        Assert.Equal(
            [10.55, 11.05, 11.55],
            playback.GetStartedNotes(TimeSpan.FromSeconds(12)).Select(note => note.ReleaseTime!.Value.TotalSeconds));
        Assert.Equal(11.55, playback.GetCursorAnchor()!.Value.CompletionSeconds, 6);
    }

    /// <summary>Resuming strikes the notes again whose keys are down, not a pile of those that were only ringing on.</summary>
    [Fact]
    public async Task ResumeAsync_PausedUnderAWrittenPedal_StrikesOnlyTheKeysThatAreDown()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);
        await playback.StartAsync(CreatePedalScore());
        await playback.PauseAsync(TimeSpan.FromSeconds(10.8));

        await playback.ResumeAsync(CreatePedalScore());

        Assert.Equal(
            [(new Pitch(NoteLetter.E, 0, 4).Frequency, 0, 0.75), (new Pitch(NoteLetter.G, 0, 4).Frequency, 0.25, 0.5)],
            audio.ScheduledEvents.Select(note =>
                (note.Frequency, Math.Round(note.StartTime.TotalSeconds, 6), Math.Round(note.Duration.TotalSeconds, 6))));
    }

    [Fact]
    public async Task ResumeAsync_PausedBeforeTheFirstNote_SchedulesTheWholeScore()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);
        var score = CreateFourNoteScore();
        await playback.StartAsync(score);
        await playback.PauseAsync(TimeSpan.FromSeconds(10));

        TimeSpan scoreStart = await playback.ResumeAsync(score);

        Assert.Equal(4, audio.ScheduledEvents.Count);
        Assert.Equal(TimeSpan.FromSeconds(10.05), scoreStart);
    }

    /// <summary>
    /// A grace note before the first beat sounds ahead of it, so the audio engine is given that much more time: the click, the
    /// cursor and the main notes keep the anchor it picks.
    /// </summary>
    [Fact]
    public async Task StartAsync_GraceNoteBeforeTheFirstBeat_SoundsAheadOfTheAnchor()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);
        Score score = CreateScoreWithOpeningGraceNote();

        await playback.StartAsync(score);

        Assert.Equal(TimeSpan.FromMilliseconds(130), audio.ScheduledLead);
        Assert.Equal(
            [TimeSpan.FromMilliseconds(-100), TimeSpan.Zero],
            audio.ScheduledEvents.Take(2).Select(scheduledEvent => scheduledEvent.StartTime));
        TimeSpan anchor = TimeSpan.FromSeconds(playback.GetCursorAnchor()!.Value.AnchorSeconds);
        Assert.Equal(0, playback.GetCursorBeats(anchor - TimeSpan.FromMilliseconds(50)));
        // The grace note's key lights up while it sounds.
        Assert.Equal(new Pitch(NoteLetter.B, 0, 3), Assert.Single(playback.GetStartedNotes(anchor - TimeSpan.FromMilliseconds(50))).Pitch);

        await playback.PauseAsync(anchor - TimeSpan.FromMilliseconds(50));
        await playback.ResumeAsync(score);

        Assert.Equal(TimeSpan.FromMilliseconds(130), audio.ScheduledLead);
        Assert.Equal(TimeSpan.FromMilliseconds(-100), audio.ScheduledEvents[0].StartTime);
    }

    [Fact]
    public async Task ResumeAsync_PausedAfterAGraceNote_DoesNotPlayItAgain()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);
        Score score = CreateScoreWithOpeningGraceNote();
        TimeSpan anchor = await playback.StartAsync(score);

        await playback.PauseAsync(anchor + TimeSpan.FromMilliseconds(600));
        await playback.ResumeAsync(score);

        Assert.Equal(TimeSpan.FromMilliseconds(30), audio.ScheduledLead);
        Assert.Equal(3, audio.ScheduledEvents.Count);
        Assert.All(audio.ScheduledEvents, scheduledEvent => Assert.True(scheduledEvent.StartTime >= TimeSpan.Zero));
    }

    private static Score CreateScoreWithOpeningGraceNote()
    {
        Score score = CreateFourNoteScore();
        var graceNote = new ScoreGraceNote(new Pitch(NoteLetter.B, 0, 3), new NoteValue(8), 0, Staff.Treble, HasSlash: true);
        return score with { Measures = [score.Measures[0] with { GraceNotes = [graceNote] }] };
    }

    [Fact]
    public async Task ResumeAsync_PausedInTheSecondPass_PlaysOnInTheSecondPass()
    {
        // Two measures played twice, then a third: 20 quarter notes, one every half second.
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);
        Score written = RepeatTestScores.Parse("m m:| m");
        Score played = ScorePerformance.Create(written, written, 0, 2).Played;
        await playback.StartAsync(played);
        Assert.Equal(20, audio.ScheduledEvents.Count);
        // Ten beats in, two measures and two beats: the third beat of measure 1, in its second pass.
        await playback.PauseAsync(TimeSpan.FromSeconds(15.05));
        Assert.Equal(10, playback.GetCursorAnchor()!.Value.PausedBeats);
        audio.PickedAnchor = TimeSpan.FromSeconds(30);

        await playback.ResumeAsync(played);

        Assert.Equal(
            [.. Enumerable.Repeat(RepeatTestScores.GetPitch(0).Frequency, 2),
                .. Enumerable.Repeat(RepeatTestScores.GetPitch(1).Frequency, 4),
                .. Enumerable.Repeat(RepeatTestScores.GetPitch(2).Frequency, 4)],
            audio.ScheduledEvents.Select(scheduledEvent => scheduledEvent.Frequency));
        Assert.Equal(11, playback.GetCursorBeats(TimeSpan.FromSeconds(30.5)));
        Assert.Equal(35, playback.GetCursorAnchor()!.Value.CompletionSeconds, 6);
    }

    [Fact]
    public async Task StopAsync_Paused_EndsThePlaybackSession()
    {
        var playback = new BrowserScorePlayback(new FakeScoreAudio(TimeSpan.FromSeconds(10)));
        await playback.StartAsync(CreateFourNoteScore());
        await playback.PauseAsync(TimeSpan.FromSeconds(11));

        await playback.StopAsync();

        Assert.False(playback.IsPaused);
        Assert.False(playback.IsActive);
        Assert.Null(playback.GetCursorAnchor());
    }

    [Fact]
    public async Task StartAsync_Paused_RestartsFromTheBeginning()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);
        var score = CreateFourNoteScore();
        await playback.StartAsync(score);
        await playback.PauseAsync(TimeSpan.FromSeconds(11));

        await playback.StartAsync(score);

        Assert.False(playback.IsPaused);
        Assert.Equal(4, audio.ScheduledEvents.Count);
        Assert.Equal(TimeSpan.Zero, audio.ScheduledEvents[0].StartTime);
    }

    [Fact]
    public async Task StartAsync_Click_IsHandedOverWithTheNotes()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);

        await playback.StartAsync(CreateFourNoteScore(), null, QuarterNoteClick);

        Assert.Equal(4, audio.ScheduledEvents.Count);
        Assert.Equal(QuarterNoteClick, audio.ScheduledClick);
        Assert.Equal(TimeSpan.FromMilliseconds(30), audio.ScheduledLead);
    }

    [Fact]
    public async Task ResumeAsync_Click_CountsItsBeatsFromTheScoresBeginning()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10)) { PickedAnchor = TimeSpan.FromSeconds(10) };
        var playback = new BrowserScorePlayback(audio);
        await playback.StartAsync(CreateFourNoteScore(), null, QuarterNoteClick);
        await playback.PauseAsync(TimeSpan.FromSeconds(11.2));

        await playback.ResumeAsync(CreateFourNoteScore(), null, QuarterNoteClick);

        Assert.Equal(TimeSpan.FromSeconds(1.2), audio.ScheduledClick?.ScorePosition);
    }

    [Fact]
    public async Task ResumeAsync_PausedAtTheEnd_StartsNoClick()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);
        await playback.StartAsync(CreateFourNoteScore(), null, QuarterNoteClick);
        await playback.PauseAsync(TimeSpan.FromSeconds(13));

        await playback.ResumeAsync(CreateFourNoteScore(), null, QuarterNoteClick);

        Assert.Null(audio.ScheduledClick);
        Assert.False(playback.IsActive);
    }

    [Fact]
    public async Task StartAsync_ScoreWithoutNotes_StartsNoClick()
    {
        var audio = new FakeScoreAudio(TimeSpan.FromSeconds(10));
        var playback = new BrowserScorePlayback(audio);
        var score = new Score("Rests", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0, [new ScoreMeasure([], [])]);

        await playback.StartAsync(score, null, QuarterNoteClick);

        Assert.Null(audio.ScheduledClick);
        Assert.False(playback.IsActive);
    }

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    private static ScoreClick QuarterNoteClick { get; } =
        new(
            [
                new MetronomeClickSection(
                    new MetronomeSection(
                        TimeSpan.Zero,
                        new MetronomeGrid(TimeSpan.Zero, new Tempo(120), new TimeSignature(4, new NoteValue(4)))),
                    [0]),
            ],
            1,
            MetronomeTimbre.Sine);

    // C4, E4 and G4 in quarters of half a second, with the pedal down until beat 4, and a rest to end the measure.
    private static Score CreatePedalScore() =>
        new("Pedal", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0,
        [new ScoreMeasure(
            [
                new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble),
                new ScoreNote(new Pitch(NoteLetter.E, 0, 4), new NoteValue(4), 0, 1, Staff.Treble),
                new ScoreNote(new Pitch(NoteLetter.G, 0, 4), new NoteValue(4), 0, 2, Staff.Treble),
            ],
            [new ScoreRest(new NoteValue(4), 0, 3, Staff.Treble)],
            Directions:
            [
                new ScoreDirection(ScoreDirectionKind.PedalStart, 0, Staff.Bass),
                new ScoreDirection(ScoreDirectionKind.PedalStop, 3, Staff.Bass),
            ])]);

    private static Score CreateScore(double beatOffset) =>
        new(
            "test",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure(
                    [new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, beatOffset, Staff.Treble)],
                    []),
            ]);

    // Four quarter notes at 120 beats per minute: one every half second, each lasting half a second.
    private static Score CreateFourNoteScore() =>
        new(
            "test",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [
                new ScoreMeasure(
                    Enumerable.Range(0, 4)
                        .Select(beat => new ScoreNote(
                            new Pitch(NoteLetter.C, 0, 4),
                            new NoteValue(4),
                            0,
                            beat,
                            Staff.Treble))
                        .ToArray(),
                    []),
            ]);

    private sealed class FakeScoreAudio(TimeSpan currentTime) : IBrowserScoreAudio
    {
        internal List<string> Calls { get; } = [];

        internal IReadOnlyList<BrowserScoreAudioEvent> ScheduledEvents { get; private set; } = [];

        internal TimeSpan ScheduledLead { get; private set; }

        internal ScoreClick? ScheduledClick { get; private set; }

        /// <summary>The anchor the audio engine reports; by default 50 ms after the clock, whatever the requested lead.</summary>
        internal TimeSpan PickedAnchor { get; set; } = currentTime + TimeSpan.FromMilliseconds(50);

        public ValueTask<TimeSpan> GetCurrentTimeAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(currentTime);

        public ValueTask ScheduleScoreAsync(
            IReadOnlyList<BrowserScoreAudioEvent> events,
            double volume = 1,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Score playback schedules ahead of the audio clock instead.");

        public ValueTask<TimeSpan> ScheduleScoreAheadAsync(
            IReadOnlyList<BrowserScoreAudioEvent> events,
            TimeSpan lead,
            ScoreClick? click = null,
            CancellationToken cancellationToken = default)
        {
            Calls.Add("schedule");
            ScheduledEvents = events;
            ScheduledLead = lead;
            ScheduledClick = click;
            return ValueTask.FromResult(PickedAnchor);
        }

        public ValueTask StopScoreAsync(CancellationToken cancellationToken = default)
        {
            Calls.Add("stop");
            return ValueTask.CompletedTask;
        }
    }
}
