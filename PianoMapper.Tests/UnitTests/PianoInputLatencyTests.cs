using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Async;
using PianoMapper.Web.Audio;
using PianoMapper.Web.Components;
using PianoMapper.Web.Input;
using PianoMapper.Web.Pages;
using PianoMapper.Web.Playback;
using PianoMapper.Web.Practice;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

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
        var canvas = new PianoCanvas { ShowsKeyboard = true };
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
        var command = new BrowserInputCommand(BrowserInputCommandKind.NoteOn, true, "test", first.Pitch,
            EventTime: TimeSpan.FromSeconds(1), Velocity: 80);
        Task processing = (Task)typeof(Piano).GetMethod("HandleNoteOnCommandAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(page, [command])!;
        Task? secondProcessing = null;

        try
        {
            Assert.False(processing.IsCompleted);
            Assert.Equal(second, Assert.Single(session.ExpectedNotes));
            var nextCommand = new BrowserInputCommand(BrowserInputCommandKind.NoteOn, true, "next", second.Pitch,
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
            BrowserInputCommandKind.Clear, true, EventTime: TimeSpan.FromSeconds(50)));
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

    private static Task PressKey(Piano page, TimeSpan eventTime) =>
        InvokeCommandHandler(page, "HandleNoteOnCommandAsync", new BrowserInputCommand(
            BrowserInputCommandKind.NoteOn, true, "test", new Pitch(NoteLetter.C, 0, 4), EventTime: eventTime, Velocity: 80));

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

    private static void SetField(Piano page, string name, object value) =>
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
