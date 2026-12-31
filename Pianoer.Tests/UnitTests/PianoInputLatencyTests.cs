using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Scores;
using Pianoer.Web.Async;
using Pianoer.Web.Audio;
using Pianoer.Web.Components;
using Pianoer.Web.Importing;
using Pianoer.Web.Input;
using Pianoer.Web.Pages;
using Pianoer.Web.Playback;
using Pianoer.Web.Practice;
using Pianoer.Web.Rendering;

namespace Pianoer.Tests.UnitTests;

public sealed class PianoInputLatencyTests
{
    [Theory]
    [InlineData(4, 120)]
    [InlineData(12, 30)]
    public async Task FreePlay_DensePassage_KeepsNotesUntilTheirRowLeavesTheStaff(int meter, int bpm)
    {
        Piano page = await CreatePageWithAudioAsync();
        var clock = (FreePlayClock)GetField(page, "freePlayClock");
        var timeline = (NoteTimeline)GetField(page, "noteTimeline");
        var input = (BrowserNoteInputState)GetField(page, "noteInputState");
        var signature = new TimeSignature(meter, new NoteValue(4));
        var tempo = new Tempo(bpm);
        SetField(page, "displayTimeSignature", signature);
        SetField(page, "displayTempo", tempo);
        TimeSpan start = TimeSpan.FromSeconds(100);
        clock.KeyPressed(start);
        for (int index = 0; index < 72; index++)
        {
            TimeSpan onset = start + TimeSpan.FromMilliseconds(index * 20);
            string id = $"midi:{index}";
            input.StartNote(id, new Pitch(NoteLetter.C, 0, 4), onset, 80);
            input.ReleaseNote(id, onset + TimeSpan.FromMilliseconds(10));
        }

        TimeSpan pageDuration = TimeSpan.FromSeconds(5 * meter * 60.0 / bpm);
        TimeSpan beforeWrap = start + pageDuration * 2 - TimeSpan.FromMilliseconds(20);
        IReadOnlyList<PerformedNote> visibleNotes = timeline.Snapshot(beforeWrap);
        var (upper, _) = GrandStaffSceneBuilder.BuildLivePair(
            clock.PlaceOnStaff(visibleNotes), clock.GetStaffTime(beforeWrap), signature, tempo);
        Assert.Equal(72, upper.Notes.Count);

        TimeSpan afterWrap = start + pageDuration * 2 + TimeSpan.FromMilliseconds(20);
        Assert.Empty(timeline.Snapshot(afterWrap));
    }

