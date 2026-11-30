using System.Reflection;
using Microsoft.JSInterop;
using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Audio;
using PianoMapper.Web.Input;
using PianoMapper.Web.Pages;
using PianoMapper.Web.Playback;
using PianoMapper.Web.Practice;

namespace PianoMapper.Tests.UnitTests;

public sealed class PianoInputLatencyTests
{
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

    private static void SetProperty(Piano page, string name, object value) =>
        typeof(Piano).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(page, value);

    private static void SetField(Piano page, string name, object value) =>
        typeof(Piano).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(page, value);

    private static object GetField(Piano page, string name) =>
        typeof(Piano).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(page)!;

    private sealed class DelayedAudioRuntime : IJSRuntime, IJSObjectReference
    {
        public TaskCompletionSource AudioReady { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            identifier switch
            {
                "import" => ValueTask.FromResult((TValue)(object)this),
                "initialize" => ValueTask.FromResult((TValue)(object)new AudioClockAnchor(0, 0)),
                "noteOn" => new ValueTask<TValue>(WaitForAudioAsync<TValue>()),
                _ => ValueTask.FromResult(default(TValue)!),
            };

        private async Task<TValue> WaitForAudioAsync<TValue>()
        {
            await AudioReady.Task;
            return default!;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
