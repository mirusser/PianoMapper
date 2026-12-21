using PianoMapper.Music;
using PianoMapper.Web.Playback;

namespace PianoMapper.Web.Audio;

internal sealed class BrowserMetronome(IBrowserMetronomeAudio audio)
{
    private static readonly TimeSpan SchedulingLead = TimeSpan.FromMilliseconds(50);

    internal MetronomeGrid? Grid { get; private set; }

    internal bool IsRunning => Grid is not null;

    /// <summary>Starts the click a moment from now, on the anchor the audio engine picks for its first beat.</summary>
    internal async ValueTask StartAsync(
        TimeSignature timeSignature,
        Tempo tempo,
        CancellationToken cancellationToken = default,
        MetronomeOptions? options = null)
    {
        options ??= new MetronomeOptions();
        options.Validate();
        var grid = new MetronomeGrid(TimeSpan.Zero, tempo, timeSignature);
        MetronomeAccentPattern accentPattern = MetronomeAccentPattern.Create(grid, options.GroupLengths);
        TimeSpan anchor = await audio.StartMetronomeAheadAsync(
            SchedulingLead,
            grid.BeatDuration,
            grid.TimeSignature.Numerator,
            accentPattern.GroupStartBeatIndices,
            options.Volume,
            options.Timbre,
            options.BeatCount,
            cancellationToken);
        Grid = grid with { Anchor = anchor };
    }

    /// <summary>
    /// Starts the click on a caller-chosen audio-clock anchor, used verbatim: for a click that has to line up with
    /// something that has already happened (the learner's first key) instead of starting "a moment from now".
    /// </summary>
    internal async ValueTask StartAsync(
        TimeSignature timeSignature,
        Tempo tempo,
        TimeSpan anchor,
        CancellationToken cancellationToken = default,
        MetronomeOptions? options = null)
    {
        options ??= new MetronomeOptions();
        options.Validate();
        var grid = new MetronomeGrid(anchor, tempo, timeSignature);
        MetronomeAccentPattern accentPattern = MetronomeAccentPattern.Create(grid, options.GroupLengths);
        await audio.StartMetronomeAsync(
            grid.Anchor,
            grid.BeatDuration,
            grid.TimeSignature.Numerator,
            accentPattern.GroupStartBeatIndices,
            options.Volume,
            options.Timbre,
            options.BeatCount,
            cancellationToken);
        Grid = grid;
    }

    /// <summary>
    /// The click for the audio engine to start together with a score; once it has, <see cref="FollowScoreClick"/> makes it
    /// this metronome's.
    /// </summary>
    internal static ScoreClick CreateScoreClick(TimeSignature timeSignature, Tempo tempo)
    {
        var options = new MetronomeOptions();
        var grid = new MetronomeGrid(TimeSpan.Zero, tempo, timeSignature);
        return new ScoreClick(
            grid.BeatDuration,
            grid.TimeSignature.Numerator,
            MetronomeAccentPattern.Create(grid, options.GroupLengths).GroupStartBeatIndices,
            options.Volume,
            options.Timbre);
    }

    internal void FollowScoreClick(TimeSignature timeSignature, Tempo tempo, TimeSpan anchor) =>
        Grid = new MetronomeGrid(anchor, tempo, timeSignature);

    internal async ValueTask StopAsync(CancellationToken cancellationToken = default)
    {
        await audio.StopMetronomeAsync(cancellationToken);
        Grid = null;
    }

    /// <summary>Changes the sound of an active grid without moving its beat positions.</summary>
    internal ValueTask SetSoundAsync(
        double volume,
        MetronomeTimbre timbre,
        CancellationToken cancellationToken = default)
    {
        new MetronomeOptions { Volume = volume, Timbre = timbre }.Validate();
        return IsRunning
            ? audio.SetMetronomeSoundAsync(volume, timbre, cancellationToken)
            : ValueTask.CompletedTask;
    }
}