    [Fact]
    public async Task HandleMidiMessageAsync_ChordWithPointerKey_PaintsBothHeadsOnOneFrameBeforeAudioLoads()
    {
        var js = new DelayedAudioRuntime();
        var audio = new WebAudioSession(js);
        var page = new Piano();
        SetProperty(page, "AudioSession", audio);
        SetProperty(page, "Metronome", new BrowserMetronome(audio));
        SetProperty(page, "ScorePlaybackSession", new BrowserScorePlayback(audio));
        SetField(page, "audioClockAnchor", await audio.InitializeAsync());
        SetField(page, "practiceCoordinator", new BrowserPracticeCoordinator(audio, new NoteTimeline()));
        var canvas = new PianoCanvas();
        typeof(PianoCanvas).GetField("module", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(canvas, js);
        SetField(page, "pianoCanvas", canvas);
        var ticker = (AsyncTicker)GetField(page, "visualizationTicker");
        var stopped = new TaskCompletionSource<bool>();
        ticker.Start(_ => stopped.Task, TimeSpan.Zero);
        var pointer = (EventCallback<BrowserPointerNoteOnEvent>)GetField(page, "pointerNoteOn");

        Task first = page.HandleMidiMessageAsync(new BrowserMidiEvent
        {
            NoteId = "midi:60",
            MidiNumber = 60,
            IsNoteOn = true,
            Velocity = 100,
            EventAudioTimeSeconds = 1,
        });
        Task second = pointer.InvokeAsync(new BrowserPointerNoteOnEvent
        {
            PointerId = "1",
            Pitch = "E4",
            EventAudioTimeSeconds = 1,
        });
        try
        {
            Assert.Equal(2, js.StartedNotes);
            Assert.Equal(1, js.RequestedFrames);
            Assert.Empty(js.DrawnRows);
            js.Frame.SetResult(1);
            Assert.False(first.IsCompleted);
            Assert.False(second.IsCompleted);
            var row = Assert.Single(js.DrawnRows, scene => scene.Notes.Count > 0);
            Assert.Equal(["C4", "E4"], row.Notes.Select(note => note.Label));
        }
        finally
        {
            js.Frame.TrySetResult(1);
            stopped.SetResult(false);
            await ticker.StopAsync();
            js.AudioReady.SetResult();
            await Task.WhenAll(first, second);
        }
    }

    [Fact]
    public async Task HandleMidiMessageAsync_DenseMixedInputBurst_SchedulesAllKeysBeforeDrawingOnce()
    {
        var js = new DelayedAudioRuntime();
        Piano page = await CreatePageWithAudioAsync(js);
        var canvas = new PianoCanvas();
        typeof(PianoCanvas).GetField("module", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(canvas, js);
        SetField(page, "pianoCanvas", canvas);
        var ticker = (AsyncTicker)GetField(page, "visualizationTicker");
        var stopped = new TaskCompletionSource<bool>();
        ticker.Start(_ => stopped.Task, TimeSpan.Zero);
        var pointer = (EventCallback<BrowserPointerNoteOnEvent>)GetField(page, "pointerNoteOn");
        var pending = new List<Task>();
        for (int midi = 48; midi < 71; midi++)
        {
            pending.Add(page.HandleMidiMessageAsync(new BrowserMidiEvent
            {
                NoteId = $"midi:{midi}", MidiNumber = midi, IsNoteOn = true, Velocity = 100,
                EventAudioTimeSeconds = 1,
            }));
        }
        pending.Add(pointer.InvokeAsync(new BrowserPointerNoteOnEvent
        {
            PointerId = "1", Pitch = "C5", EventAudioTimeSeconds = 1,
        }));

        try
        {
            Assert.Equal(24, js.StartedNotes);
            Assert.Equal(1, js.RequestedFrames);
            Assert.Empty(js.DrawnRows);
            js.Frame.SetResult(1);
            Assert.All(pending, task => Assert.False(task.IsCompleted));
            Assert.Equal(24, js.DrawnRows.Sum(row => row.Notes.Count));
        }
        finally
        {
            js.Frame.TrySetResult(1);
            stopped.SetResult(false);
            await ticker.StopAsync();
            js.AudioReady.SetResult();
            await Task.WhenAll(pending);
        }
    }

    /// <summary>
    /// Drawing the grade and the page takes longer than a frame on a phone. It would hold up the sound of the chord's later
    /// keys, and the pressed keys on the piano.
    /// </summary>
    [Fact]
    public async Task HandleMidiMessageAsync_ChordDuringNoteChecking_SoundsEveryKeyAndSharesOneRefreshAfterThePaint()
    {
        var js = new DelayedAudioRuntime();
        Piano page = await CreatePageWithAudioAsync(js);
#pragma warning disable BL0005 // The canvas is used without a renderer, which would set its parameters.
        var canvas = new PianoCanvas { ShowsKeyboard = true };
#pragma warning restore BL0005
        typeof(PianoCanvas).GetField("module", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(canvas, js);
        SetField(page, "pianoCanvas", canvas);
        SetField(page, "selectedScore", new Score("Test", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0,
            [new ScoreMeasure([new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble)], [])]));

        Task[] keys = [.. new[] { 60, 64, 67 }.Select(midi => page.HandleMidiMessageAsync(new BrowserMidiEvent
        {
            NoteId = $"midi:{midi}",
            MidiNumber = midi,
            IsNoteOn = true,
            Velocity = 100,
            EventAudioTimeSeconds = 1,
        }))];

        Assert.All(keys, key => Assert.False(key.IsCompleted));
        Assert.Equal(3, js.StartedNotes);
        Assert.Equal(1, js.RequestedFrames);
        Assert.True(js.WaitedForPianoPaint);
    }

    [Fact]
    public async Task HandleNoteOn_SlowAudioLoading_UpdatesScoreFeedbackBeforeAudioCompletes()
    {
        var js = new DelayedAudioRuntime();
        var audio = new WebAudioSession(js);
        await audio.InitializeAsync();
        var metronome = new BrowserMetronome(audio);
        var page = new Piano();
        SetProperty(page, "AudioSession", audio);
        SetProperty(page, "Metronome", metronome);
        SetProperty(page, "ExerciseClick", new ExerciseClick(metronome));
        SetProperty(page, "ScorePlaybackSession", new BrowserScorePlayback(audio));
        SetField(page, "practiceCoordinator", new BrowserPracticeCoordinator(audio, new NoteTimeline()));
        var first = new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble);
        var second = new ScoreNote(new Pitch(NoteLetter.D, 0, 4), new NoteValue(4), 0, 1, Staff.Treble);
        var score = new Score("Test", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0,
            [new ScoreMeasure([first, second], [])]);
        SetField(page, "selectedScore", score);
        var session = (NoteReadingSession)GetField(page, "noteReadingSession");
        session.Reset(score);
        var command = new BrowserInputCommand(BrowserInputCommandKind.NoteOn, "test", first.Pitch,
            EventTime: TimeSpan.FromSeconds(1), Velocity: 80);
        Task processing = (Task)typeof(Piano).GetMethod("HandleNoteOnCommandAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(page, [command])!;
        Task? secondProcessing = null;

        try
        {
            Assert.False(processing.IsCompleted);
            Assert.Equal(second, Assert.Single(session.ExpectedNotes));
            var nextCommand = new BrowserInputCommand(BrowserInputCommandKind.NoteOn, "next", second.Pitch,
                EventTime: TimeSpan.FromSeconds(1.1), Velocity: 80);
            secondProcessing = (Task)typeof(Piano)
                .GetMethod("HandleNoteOnCommandAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(page, [nextCommand])!;
            Assert.True(session.IsComplete);
            Assert.False(secondProcessing.IsCompleted);
        }
        finally
        {
            js.AudioReady.SetResult();
            await processing;
            if (secondProcessing is not null)
            {
                await secondProcessing;
            }
        }
    }

    [Fact]
    public async Task HandleNoteOn_FreePlay_StartsTheStaffClockAtThatKeyUntilItIsCleared()
    {
        Piano page = await CreatePageWithAudioAsync();
        var clock = (FreePlayClock)GetField(page, "freePlayClock");
        Assert.Null(clock.StartTime);

        _ = PressKey(page, TimeSpan.FromSeconds(42));
        Assert.Equal(TimeSpan.FromSeconds(42), clock.StartTime);

        _ = InvokeCommandHandler(page, "HandleClearCommandAsync", new BrowserInputCommand(
            BrowserInputCommandKind.Clear, EventTime: TimeSpan.FromSeconds(50)));
        Assert.Null(clock.StartTime);

        _ = PressKey(page, TimeSpan.FromSeconds(55));
        Assert.Equal(TimeSpan.FromSeconds(55), clock.StartTime);
    }

    [Fact]
    public async Task HandleNoteOn_ScoreOnTheStaff_LeavesTheFreePlayClockWaiting()
    {
        Piano page = await CreatePageWithAudioAsync();
        SetField(page, "selectedScore", new Score("Test", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0,
            [new ScoreMeasure([new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble)], [])]));

        _ = PressKey(page, TimeSpan.FromSeconds(42));

        Assert.Null(((FreePlayClock)GetField(page, "freePlayClock")).StartTime);
    }

    [Fact]
    public async Task StopGrandStaffAsync_FreePlayUnderThePedal_EmptiesTheStaffAndSilencesEveryNote()
    {
        var js = new DelayedAudioRuntime();
        Piano page = await CreatePageWithAudioAsync(js);
        Assert.False(CanStopFreePlay(page));
        _ = page.HandleSustainPedalAsync(new BrowserSustainPedalEvent { IsDown = true, EventAudioTimeSeconds = 1 });
        Assert.False(CanStopFreePlay(page));
        PlayMidiKey(page, 60, downSeconds: 1, upSeconds: 2);
        MoveMidiKey(page, 64, isDown: true, seconds: 3);
        Assert.True(CanStopFreePlay(page));
        // Without its ticker the page draws the staff itself.
        await ((AsyncTicker)GetField(page, "visualizationTicker")).StopAsync();
        Assert.NotEmpty(((GrandStaffScene)GetField(page, "canvasScene")).Notes);
        Assert.Contains(64, (IReadOnlySet<int>)GetField(page, "activeKeyboardMidiNumbers"));

        _ = StopGrandStaffAsync(page);

        Assert.StartsWith("clear ", js.SoundEnds[^1], StringComparison.Ordinal);
        Assert.Null(((FreePlayClock)GetField(page, "freePlayClock")).StartTime);
        Assert.Empty(((GrandStaffScene)GetField(page, "canvasScene")).Notes);
        Assert.Empty((IReadOnlySet<int>)GetField(page, "activeKeyboardMidiNumbers"));
        Assert.False(CanStopFreePlay(page));
    }

    /// <summary>The learner's hand and foot are still on the piano when Stop is pressed.</summary>
    [Fact]
    public async Task StopGrandStaffAsync_KeyAndPedalStillDown_ComeUpWithoutANoteAndTheNextKeyStartsAfresh()
    {
        var js = new DelayedAudioRuntime();
        Piano page = await CreatePageWithAudioAsync(js);
        var clock = (FreePlayClock)GetField(page, "freePlayClock");
        var timeline = (NoteTimeline)GetField(page, "noteTimeline");
        _ = page.HandleSustainPedalAsync(new BrowserSustainPedalEvent { IsDown = true, EventAudioTimeSeconds = 1 });
        MoveMidiKey(page, 60, isDown: true, seconds: 1);
        _ = StopGrandStaffAsync(page);
        int endsAtStop = js.SoundEnds.Count;

        MoveMidiKey(page, 60, isDown: false, seconds: 4);
        Assert.Equal(endsAtStop, js.SoundEnds.Count);
        Assert.Empty(clock.PlaceOnStaff(timeline.Snapshot(TimeSpan.FromSeconds(4))));
        Assert.False(CanStopFreePlay(page));

        // The foot is still down, so the pedal holds the next note too.
        PlayMidiKey(page, 62, downSeconds: 5, upSeconds: 6);
        Assert.Equal("noteOff midi:62 6 True", js.SoundEnds[^1]);
        Assert.Equal(TimeSpan.FromSeconds(5), clock.StartTime);
        PerformedNote note = Assert.Single(clock.PlaceOnStaff(timeline.Snapshot(TimeSpan.FromSeconds(6))));
        Assert.Equal((62, TimeSpan.Zero), (note.Pitch.MidiNumber, note.StartTime));
        Assert.True(CanStopFreePlay(page));

        _ = page.HandleSustainPedalAsync(new BrowserSustainPedalEvent { IsDown = false, EventAudioTimeSeconds = 7 });
        Assert.Equal("liftPedal 7", js.SoundEnds[^1]);
    }

    /// <summary>What the app itself plays in free play does not start the red line, and Stop ends it as well.</summary>
    [Theory]
    [InlineData("PlayTestNoteAsync")]
    [InlineData("PlayRandomMeasureAsync")]
    public async Task StopGrandStaffAsync_SoundOfTheFreePlayPanel_EndsIt(string play)
    {
        var js = new DelayedAudioRuntime();
        js.AudioReady.SetResult();
        Piano page = await CreatePageWithAudioAsync(js);
        await InvokeMethod(page, play);
        Assert.True(CanStopFreePlay(page));

        _ = StopGrandStaffAsync(page);

        Assert.False(CanStopFreePlay(page));
    }

    [Fact]
    public async Task StopGrandStaffAsync_ScorePlays_StopsItAndKeepsTheScoreAndTheLearnersNotes()
    {
        var js = new DelayedAudioRuntime();
        Piano page = await CreatePageWithAudioAsync(js);
        Score score = CreateOneNoteScore();
        SetField(page, "selectedScore", score);
        var playback = (BrowserScorePlayback)GetProperty(page, "ScorePlaybackSession");
        await playback.StartAsync(score, null);
        MoveMidiKey(page, 60, isDown: true, seconds: 1);
        Assert.False(CanStopFreePlay(page));

        await StopGrandStaffAsync(page);

        Assert.False(playback.IsActive);
        Assert.Same(score, GetField(page, "selectedScore"));
        Assert.Empty(js.SoundEnds);
        Assert.Equal(1, ((BrowserNoteInputState)GetField(page, "noteInputState")).ActiveNoteCount);
    }

    [Fact]
    public async Task HandleSustainPedalAsync_FreePlay_HoldsTheNotesOfEveryInputUntilThePedalComesUp()
    {
        var js = new DelayedAudioRuntime();
        Piano page = await CreatePageWithAudioAsync(js);
        var timeline = (NoteTimeline)GetField(page, "noteTimeline");
        _ = page.HandleSustainPedalAsync(new BrowserSustainPedalEvent { IsDown = true, EventAudioTimeSeconds = 1 });
        PlayMidiKey(page, 60, downSeconds: 1, upSeconds: 2);

        PerformedNote note = Assert.Single(timeline.Snapshot(TimeSpan.FromSeconds(2)));
        Assert.True(note.IsHeldByPedal);
        Assert.Equal(["noteOff midi:60 2 True"], js.SoundEnds);

        _ = page.HandleSustainPedalAsync(new BrowserSustainPedalEvent { IsDown = false, EventAudioTimeSeconds = 3 });

        Assert.Equal(["noteOff midi:60 2 True", "liftPedal 3"], js.SoundEnds);
        Assert.Equal(TimeSpan.FromSeconds(3), note.SoundEndTime);
    }

    /// <summary>The learner can have a foot on the pedal before the browser lets audio start.</summary>
    [Fact]
    public async Task HandleSustainPedalAsync_BeforeAudioStarts_IsRememberedForTheFirstNotes()
    {
        var js = new DelayedAudioRuntime();
        Piano page = await CreatePageWithAudioAsync(js);
        object anchor = GetField(page, "audioClockAnchor");
        SetField(page, "audioClockAnchor", null);
        _ = page.HandleSustainPedalAsync(new BrowserSustainPedalEvent { IsDown = true });
        SetField(page, "audioClockAnchor", anchor);

        PlayMidiKey(page, 60, downSeconds: 1, upSeconds: 2);

        Assert.Equal(["noteOff midi:60 2 True"], js.SoundEnds);
    }

    /// <summary>The pedal goes on telling where it is, so the notes after that are held as well.</summary>
    [Fact]
    public async Task HandleSustainPedalAsync_FocusLostWithThePedalDown_EndsEveryNoteAndKeepsThePedalDown()
    {
        var js = new DelayedAudioRuntime();
        Piano page = await CreatePageWithAudioAsync(js);
        _ = page.HandleSustainPedalAsync(new BrowserSustainPedalEvent { IsDown = true, EventAudioTimeSeconds = 1 });
        PlayMidiKey(page, 60, downSeconds: 1, upSeconds: 2);

        _ = page.HandleFocusLostAsync(4);
        PlayMidiKey(page, 62, downSeconds: 5, upSeconds: 6);

        Assert.Equal(["noteOff midi:60 2 True", "clear 4", "noteOff midi:62 6 True"], js.SoundEnds);
    }

    /// <summary>An unplugged piano cannot tell that its pedal came up. It can also be unplugged before audio runs.</summary>
    [Theory]
    [InlineData(true, new[] { "liftPedal 0", "noteOff midi:62 6 False" })]
    [InlineData(false, new[] { "noteOff midi:62 6 False" })]
    public async Task HandleSustainPedalAsync_ConnectionLostWithThePedalDown_ForgetsThePedal(bool isAudioRunning, string[] expectedEnds)
    {
        var js = new DelayedAudioRuntime();
        Piano page = await CreatePageWithAudioAsync(js);
        object anchor = GetField(page, "audioClockAnchor");
        SetField(page, "audioClockAnchor", isAudioRunning ? anchor : null);
        _ = page.HandleSustainPedalAsync(new BrowserSustainPedalEvent { IsDown = true, EventAudioTimeSeconds = 1 });

        _ = page.HandleMidiConnectionChangedAsync(new BrowserMidiConnectionStatus());

        SetField(page, "audioClockAnchor", anchor);
        PlayMidiKey(page, 62, downSeconds: 5, upSeconds: 6);
        Assert.Equal(expectedEnds, js.SoundEnds);
    }

    /// <summary>At 120 BPM a quarter lasts half a second, so a fifth of a second is too short without the pedal.</summary>
    [Theory]
    [InlineData(1.3, Verdict.TooShort)]
    [InlineData(1.5, Verdict.Correct)]
    public async Task HandleSustainPedalAsync_NoteChecking_GradesTheHoldWhenThePedalComesUp(double pedalUpSeconds, Verdict expectedVerdict)
    {
        var js = new DelayedAudioRuntime();
        Piano page = await CreatePageWithAudioAsync(js);
        Score score = CreateOneNoteScore();
        SetField(page, "selectedScore", score);
        var session = (NoteReadingSession)GetField(page, "noteReadingSession");
        session.Reset(score, NoteReadingMode.PitchAndHold, TimeSpan.FromMilliseconds(60));
        _ = page.HandleSustainPedalAsync(new BrowserSustainPedalEvent { IsDown = true, EventAudioTimeSeconds = 1 });
        PlayMidiKey(page, 60, downSeconds: 1.1, upSeconds: 1.2);
        Assert.False(session.IsComplete);

        _ = page.HandleSustainPedalAsync(new BrowserSustainPedalEvent { IsDown = false, EventAudioTimeSeconds = pedalUpSeconds });

        Assert.True(session.IsComplete);
        Assert.Equal(expectedVerdict, GetField(page, "lastNoteCheckGrade"));
    }

    /// <summary>The first key is C4, at 5 s. The learner has all the time to find it, in the first run and in a retry.</summary>
    [Fact]
    public async Task HandleNoteOn_PitchAndHoldExercise_StartsTheClickOnTheFirstCorrectKeyOfEveryRun()
    {
        Piano page = await CreatePageWithAudioAsync();
        var metronome = (BrowserMetronome)GetProperty(page, "Metronome");
        ((SightReadingExerciseCoordinator)GetField(page, "sightReadingExerciseCoordinator"))
            .SetMode(NoteReadingMode.PitchAndHold, PracticeExerciseKind.Scales);
        foreach (string start in new[] { "StartScaleExerciseAsync", "RetrySightReadingExerciseAsync" })
        {
            await InvokeMethod(page, start);
            Assert.False(metronome.IsRunning);
            MoveMidiKey(page, 61, isDown: true, seconds: 4);
            Assert.False(metronome.IsRunning);

            MoveMidiKey(page, 60, isDown: true, seconds: 5);

            Assert.Equal(TimeSpan.FromSeconds(5), metronome.Grid?.Anchor);
        }
    }

    [Fact]
    public async Task SelectSoundSource_ExerciseClickIsRunning_KeepsClicking()
    {
        Piano page = await CreatePageWithAudioAsync();
        var click = (ExerciseClick)GetProperty(page, "ExerciseClick");
        await click.StartAsync(CreateOneNoteScore());

        await SelectSoundSourceAsync(page, BrowserSoundSource.ExternalMidi);

        Assert.Equal(BrowserSoundSource.ExternalMidi, GetField(page, "soundSource"));
        Assert.True(click.IsRunning);
    }

    [Fact]
    public async Task SelectSoundSource_ScorePlaysWithClick_StopsBoth()
    {
        Piano page = await CreatePageWithAudioAsync();
        var click = (ExerciseClick)GetProperty(page, "ExerciseClick");
        var playback = (BrowserScorePlayback)GetProperty(page, "ScorePlaybackSession");
        Score score = CreateOneNoteScore();
        TimeSpan anchor = await playback.StartAsync(score, null, click.CreateScoreClick(score));
        await click.FollowScoreAsync(score, anchor);

        await SelectSoundSourceAsync(page, BrowserSoundSource.ExternalMidi);

        Assert.False(playback.IsActive);
        Assert.False(click.IsRunning);
    }

    /// <summary>A finished import that opened by itself, or another score, replaced the edited one without a word.</summary>
    [Fact]
    public async Task FingeringEdit_UntilItsScoreIsSavedOrReplaced_CountsAsWorkToLose()
    {
        Piano page = await CreatePageWithAudioAsync();
        Score score = CreateOneNoteScore();
        Guid id = Guid.NewGuid();
        var saved = new SavedScoreDetails(id, score, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);
        await InvokeMethod(page, "HandleScoreLoadedAsync", new ScoreImportSelection(score, id));
        Assert.False(HasWorkToLose(page));

        await InvokeMethod(page, "ApplyFingeringEditAsync", score);
        Assert.True(HasWorkToLose(page));
        await InvokeMethod(page, "HandleSavedScoreRenamed", new SavedScoreSummary(id, "New", 1, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch));
        Assert.True(HasWorkToLose(page));

        await InvokeMethod(page, "HandleSavedScoreSaved", saved);
        Assert.False(HasWorkToLose(page));

        await InvokeMethod(page, "ApplyFingeringEditAsync", score);
        await InvokeMethod(page, "HandleScoreLoadedAsync", new ScoreImportSelection(score, id));
        Assert.False(HasWorkToLose(page));

        await InvokeMethod(page, "ApplyFingeringEditAsync", score);
        await InvokeMethod(page, "HandleScoreUnloadedAsync");
        Assert.False(HasWorkToLose(page));
    }

    // The page's audio is on, and its keys never finish loading: only what a key does at once is looked at.
    private static async Task<Piano> CreatePageWithAudioAsync(DelayedAudioRuntime? js = null)
    {
        var audio = new WebAudioSession(js ?? new DelayedAudioRuntime());
        var page = new Piano();
        SetProperty(page, "AudioSession", audio);
        var metronome = new BrowserMetronome(audio);
        SetProperty(page, "Metronome", metronome);
        SetProperty(page, "ExerciseClick", new ExerciseClick(metronome));
        SetProperty(page, "ScorePlaybackSession", new BrowserScorePlayback(audio));
        SetField(page, "audioClockAnchor", await audio.InitializeAsync());
        SetField(page, "practiceCoordinator", new BrowserPracticeCoordinator(audio, new NoteTimeline()));
        return page;
    }

    private static void PlayMidiKey(Piano page, int midiNumber, double downSeconds, double upSeconds)
    {
        MoveMidiKey(page, midiNumber, isDown: true, downSeconds);
        MoveMidiKey(page, midiNumber, isDown: false, upSeconds);
    }

    private static void MoveMidiKey(Piano page, int midiNumber, bool isDown, double seconds) =>
        _ = page.HandleMidiMessageAsync(new BrowserMidiEvent
        {
            NoteId = $"midi:{midiNumber}",
            MidiNumber = midiNumber,
            Velocity = isDown ? 80 : 0,
            IsNoteOn = isDown,
            EventAudioTimeSeconds = seconds,
        });

    private static bool CanStopFreePlay(Piano page) => (bool)GetProperty(page, "CanStopFreePlay");

    private static Task StopGrandStaffAsync(Piano page) => InvokeMethod(page, "StopGrandStaffAsync");

    private static bool HasWorkToLose(Piano page) =>
        (bool)typeof(Piano).GetMethod("IsRunInProgress", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, [])!;

    private static Task InvokeMethod(Piano page, string name, params object[] arguments) =>
        typeof(Piano).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, arguments) as Task ?? Task.CompletedTask;

    private static Task PressKey(Piano page, TimeSpan eventTime) =>
        InvokeCommandHandler(page, "HandleNoteOnCommandAsync", new BrowserInputCommand(
            BrowserInputCommandKind.NoteOn, "test", new Pitch(NoteLetter.C, 0, 4), EventTime: eventTime, Velocity: 80));

    private static Score CreateOneNoteScore() => new("Test", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0,
        [new ScoreMeasure([new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble)], [])]);

