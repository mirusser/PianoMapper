using System.Runtime.InteropServices;
using Microsoft.JSInterop;
using Pianoer.Music;
using Pianoer.Web.Playback;

namespace Pianoer.Web.Audio;

internal sealed class WebAudioSession(IJSRuntime jsRuntime) : IBrowserScoreAudio, IBrowserMetronomeAudio, IAsyncDisposable
{
    private const string ModulePath = "./js/audio.js";
    private const string ExternalMidiSoundSourceName = "external-midi";
    internal const int DefaultNoteVelocity = 80;
    private const int PackedScoreEventValueCount = 3;

    private IJSObjectReference? module;
    private AudioClockAnchor? anchor;

    internal bool IsInitialized => anchor is not null;

    internal async ValueTask<AudioClockAnchor> InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (anchor is not null)
        {
            return anchor;
        }

        IJSObjectReference audioModule = await ImportModuleAsync(cancellationToken);
        anchor = await audioModule.InvokeModuleAsync<AudioClockAnchor>("initialize", cancellationToken);
        return anchor;
    }

    /// <summary>
    /// Tries to start audio without a user gesture and returns whether the browser let it. If it did not, the page's
    /// <c>HandleAudioAllowedAsync</c> is called once audio may start: in the first click, tap or key press.
    /// </summary>
    internal async ValueTask<bool> StartWithoutUserGestureAsync<TPage>(
        DotNetObjectReference<TPage> page,
        CancellationToken cancellationToken = default)
        where TPage : class
    {
        IJSObjectReference audioModule = await ImportModuleAsync(cancellationToken);
        return await audioModule.InvokeModuleAsync<bool>("startWithoutUserGesture", cancellationToken, page);
    }

    /// <summary>
    /// Starts downloading every piano sample in the background, so that audio can be enabled later without a connection.
    /// Creates no audio context, so it is safe to call before the first click or key press.
    /// </summary>
    internal async ValueTask StartPianoSampleDownloadAsync(CancellationToken cancellationToken = default)
    {
        IJSObjectReference audioModule = await ImportModuleAsync(cancellationToken);
        await audioModule.InvokeModuleVoidAsync("startPianoSampleDownload", cancellationToken);
    }

    internal ValueTask StartNoteAsync(
        string noteId,
        Pitch pitch,
        TimeSpan startTime,
        bool shouldMeasureLatency = true,
        int velocity = DefaultNoteVelocity,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(velocity, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(velocity, 127);

        return GetInitializedModule().InvokeModuleVoidAsync(
            "noteOn",
            cancellationToken,
            noteId,
            pitch.Frequency,
            startTime.TotalSeconds,
            shouldMeasureLatency,
            velocity);
    }

    /// <summary>
    /// Whether the learner chose the MIDI piano's sound, but audio started before the piano was connected and uses this
    /// device meanwhile.
    /// </summary>
    internal ValueTask<bool> IsMidiSoundWaitingAsync(CancellationToken cancellationToken = default) =>
        GetInitializedModule().InvokeModuleAsync<bool>("isMidiSoundWaiting", cancellationToken);

    internal ValueTask SetSoundSourceAsync(
        BrowserSoundSource soundSource,
        CancellationToken cancellationToken = default)
    {
        string sourceName = soundSource switch
        {
            BrowserSoundSource.Synth => "synth",
            BrowserSoundSource.Piano => "piano",
            BrowserSoundSource.ExternalMidi => ExternalMidiSoundSourceName,
            _ => throw new ArgumentOutOfRangeException(nameof(soundSource)),
        };
        return GetInitializedModule().InvokeModuleVoidAsync("setSoundSource", cancellationToken, sourceName);
    }

    internal async ValueTask<BrowserSoundSource> GetSoundSourceAsync(
        CancellationToken cancellationToken = default)
    {
        string sourceName = await GetInitializedModule().InvokeModuleAsync<string>(
            "getSoundSource",
            cancellationToken);
        return sourceName switch
        {
            "synth" => BrowserSoundSource.Synth,
            "piano" => BrowserSoundSource.Piano,
            ExternalMidiSoundSourceName => BrowserSoundSource.ExternalMidi,
            _ => throw new InvalidOperationException($"Unknown browser sound source: {sourceName}"),
        };
    }

    /// <summary>
    /// Ends a note or, with <paramref name="isHeldByPedal"/>, only lets go of its key: it then sounds on until
    /// <see cref="LiftPedalAsync"/> or until the same key is played again.
    /// </summary>
    internal ValueTask StopNoteAsync(
        string noteId,
        TimeSpan releaseTime,
        bool isHeldByPedal = false,
        CancellationToken cancellationToken = default) =>
        GetInitializedModule().InvokeModuleVoidAsync(
            "noteOff",
            cancellationToken,
            noteId,
            releaseTime.TotalSeconds,
            isHeldByPedal);

    /// <summary>Ends every note that only the sustain pedal still held.</summary>
    internal ValueTask LiftPedalAsync(
        TimeSpan releaseTime,
        CancellationToken cancellationToken = default) =>
        GetInitializedModule().InvokeModuleVoidAsync(
            "liftPedal",
            cancellationToken,
            releaseTime.TotalSeconds);

    internal ValueTask ClearAsync(
        TimeSpan releaseTime,
        CancellationToken cancellationToken = default) =>
        GetInitializedModule().InvokeModuleVoidAsync(
            "clear",
            cancellationToken,
            releaseTime.TotalSeconds);

    internal ValueTask<AudioLatencySummary> GetSchedulingLatencyAsync(
        CancellationToken cancellationToken = default) =>
        GetInitializedModule().InvokeModuleAsync<AudioLatencySummary>(
            "getSchedulingLatency",
            cancellationToken);

    public async ValueTask<TimeSpan> GetCurrentTimeAsync(CancellationToken cancellationToken = default)
    {
        double seconds = await GetInitializedModule().InvokeModuleAsync<double>(
            "getCurrentTime",
            cancellationToken);
        return TimeSpan.FromSeconds(seconds);
    }

    public ValueTask ScheduleScoreAsync(
        IReadOnlyList<BrowserScoreAudioEvent> events,
        double volume = 1,
        CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(volume);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(volume, 1);
        return GetInitializedModule().InvokeModuleVoidAsync(
            "scheduleScore",
            cancellationToken,
            [CreateScoreCommands(events, volume)]);
    }

    public async ValueTask<TimeSpan> ScheduleScoreAheadAsync(
        IReadOnlyList<BrowserScoreAudioEvent> events,
        TimeSpan lead,
        ScoreClick? click = null,
        CancellationToken cancellationToken = default)
    {
        double anchorSeconds = await GetInitializedModule().InvokeModuleAsync<double>(
            "scheduleScoreAhead",
            cancellationToken,
            [PackScoreEvents(events), lead.TotalSeconds, DefaultNoteVelocity, CreateScoreClickCommand(click)]);
        return TimeSpan.FromSeconds(anchorSeconds);
    }

    public ValueTask StopScoreAsync(CancellationToken cancellationToken = default) =>
        GetInitializedModule().InvokeModuleVoidAsync("stopScore", cancellationToken);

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
        double anchorSeconds = await GetInitializedModule().InvokeModuleAsync<double>(
            "startMetronomeAhead",
            cancellationToken,
            lead.TotalSeconds,
            beatDuration.TotalSeconds,
            beatsPerMeasure,
            groupStartBeatIndices,
            volume,
            timbre.ToString().ToLowerInvariant(),
            beatCount);
        return TimeSpan.FromSeconds(anchorSeconds);
    }

    public ValueTask StartMetronomeAsync(
        TimeSpan anchor,
        TimeSpan beatDuration,
        int beatsPerMeasure,
        IReadOnlyList<int> groupStartBeatIndices,
        double volume,
        MetronomeTimbre timbre,
        int? beatCount = null,
        CancellationToken cancellationToken = default) =>
        GetInitializedModule().InvokeModuleVoidAsync(
            "startMetronome",
            cancellationToken,
            anchor.TotalSeconds,
            beatDuration.TotalSeconds,
            beatsPerMeasure,
            groupStartBeatIndices,
            volume,
            timbre.ToString().ToLowerInvariant(),
            beatCount);

    public ValueTask StartMetronomeAlongAsync(
        TimeSpan lead,
        IReadOnlyList<MetronomeClickSection> sections,
        double volume,
        MetronomeTimbre timbre,
        CancellationToken cancellationToken = default) =>
        GetInitializedModule().InvokeModuleVoidAsync(
            "startMetronomeAlong",
            cancellationToken,
            lead.TotalSeconds,
            CreateSectionCommands(sections),
            volume,
            timbre.ToString().ToLowerInvariant());

    public async ValueTask<TimeSpan> StartMetronomeRunAsync(
        TimeSpan lead,
        IReadOnlyList<MetronomeClickSection> sections,
        double volume,
        MetronomeTimbre timbre,
        CancellationToken cancellationToken = default) =>
        TimeSpan.FromSeconds(await GetInitializedModule().InvokeModuleAsync<double>(
            "startMetronomeRun",
            cancellationToken,
            lead.TotalSeconds,
            CreateSectionCommands(sections),
            volume,
            timbre.ToString().ToLowerInvariant()));

    public ValueTask StopMetronomeAsync(CancellationToken cancellationToken = default) =>
        GetInitializedModule().InvokeModuleVoidAsync("stopMetronome", cancellationToken);

    public ValueTask MoveMetronomeDownbeatAsync(int beats, CancellationToken cancellationToken = default) =>
        GetInitializedModule().InvokeModuleVoidAsync("moveMetronomeDownbeat", cancellationToken, beats);

    public ValueTask SetMetronomeSoundAsync(
        double volume,
        MetronomeTimbre timbre,
        CancellationToken cancellationToken = default) =>
        GetInitializedModule().InvokeModuleVoidAsync(
            "setMetronomeSound",
            cancellationToken,
            volume,
            timbre.ToString().ToLowerInvariant());

    public async ValueTask DisposeAsync()
    {
        if (module is null)
        {
            return;
        }

        await module.InvokeModuleVoidAsync("dispose");
        await module.DisposeAsync();
    }

    private static object[] CreateScoreCommands(IReadOnlyList<BrowserScoreAudioEvent> events, double volume) =>
        events.Select(scoreEvent => (object)new
        {
            scoreEvent.NoteId,
            scoreEvent.Frequency,
            Velocity = DefaultNoteVelocity,
            Volume = volume,
            StartTimeSeconds = scoreEvent.StartTime.TotalSeconds,
            DurationSeconds = scoreEvent.Duration.TotalSeconds,
        }).ToArray();

    private static object? CreateScoreClickCommand(ScoreClick? click) =>
        click is null
            ? null
            : new
            {
                ScorePositionSeconds = click.ScorePosition.TotalSeconds,
                Sections = CreateSectionCommands(click.Sections),
                click.Volume,
                Timbre = click.Timbre.ToString().ToLowerInvariant(),
            };

    private static object[] CreateSectionCommands(IReadOnlyList<MetronomeClickSection> sections) =>
        sections.Select(section => (object)new
        {
            StartSeconds = section.Section.Start.TotalSeconds,
            AnchorSeconds = section.Section.Grid.Anchor.TotalSeconds,
            SecondsPerBeat = section.Section.Grid.BeatDuration.TotalSeconds,
            BeatsPerMeasure = section.Section.Grid.TimeSignature.Numerator,
            section.GroupStartBeatIndices,
        }).ToArray();

    // Frequency, start and duration of every event as one byte array, which Blazor passes across in a few milliseconds
    // where a thousand event objects took a tenth of a second of WebAssembly time. The audio engine names the notes by
    // their position, so their ids are not sent.
    private static byte[] PackScoreEvents(IReadOnlyList<BrowserScoreAudioEvent> events)
    {
        var values = new double[events.Count * PackedScoreEventValueCount];
        for (int index = 0; index < events.Count; index++)
        {
            values[index * PackedScoreEventValueCount] = events[index].Frequency;
            values[(index * PackedScoreEventValueCount) + 1] = events[index].StartTime.TotalSeconds;
            values[(index * PackedScoreEventValueCount) + 2] = events[index].Duration.TotalSeconds;
        }

        return MemoryMarshal.AsBytes(values.AsSpan()).ToArray();
    }

    private async ValueTask<IJSObjectReference> ImportModuleAsync(CancellationToken cancellationToken) =>
        module ??= await jsRuntime.ImportModuleAsync(ModulePath, cancellationToken);

    private IJSObjectReference GetInitializedModule() =>
        IsInitialized
            ? module!
            : throw new InvalidOperationException("Audio is not initialized.");
}
