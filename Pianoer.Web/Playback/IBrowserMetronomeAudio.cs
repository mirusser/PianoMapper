using Pianoer.Web.Audio;

namespace Pianoer.Web.Playback;

internal interface IBrowserMetronomeAudio
{
    /// <summary>
    /// Starts the metronome <paramref name="lead"/> from now and returns the audio-clock time of its first beat. The audio
    /// engine picks it: read out here, the clock is already behind by the time the start arrives, and the first click is
    /// over before it sounds.
    /// </summary>
    ValueTask<TimeSpan> StartMetronomeAheadAsync(
        TimeSpan lead,
        TimeSpan beatDuration,
        int beatsPerMeasure,
        IReadOnlyList<int> groupStartBeatIndices,
        double volume,
        MetronomeTimbre timbre,
        int? beatCount = null,
        CancellationToken cancellationToken = default);

    ValueTask StartMetronomeAsync(
        TimeSpan anchor,
        TimeSpan beatDuration,
        int beatsPerMeasure,
        IReadOnlyList<int> groupStartBeatIndices,
        double volume,
        MetronomeTimbre timbre,
        int? beatCount = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts the metronome on the beats of a run that has its place on the audio clock already, from the first one that is
    /// at least <paramref name="lead"/> from now. The audio engine finds it, for the reason it picks the start of a metronome
    /// on its own.
    /// </summary>
    ValueTask StartMetronomeAlongAsync(
        TimeSpan lead,
        IReadOnlyList<MetronomeClickSection> sections,
        double volume,
        MetronomeTimbre timbre,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts the metronome of a practice run, whose <paramref name="sections"/> start with its count-in at zero, and returns
    /// the audio-clock time of that: <paramref name="lead"/> from now or, while the click of the run before still goes on, its
    /// next pulse. The audio engine picks it, as for <see cref="StartMetronomeAheadAsync"/>.
    /// </summary>
    ValueTask<TimeSpan> StartMetronomeRunAsync(
        TimeSpan lead,
        IReadOnlyList<MetronomeClickSection> sections,
        double volume,
        MetronomeTimbre timbre,
        CancellationToken cancellationToken = default);

    ValueTask SetMetronomeSoundAsync(
        double volume,
        MetronomeTimbre timbre,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes the beat <paramref name="beats"/> after the first one of the running metronome a first beat. No click moves: only
    /// the accents do.
    /// </summary>
    ValueTask MoveMetronomeDownbeatAsync(int beats, CancellationToken cancellationToken = default);

    ValueTask StopMetronomeAsync(CancellationToken cancellationToken = default);
}
