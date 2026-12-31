using Pianoer.Music;
using Pianoer.Web.Audio;
using Pianoer.Web.Playback;

namespace Pianoer.Web.Practice;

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

    /// <summary>Starts the click a moment from now and returns the audio-clock time of its first beat, for a run to follow.</summary>
    internal ValueTask<TimeSpan> StartAsync(Score score, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(score);
        return StartAsync(score, new MetronomeOptions(), cancellationToken);
    }

    /// <summary>
    /// Starts the click of a timed run of a loaded score, as <paramref name="choice"/> says, and returns the audio-clock time
    /// its count-in starts at. A count-in alone clicks no beat more, as one for beat 1 would already be on the FP-10 when the
    /// run stopped it. Turned off, the count-in still gives the run its time.
    /// </summary>
    internal async ValueTask<TimeSpan> StartScoreRunAsync(
        Score score,
        ExerciseMetronome choice,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(score);
        if (choice != ExerciseMetronome.On)
        {
            return await StartAsync(
                score,
                new MetronomeOptions
                {
                    BeatCount = ScoreMeters.GetCountInClickCount(score),
                    Volume = choice == ExerciseMetronome.Off ? 0 : 1,
                },
                cancellationToken);
        }

        TimeSpan countInStart = await metronome.StartRunAsync(score, cancellationToken);
        startedGrid = metronome.Grid;
        return countInStart;
    }

    /// <summary>
    /// The beats of a metronome that the learner started and hears at the tempo of <paramref name="score"/>, for a run to count
    /// from, or null.
    /// </summary>
    internal MetronomeGrid? GetHeardBeats(Score score)
    {
        ArgumentNullException.ThrowIfNull(score);
        return metronome is { IsSounding: true, Grid: { } grid } &&
            grid.Tempo == score.Tempo &&
            grid.TimeSignature == score.TimeSignature
                ? grid
                : null;
    }

    /// <summary>
    /// Starts the click on an explicit audio-clock anchor: the learner's first key, or the beat of <see cref="GetHeardBeats"/>
    /// closest to it. That metronome then goes on as the click of the run.
    /// </summary>
    internal async ValueTask StartAsync(
        Score score,
        TimeSpan anchor,
        CancellationToken cancellationToken = default)
    {
        await (GetHeardBeats(score) is null
            ? metronome.StartAsync(score.TimeSignature, score.Tempo, anchor, cancellationToken)
            : metronome.MoveDownbeatAsync(anchor, cancellationToken));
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

    private async ValueTask<TimeSpan> StartAsync(Score score, MetronomeOptions options, CancellationToken cancellationToken)
    {
        await metronome.StartAsync(score.TimeSignature, score.Tempo, cancellationToken, options);
        startedGrid = metronome.Grid;
        return startedGrid!.Anchor;
    }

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