    private static Task SelectSoundSourceAsync(Piano page, BrowserSoundSource source) =>
        (Task)typeof(Piano).GetMethod("SelectSoundSourceAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(page, [source])!;

    private static Task InvokeCommandHandler(Piano page, string name, BrowserInputCommand command) =>
        (Task)typeof(Piano).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, [command])!;

    private static void SetProperty(Piano page, string name, object value) =>
        typeof(Piano).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(page, value);

    private static object GetProperty(Piano page, string name) =>
        typeof(Piano).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(page)!;

    private static void SetField(Piano page, string name, object? value) =>
        typeof(Piano).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(page, value);

    private static object GetField(Piano page, string name) =>
        typeof(Piano).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(page)!;

    private sealed class DelayedAudioRuntime : IJSRuntime, IJSObjectReference
    {
        public TaskCompletionSource AudioReady { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<double> Frame { get; } = new();
        public List<GrandStaffScene> DrawnRows { get; } = [];
        public int RequestedFrames { get; private set; }
        public bool WaitedForPianoPaint { get; private set; }
        public int StartedNotes { get; private set; }

        /// <summary>What was asked for to end notes, with its arguments.</summary>
        public List<string> SoundEnds { get; } = [];

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            if (identifier == "nextLiveFrameTime")
            {
                RequestedFrames++;
                WaitedForPianoPaint = args is [true];
                return new ValueTask<TValue>((Task<TValue>)(object)Frame.Task);
            }

            if (identifier == "render")
            {
                DrawnRows.Add(((CanvasSceneJson)args![1]!).Scene);
            }

            if (identifier is "noteOff" or "liftPedal" or "clear")
            {
                SoundEnds.Add($"{identifier} {string.Join(' ', args!)}");
            }

            return identifier switch
            {
                "import" => ValueTask.FromResult((TValue)(object)this),
                "initialize" => ValueTask.FromResult((TValue)(object)new AudioClockAnchor(0)),
                "noteOn" => new ValueTask<TValue>(WaitForAudioAsync<TValue>()),
                _ => ValueTask.FromResult(default(TValue)!),
            };
        }

        private async Task<TValue> WaitForAudioAsync<TValue>()
        {
            StartedNotes++;
            await AudioReady.Task;
            return default!;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
