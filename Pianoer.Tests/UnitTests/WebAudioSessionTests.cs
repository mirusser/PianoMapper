using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.JSInterop;
using Pianoer.Music;
using Pianoer.Web.Audio;
using Pianoer.Web.Playback;

namespace Pianoer.Tests.UnitTests;

public sealed class WebAudioSessionTests
{
    [Fact]
    public async Task InitializeAsync_FirstCall_ImportsModuleBeforeInitializingAudio()
    {
        var calls = new List<string>();
        var expectedAnchor = new AudioClockAnchor(4.5);
        var module = new RecordingJsModule(calls, expectedAnchor);
        var runtime = new RecordingJsRuntime(calls, module);
        await using var session = new WebAudioSession(runtime);

        var anchor = await session.InitializeAsync();

        Assert.Equal(expectedAnchor, anchor);
        Assert.Equal(
            ["runtime:import:./js/audio.js", "module:initialize"],
            calls.Take(2));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StartWithoutUserGestureAsync_BrowserAnswer_IsReturnedWithoutInitializingAudio(
        bool browserStartsAudio)
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(
            calls,
            new AudioClockAnchor(2),
            startsWithoutUserGesture: browserStartsAudio);
        var runtime = new RecordingJsRuntime(calls, module);
        await using var session = new WebAudioSession(runtime);

        using var page = DotNetObjectReference.Create(this);

        bool hasStarted = await session.StartWithoutUserGestureAsync(page);

        Assert.Equal(browserStartsAudio, hasStarted);
        Assert.False(session.IsInitialized);
        Assert.Equal(
            ["runtime:import:./js/audio.js", "module:startWithoutUserGesture"],
            calls);
    }

