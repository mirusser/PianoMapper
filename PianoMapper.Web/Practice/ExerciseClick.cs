using PianoMapper.Music;
using PianoMapper.Web.Audio;
using PianoMapper.Web.Playback;

namespace PianoMapper.Web.Practice;

/// <summary>
/// The metronome click a timed run starts for itself (a play-along count-in, or a wait-for-me run's click anchored on
/// the learner's first key, and optionally the steady click while the run is played). It shares the page's <see cref="BrowserMetronome"/> with the manual metronome, so it remembers which beat
/// grid it started: stopping it never silences a metronome the learner started themselves, and a manual restart takes
/// ownership of the click away from the run.
/// </summary>
internal sealed class ExerciseClick(BrowserMetronome metronome)
{
    private MetronomeGrid? startedGrid;

    internal bool IsRunning => startedGrid is not null && ReferenceEquals(metronome.Grid, startedGrid);

    /// <summary>
    /// Starts the click a moment from now and returns the audio-clock time of its first beat, for a run to follow; with
    /// <paramref name="beatCount"/> it clicks only that many beats, such as a count-in.
    /// </summary>
    internal async ValueTask<TimeSpan> StartAsync(
        Score score,
        int? beatCount = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(score);
        await metronome.StartAsync(
            score.TimeSignature,
            score.Tempo,
            cancellationToken,
            new MetronomeOptions { BeatCount = beatCount });
        startedGrid = metronome.Grid;
        return startedGrid!.Anchor;
    }

    /// <summary>Starts the click on an explicit audio-clock anchor: the learner's first key.</summary>
    internal async ValueTask StartAsync(
        Score score,
        TimeSpan anchor,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(score);
        await metronome.StartAsync(score.TimeSignature, score.Tempo, anchor, cancellationToken);
        startedGrid = metronome.Grid;
    }

    /// <summary>The click for score playback to start together with <paramref name="score"/>.</summary>
    internal ScoreClick CreateScoreClick(Score score)
    {
        ArgumentNullException.ThrowIfNull(score);
        return metronome.CreateScoreClick(score);
    }

    /// <summary>
    /// Takes over the click that started together with <paramref name="score"/>, whose first measure starts at
    /// <paramref name="anchor"/> on the audio clock.
    /// </summary>
    internal async ValueTask FollowScoreAsync(Score score, TimeSpan anchor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(score);
        metronome.FollowScoreClick(score, anchor);
        startedGrid = metronome.Grid;
        await metronome.RefreshSoundAsync(cancellationToken);
    }

    /// <summary>Silences the click, or lets it be heard again: see <see cref="BrowserMetronome.RefreshSoundAsync"/>.</summary>
    internal ValueTask RefreshSoundAsync(CancellationToken cancellationToken = default) =>
        metronome.RefreshSoundAsync(cancellationToken);

    internal async ValueTask StopAsync(CancellationToken cancellationToken = default)
    {
        bool ownsRunningClick = IsRunning;
        startedGrid = null;
        if (ownsRunningClick)
        {
            await metronome.StopAsync(cancellationToken);
        }
    }
}
