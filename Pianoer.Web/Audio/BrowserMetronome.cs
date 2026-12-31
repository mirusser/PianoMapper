using Pianoer.Music;
using Pianoer.Web.Playback;

namespace Pianoer.Web.Audio;

internal sealed class BrowserMetronome(IBrowserMetronomeAudio audio)
{
    private static readonly TimeSpan SchedulingLead = TimeSpan.FromMilliseconds(50);

    // What it clicks: the sections of the run it goes along with, or the one of its own; none while stopped.
    private IReadOnlyList<MetronomeSection> sections = [];
    private double volume;
    private MetronomeTimbre timbre;
    // What the audio engine was given last: the chosen volume, or 0 while silenced.
    private double soundingVolume;

    internal MetronomeGrid? Grid => sections.FirstOrDefault()?.Grid;

    internal bool IsRunning => Grid is not null;

    /// <summary>
    /// Whether no click may sound now. Asked whenever a click starts, whatever starts it, and by
    /// <see cref="RefreshSoundAsync"/>. The beats of a silenced metronome go on, as a run is timed by them.
    /// </summary>
    internal Func<bool> IsSilenced { get; set; } = static () => false;

    internal bool IsSounding => IsRunning && GetAudibleVolume() > 0;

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
            TakeSound(options.Volume, options.Timbre),
            options.Timbre,
            options.BeatCount,
            cancellationToken);
        SetGrid(grid with { Anchor = anchor });
        await RefreshSoundAsync(cancellationToken);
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
            TakeSound(options.Volume, options.Timbre),
            options.Timbre,
            options.BeatCount,
            cancellationToken);
        SetGrid(grid);
        await RefreshSoundAsync(cancellationToken);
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
            TakeSound(options.Volume, options.Timbre),
            options.Timbre,
            cancellationToken);
        this.sections = sections;
        await RefreshSoundAsync(cancellationToken);
    }

    /// <summary>
    /// Starts the click of a practice run of <paramref name="score"/>, from its count-in to its end, and returns the audio-clock
    /// time of its first beat.
    /// </summary>
    internal async ValueTask<TimeSpan> StartRunAsync(Score score, CancellationToken cancellationToken = default)
    {
        var options = new MetronomeOptions();
        TimeSpan countInStart = await audio.StartMetronomeRunAsync(
            SchedulingLead,
            CreateClickSections(ScoreMeters.GetRunMetronomeSections(score, TimeSpan.Zero), options),
            TakeSound(options.Volume, options.Timbre),
            options.Timbre,
            cancellationToken);
        sections = ScoreMeters.GetRunMetronomeSections(score, countInStart);
        await RefreshSoundAsync(cancellationToken);
        return countInStart;
    }

    /// <summary>The beats that click at <paramref name="time"/>, or null while the metronome is stopped.</summary>
    internal MetronomeGrid? GetGridAt(TimeSpan time) =>
        sections.LastOrDefault(section => section.Start <= time)?.Grid ?? Grid;

    /// <summary>
    /// The click for the audio engine to start together with a score; once it has, <see cref="FollowScoreClick"/> makes it
    /// this metronome's.
    /// </summary>
    internal ScoreClick CreateScoreClick(Score score)
    {
        var options = new MetronomeOptions();
        return new ScoreClick(
            CreateClickSections(ScoreMeters.GetMetronomeSections(score, TimeSpan.Zero), options),
            TakeSound(options.Volume, options.Timbre),
            options.Timbre);
    }

    internal void FollowScoreClick(Score score, TimeSpan anchor) =>
        sections = ScoreMeters.GetMetronomeSections(score, anchor);

    /// <summary>
    /// Counts the measures of the running metronome from the beat at <paramref name="time"/>. The clicks go on where they are:
    /// started again, one that is on its way to a MIDI piano would sound twice.
    /// </summary>
    internal async ValueTask MoveDownbeatAsync(TimeSpan time, CancellationToken cancellationToken = default)
    {
        MetronomeGrid grid = Grid ?? throw new InvalidOperationException("The metronome is not running.");
        int beatsPerMeasure = grid.TimeSignature.Numerator;
        // Up to a measure back, as the beat itself can still be ahead, where nothing clicks yet.
        int beats = (int)(grid.GetNearestBeatIndex(time) % beatsPerMeasure) - beatsPerMeasure;
        await audio.MoveMetronomeDownbeatAsync(beats, cancellationToken);
        SetGrid(grid with { Anchor = grid.GetBeatTime(beats) });
    }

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
            ? audio.SetMetronomeSoundAsync(TakeSound(volume, timbre), timbre, cancellationToken)
            : ValueTask.CompletedTask;
    }

    /// <summary>
    /// Silences a running click, or lets it be heard again on its next beat, when what <see cref="IsSilenced"/> says has
    /// changed. Every start ends with it, as the learner can turn the metronome off while the browser starts the click.
    /// </summary>
    internal ValueTask RefreshSoundAsync(CancellationToken cancellationToken = default) =>
        IsRunning && GetAudibleVolume() != soundingVolume
            ? SetSoundAsync(volume, timbre, cancellationToken)
            : ValueTask.CompletedTask;

    private double GetAudibleVolume() => IsSilenced() ? 0 : volume;

    // Remembers the chosen sound and returns the volume for the audio engine.
    private double TakeSound(double chosenVolume, MetronomeTimbre chosenTimbre)
    {
        volume = chosenVolume;
        timbre = chosenTimbre;
        soundingVolume = GetAudibleVolume();
        return soundingVolume;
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
