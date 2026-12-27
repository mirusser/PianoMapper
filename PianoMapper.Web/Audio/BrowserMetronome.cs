using PianoMapper.Music;
using PianoMapper.Web.Playback;

namespace PianoMapper.Web.Audio;

internal sealed class BrowserMetronome(IBrowserMetronomeAudio audio)
{
    private static readonly TimeSpan SchedulingLead = TimeSpan.FromMilliseconds(50);

    // What it clicks: the sections of the run it goes along with, or the one of its own; none while stopped.
    private IReadOnlyList<MetronomeSection> sections = [];

    internal MetronomeGrid? Grid => sections.FirstOrDefault()?.Grid;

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
        SetGrid(grid with { Anchor = anchor });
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
        SetGrid(grid);
    }

    /// <summary>
    /// Starts the click on the beats of a run that is going on, from its next beat. The chosen beat grouping is for the meter
    /// the run opens in.
    /// </summary>
    internal async ValueTask StartAsync(
        IReadOnlyList<MetronomeSection> sections,
        MetronomeOptions options,
        CancellationToken cancellationToken = default)
    {
        options.Validate();
        await audio.StartMetronomeAlongAsync(
            SchedulingLead,
            CreateClickSections(sections, options),
            options.Volume,
            options.Timbre,
            cancellationToken);
        this.sections = sections;
    }

    /// <summary>The beats that click at <paramref name="time"/>, or null while the metronome is stopped.</summary>
    internal MetronomeGrid? GetGridAt(TimeSpan time) =>
        sections.LastOrDefault(section => section.Start <= time)?.Grid ?? Grid;

    /// <summary>
    /// The click for the audio engine to start together with a score; once it has, <see cref="FollowScoreClick"/> makes it
    /// this metronome's.
    /// </summary>
    internal static ScoreClick CreateScoreClick(Score score)
    {
        var options = new MetronomeOptions();
        return new ScoreClick(
            CreateClickSections(ScoreMeters.GetMetronomeSections(score, TimeSpan.Zero), options),
            options.Volume,
            options.Timbre);
    }

    internal void FollowScoreClick(Score score, TimeSpan anchor) =>
        sections = ScoreMeters.GetMetronomeSections(score, anchor);

    internal async ValueTask StopAsync(CancellationToken cancellationToken = default)
    {
        await audio.StopMetronomeAsync(cancellationToken);
        sections = [];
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

    // The chosen beat grouping is for the meter the first section is in.
    private static MetronomeClickSection[] CreateClickSections(
        IReadOnlyList<MetronomeSection> sections,
        MetronomeOptions options) =>
        [
            .. sections.Select(section => new MetronomeClickSection(
                section,
                MetronomeAccentPattern.Create(
                    section.Grid,
                    section.Grid.TimeSignature == sections[0].Grid.TimeSignature ? options.GroupLengths : null)
                    .GroupStartBeatIndices)),
        ];

    private void SetGrid(MetronomeGrid grid) => sections = [new MetronomeSection(grid.Anchor, grid)];
}