    [Fact]
    public async Task StartPianoSampleDownloadAsync_BeforeAudioIsEnabled_StartsTheDownloadWithoutInitializingAudio()
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2));
        await using var session = new WebAudioSession(new RecordingJsRuntime(calls, module));

        await session.StartPianoSampleDownloadAsync();

        Assert.False(session.IsInitialized);
        Assert.Equal(
            ["runtime:import:./js/audio.js", "module:startPianoSampleDownload"],
            calls);
    }

    [Fact]
    public async Task InitializeAsync_JavaScriptFails_ReportsOperationAndLeavesAudioUninitialized()
    {
        var failure = new JSException("The audio context could not start.");
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2), initializationFailure: failure);
        await using var session = new WebAudioSession(new RecordingJsRuntime(calls, module));

        var exception = await Assert.ThrowsAsync<JSException>(() => session.InitializeAsync().AsTask());

        Assert.Contains("initialize", exception.Message, StringComparison.Ordinal);
        Assert.Same(failure, exception.InnerException);
        Assert.False(session.IsInitialized);
    }

    [Fact]
    public async Task InitializeAsync_AfterStartAttempt_ReusesTheImportedModule()
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2));
        var runtime = new RecordingJsRuntime(calls, module);
        await using var session = new WebAudioSession(runtime);
        using var page = DotNetObjectReference.Create(this);
        await session.StartWithoutUserGestureAsync(page);

        await session.InitializeAsync();

        Assert.Single(calls, call => call.StartsWith("runtime:import:", StringComparison.Ordinal));
        Assert.Contains("module:initialize", calls);
    }

    [Fact]
    public async Task NoteCommands_ReplayedNoteThenClear_PreserveCommandOrder()
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2));
        var runtime = new RecordingJsRuntime(calls, module);
        await using var session = new WebAudioSession(runtime);
        var pitch = new Pitch(NoteLetter.C, 0, 4);
        await session.InitializeAsync();

        await session.StartNoteAsync("KeyA", pitch, TimeSpan.FromSeconds(2));
        await session.StopNoteAsync("KeyA", TimeSpan.FromSeconds(2.25));
        await session.StartNoteAsync("KeyA", pitch, TimeSpan.FromSeconds(2.5));
        await session.ClearAsync(TimeSpan.FromSeconds(2.75));

        Assert.Equal(
            [
                "runtime:import:./js/audio.js",
                "module:initialize",
                "module:noteOn",
                "module:noteOff",
                "module:noteOn",
                "module:clear",
            ],
            calls.Take(6));
    }

    [Fact]
    public async Task PedalCommands_NoteLetGoUnderThePedal_TellTheBrowserToHoldItUntilThePedalComesUp()
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2));
        await using var session = new WebAudioSession(new RecordingJsRuntime(calls, module));
        await session.InitializeAsync();

        await session.StopNoteAsync("KeyA", TimeSpan.FromSeconds(2.25), isHeldByPedal: true);
        await session.LiftPedalAsync(TimeSpan.FromSeconds(3));

        Assert.Equal(["KeyA", 2.25, true], module.Arguments["noteOff"]!);
        Assert.Equal([3.0], module.Arguments["liftPedal"]!);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StartNoteAsync_ShouldMeasureLatency_IsPassedToTheBrowser(bool shouldMeasureLatency)
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2));
        var runtime = new RecordingJsRuntime(calls, module);
        await using var session = new WebAudioSession(runtime);
        await session.InitializeAsync();

        await session.StartNoteAsync(
            "KeyA",
            new Pitch(NoteLetter.A, 0, 4),
            TimeSpan.FromSeconds(2.5),
            shouldMeasureLatency);

        Assert.Equal(shouldMeasureLatency, module.Arguments["noteOn"]![3]);
    }

    [Fact]
    public async Task SoundSourceCommands_PianoMode_UseDefaultVelocityForNotesAndScore()
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2));
        var runtime = new RecordingJsRuntime(calls, module);
        await using var session = new WebAudioSession(runtime);
        var pitch = new Pitch(NoteLetter.A, 0, 4);
        await session.InitializeAsync();

        await session.SetSoundSourceAsync(BrowserSoundSource.Piano);
        await session.StartNoteAsync("KeyA", pitch, TimeSpan.FromSeconds(2));
        await session.ScheduleScoreAsync(
            [new BrowserScoreAudioEvent("score-0", 440, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(0.5))]);

        Assert.Equal(["piano"], module.Arguments["setSoundSource"]);
        Assert.Equal(WebAudioSession.DefaultNoteVelocity, module.Arguments["noteOn"]![4]);
        var scheduleArguments = Assert.Single(module.Arguments["scheduleScore"]!);
        var scheduleBatch = Assert.IsAssignableFrom<Array>(scheduleArguments);
        dynamic command = Assert.Single(scheduleBatch.Cast<object>());
        Assert.Equal(WebAudioSession.DefaultNoteVelocity, (int)command.Velocity);
    }

    [Theory]
    [InlineData("synth", "Synth")]
    [InlineData("piano", "Piano")]
    [InlineData("external-midi", "ExternalMidi")]
    public async Task GetSoundSourceAsync_SavedSource_ReturnsBrowserSoundSource(
        string savedSource,
        string expectedSourceName)
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2), savedSource);
        var runtime = new RecordingJsRuntime(calls, module);
        await using var session = new WebAudioSession(runtime);
        await session.InitializeAsync();
        BrowserSoundSource expectedSource = Enum.Parse<BrowserSoundSource>(expectedSourceName);

        BrowserSoundSource source = await session.GetSoundSourceAsync();

        Assert.Equal(expectedSource, source);
        Assert.Contains("module:getSoundSource", calls);
    }

    [Fact]
    public async Task SetSoundSourceAsync_ExternalMidi_UsesBrowserContractValue()
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2));
        var runtime = new RecordingJsRuntime(calls, module);
        await using var session = new WebAudioSession(runtime);
        await session.InitializeAsync();

        await session.SetSoundSourceAsync(BrowserSoundSource.ExternalMidi);

        Assert.Equal(["external-midi"], module.Arguments["setSoundSource"]);
    }

    [Fact]
    public async Task GetSchedulingLatencyAsync_InitializedSession_RequestsOneSummary()
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2));
        var runtime = new RecordingJsRuntime(calls, module);
        await using var session = new WebAudioSession(runtime);
        await session.InitializeAsync();

        await session.GetSchedulingLatencyAsync();

        Assert.Contains("module:getSchedulingLatency", calls);
    }

    [Fact]
    public async Task ScoreCommands_InitializedSession_QueryClockThenScheduleAndStopBatch()
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2));
        var runtime = new RecordingJsRuntime(calls, module);
        await using var session = new WebAudioSession(runtime);
        await session.InitializeAsync();
        BrowserScoreAudioEvent[] events =
        [
            new("score-0", 440, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(0.5)),
            new("score-1", 660, TimeSpan.FromSeconds(3.5), TimeSpan.FromSeconds(0.25)),
        ];

        TimeSpan currentTime = await session.GetCurrentTimeAsync();
        await session.ScheduleScoreAsync(events);
        await session.StopScoreAsync();

        Assert.Equal(TimeSpan.FromSeconds(3), currentTime);
        Assert.Contains("module:scheduleScore", calls);
        Assert.Contains("module:stopScore", calls);
        var scheduleArguments = Assert.Single(module.Arguments["scheduleScore"]!);
        var scheduleBatch = Assert.IsAssignableFrom<Array>(scheduleArguments);
        Assert.Equal(2, scheduleBatch.Length);
    }

    [Theory]
    [InlineData(null, 1)]
    [InlineData(0.3, 0.3)]
    public async Task ScheduleScoreAsync_Volume_SendsItWithEveryEvent(double? volume, double expected)
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2));
        var runtime = new RecordingJsRuntime(calls, module);
        await using var session = new WebAudioSession(runtime);
        await session.InitializeAsync();
        BrowserScoreAudioEvent[] events =
        [
            new("score-0", 440, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(0.5)),
            new("score-1", 660, TimeSpan.FromSeconds(3.5), TimeSpan.FromSeconds(0.25)),
        ];

        await (volume is { } quieter ? session.ScheduleScoreAsync(events, quieter) : session.ScheduleScoreAsync(events));

        var scheduleBatch = Assert.IsAssignableFrom<Array>(Assert.Single(module.Arguments["scheduleScore"]!));
        Assert.All(scheduleBatch.Cast<dynamic>(), command => Assert.Equal(expected, (double)command.Volume));
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    public async Task ScheduleScoreAsync_VolumeOutsideZeroToOne_Throws(double volume)
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2));
        var runtime = new RecordingJsRuntime(calls, module);
        await using var session = new WebAudioSession(runtime);
        await session.InitializeAsync();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => session.ScheduleScoreAsync([], volume).AsTask());
        Assert.False(module.Arguments.ContainsKey("scheduleScore"));
    }

    [Fact]
    public async Task ScheduleScoreAheadAsync_InitializedSession_PassesOffsetsAndLeadAndReturnsThePickedAnchor()
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2));
        var runtime = new RecordingJsRuntime(calls, module);
        await using var session = new WebAudioSession(runtime);
        await session.InitializeAsync();

        TimeSpan anchor = await session.ScheduleScoreAheadAsync(
            [
                new BrowserScoreAudioEvent("score-0", 440, TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(0.25)),
                new BrowserScoreAudioEvent("score-1", 660, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(0.5)),
            ],
            TimeSpan.FromMilliseconds(50));

        Assert.Equal(TimeSpan.FromSeconds(4.25), anchor);
        var arguments = module.Arguments["scheduleScoreAhead"]!;
        // One byte array of frequency, start and duration per event: Blazor passes bytes across in a few milliseconds,
        // where a thousand event objects took a tenth of a second of WebAssembly time.
        byte[] packedEvents = Assert.IsType<byte[]>(arguments[0]);
        Assert.Equal([440, 0.5, 0.25, 660, 1, 0.5], MemoryMarshal.Cast<byte, double>(packedEvents).ToArray());
        Assert.Equal(0.05, arguments[1]);
        Assert.Equal(WebAudioSession.DefaultNoteVelocity, arguments[2]);
    }

    [Fact]
    public async Task ScheduleScoreAheadAsync_Click_IsPassedWithTheEvents()
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2));
        await using var session = new WebAudioSession(new RecordingJsRuntime(calls, module));
        await session.InitializeAsync();
        var grid = new MetronomeGrid(TimeSpan.FromSeconds(-1), new Tempo(120), new TimeSignature(6, new NoteValue(8)));
        var click = new ScoreClick(
            [new MetronomeClickSection(new MetronomeSection(TimeSpan.Zero, grid), [0, 3])],
            1,
            MetronomeTimbre.Triangle)
        {
            ScorePosition = TimeSpan.FromSeconds(1.2),
        };

        await session.ScheduleScoreAheadAsync([], TimeSpan.FromMilliseconds(50), click);

        // The names audio.js reads, in the JSON that Blazor sends it.
        Assert.Equal(
            """{"scorePositionSeconds":1.2,"sections":[{"startSeconds":0,"anchorSeconds":-1,"secondsPerBeat":0.5,"beatsPerMeasure":6,"groupStartBeatIndices":[0,3]}],"volume":1,"timbre":"triangle"}""",
            JsonSerializer.Serialize(module.Arguments["scheduleScoreAhead"]![3], JsonSerializerOptions.Web));
    }

    [Fact]
    public async Task MetronomeCommands_InitializedSession_StartsStopsAndChangesSound()
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2));
        var runtime = new RecordingJsRuntime(calls, module);
        await using var session = new WebAudioSession(runtime);
        await session.InitializeAsync();

        await session.StartMetronomeAsync(
            TimeSpan.FromSeconds(12.05),
            TimeSpan.FromSeconds(0.5),
            6,
            [0, 3],
            1,
            MetronomeTimbre.Sine,
            beatCount: 4);
        await session.SetMetronomeSoundAsync(0.3, MetronomeTimbre.Triangle);
        await session.MoveMetronomeDownbeatAsync(-2);
        await session.StopMetronomeAsync();

        Assert.Contains("module:startMetronome", calls);
        Assert.Contains("module:setMetronomeSound", calls);
        Assert.Contains("module:stopMetronome", calls);
        Assert.Equal([12.05, 0.5, 6, new[] { 0, 3 }, 1d, "sine", 4], module.Arguments["startMetronome"]);
        Assert.Equal([0.3d, "triangle"], module.Arguments["setMetronomeSound"]);
        Assert.Equal([-2], module.Arguments["moveMetronomeDownbeat"]);
    }

    [Fact]
    public async Task StartMetronomeAheadAsync_InitializedSession_ReturnsTheFirstBeatTheAudioEnginePicked()
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2));
        await using var session = new WebAudioSession(new RecordingJsRuntime(calls, module));
        await session.InitializeAsync();

        TimeSpan anchor = await session.StartMetronomeAheadAsync(
            TimeSpan.FromMilliseconds(50),
            TimeSpan.FromSeconds(0.5),
            6,
            [0, 3],
            1,
            MetronomeTimbre.Sine,
            beatCount: 6);

        Assert.Equal(TimeSpan.FromSeconds(5.5), anchor);
        Assert.Equal([0.05, 0.5, 6, new[] { 0, 3 }, 1d, "sine", 6], module.Arguments["startMetronomeAhead"]);
    }

    [Fact]
    public async Task StartMetronomeAlongAsync_SectionsOfARun_SendsTheirBeatsOnTheAudioClock()
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2));
        await using var session = new WebAudioSession(new RecordingJsRuntime(calls, module));
        await session.InitializeAsync();
        var grid = new MetronomeGrid(TimeSpan.FromSeconds(10), new Tempo(120), new TimeSignature(6, new NoteValue(8)));

        await session.StartMetronomeAlongAsync(
            TimeSpan.FromMilliseconds(50),
            [new MetronomeClickSection(new MetronomeSection(TimeSpan.FromSeconds(12), grid), [0, 3])],
            0.6,
            MetronomeTimbre.Triangle);

        object?[] arguments = module.Arguments["startMetronomeAlong"]!;
        Assert.Equal([0.05, 0.6, "triangle"], new[] { arguments[0], arguments[2], arguments[3] });
        Assert.Equal(
            "[{\"startSeconds\":12,\"anchorSeconds\":10,\"secondsPerBeat\":0.5,\"beatsPerMeasure\":6,\"groupStartBeatIndices\":[0,3]}]",
            JsonSerializer.Serialize(arguments[1], JsonSerializerOptions.Web));
    }

    [Fact]
    public async Task StartMetronomeRunAsync_SectionsFromZero_ReturnsWhereTheAudioEnginePutThem()
    {
        var calls = new List<string>();
        var module = new RecordingJsModule(calls, new AudioClockAnchor(2));
        await using var session = new WebAudioSession(new RecordingJsRuntime(calls, module));
        await session.InitializeAsync();
        var grid = new MetronomeGrid(TimeSpan.Zero, new Tempo(120), new TimeSignature(3, new NoteValue(4)));

        TimeSpan start = await session.StartMetronomeRunAsync(
            TimeSpan.FromMilliseconds(50),
            [new MetronomeClickSection(new MetronomeSection(TimeSpan.Zero, grid), [0])],
            1,
            MetronomeTimbre.Sine);

        Assert.Equal(TimeSpan.FromSeconds(6.5), start);
        object?[] arguments = module.Arguments["startMetronomeRun"]!;
        Assert.Equal([0.05, 1d, "sine"], new[] { arguments[0], arguments[2], arguments[3] });
        Assert.Equal(
            "[{\"startSeconds\":0,\"anchorSeconds\":0,\"secondsPerBeat\":0.5,\"beatsPerMeasure\":3,\"groupStartBeatIndices\":[0]}]",
            JsonSerializer.Serialize(arguments[1], JsonSerializerOptions.Web));
    }

    private sealed class RecordingJsRuntime(List<string> calls, IJSObjectReference module) : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(
            string identifier,
            CancellationToken cancellationToken,
            object?[]? args)
        {
            calls.Add($"runtime:{identifier}:{args?[0]}");
            return ValueTask.FromResult((TValue)module);
        }
    }

    private sealed class RecordingJsModule(
        List<string> calls,
        AudioClockAnchor anchor,
        string soundSource = "piano",
        bool startsWithoutUserGesture = false,
        JSException? initializationFailure = null) : IJSObjectReference
    {
        internal Dictionary<string, object?[]?> Arguments { get; } = new(StringComparer.Ordinal);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(
            string identifier,
            CancellationToken cancellationToken,
            object?[]? args)
        {
            calls.Add($"module:{identifier}");
            Arguments[identifier] = args;
            if (identifier == "initialize" && initializationFailure is not null)
            {
                return ValueTask.FromException<TValue>(initializationFailure);
            }

            object? result = identifier switch
            {
                "initialize" => anchor,
                "getCurrentTime" => 3.0,
                "scheduleScoreAhead" => 4.25,
                "startMetronomeAhead" => 5.5,
                "startMetronomeRun" => 6.5,
                "getSoundSource" => soundSource,
                "startWithoutUserGesture" => startsWithoutUserGesture,
                _ => default(TValue),
            };
            return ValueTask.FromResult((TValue)result!);
        }

        public ValueTask DisposeAsync()
        {
            calls.Add("module:dispose-reference");
            return ValueTask.CompletedTask;
        }
    }
}
