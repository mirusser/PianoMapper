using PianoMapper.Web.Audio;

namespace PianoMapper.Web.Playback;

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

    ValueTask SetMetronomeSoundAsync(
        double volume,
        MetronomeTimbre timbre,
        CancellationToken cancellationToken = default);

    ValueTask StopMetronomeAsync(CancellationToken cancellationToken = default);
}
