using PianoMapper.Music;
using PianoMapper.Web.Audio;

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

    internal async ValueTask StartAsync(Score score, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(score);
        await metronome.StartAsync(score.TimeSignature, score.Tempo, cancellationToken);
        startedGrid = metronome.Grid;
    }

    /// <summary>
    /// Starts the click on an explicit audio-clock anchor, so it lines up with a run scheduled elsewhere; with
    /// <paramref name="beatCount"/> it clicks only that many beats, such as a count-in.
    /// </summary>
    internal async ValueTask StartAsync(
        Score score,
        TimeSpan anchor,
        int? beatCount = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(score);
        await metronome.StartAsync(
            score.TimeSignature,
            score.Tempo,
            anchor,
            cancellationToken,
            new MetronomeOptions { BeatCount = beatCount });
        startedGrid = metronome.Grid;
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
