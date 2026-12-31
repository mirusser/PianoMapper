using Pianoer.Music;
using Pianoer.Web.Audio;
using Pianoer.Web.Playback;

namespace Pianoer.Tests.UnitTests;

public sealed class BrowserMetronomeTests
{
    [Fact]
    public async Task StartAsync_Timing_AnchorsGridAndStartsAudio()
    {
        var audio = new FakeMetronomeAudio(TimeSpan.FromSeconds(10));
        var metronome = new BrowserMetronome(audio);
        var timeSignature = new TimeSignature(6, new NoteValue(8));
        var tempo = new Tempo(90);

        await metronome.StartAsync(timeSignature, tempo);

        Assert.True(metronome.IsRunning);
        Assert.Equal(TimeSpan.FromSeconds(10.05), metronome.Grid?.Anchor);
        Assert.Equal(timeSignature, metronome.Grid?.TimeSignature);
        Assert.Equal(tempo, metronome.Grid?.Tempo);
        Assert.Equal(TimeSpan.FromSeconds(10.05), audio.Anchor);
        Assert.Equal(TimeSpan.FromSeconds(2.0 / 3.0), audio.BeatDuration);
        Assert.Equal(6, audio.BeatsPerMeasure);
        Assert.Equal(3, audio.BeatsPerGroup);
        Assert.Equal([0, 3], audio.GroupStartBeatIndices);
        Assert.Equal(1, audio.Volume.GetValueOrDefault(), 6);
        Assert.Equal(MetronomeTimbre.Sine, audio.Timbre);
    }

    [Fact]
    public async Task StartAsync_SimpleMeter_AccentsEveryBeatGroupOfOne()
    {
        var audio = new FakeMetronomeAudio(TimeSpan.FromSeconds(10));
        var metronome = new BrowserMetronome(audio);

        await metronome.StartAsync(new TimeSignature(4, new NoteValue(4)), new Tempo(120));

        Assert.Equal(4, audio.BeatsPerMeasure);
        Assert.Equal(1, audio.BeatsPerGroup);
        Assert.Equal([0], audio.GroupStartBeatIndices);
    }

    [Fact]
    public async Task StartAsync_ExplicitAnchor_UsesItVerbatimWithoutTheSchedulingLead()
    {
        var audio = new FakeMetronomeAudio(TimeSpan.FromSeconds(10));
        var metronome = new BrowserMetronome(audio);
        var timeSignature = new TimeSignature(4, new NoteValue(4));
        var tempo = new Tempo(60);
        var anchor = TimeSpan.FromSeconds(10.05);

        await metronome.StartAsync(timeSignature, tempo, anchor);

        Assert.True(metronome.IsRunning);
        Assert.Equal(anchor, metronome.Grid?.Anchor);
        Assert.Equal(anchor, audio.Anchor);
        Assert.Equal(TimeSpan.FromSeconds(1), audio.BeatDuration);
        Assert.Equal(4, audio.BeatsPerMeasure);
        Assert.Equal(1, audio.BeatsPerGroup);
    }

    [Fact]
    public async Task StartAsync_CustomManualOptions_PassesResolvedGroupingAndSoundOptionsToAudio()
    {
        var audio = new FakeMetronomeAudio(TimeSpan.FromSeconds(10));
        var metronome = new BrowserMetronome(audio);
        var options = new MetronomeOptions
        {
            GroupLengths = [2, 3],
            Volume = 0.6,
            Timbre = MetronomeTimbre.Triangle,
        };

        await metronome.StartAsync(
            new TimeSignature(5, new NoteValue(8)),
            new Tempo(120),
            options: options);

        Assert.Equal([0, 2], audio.GroupStartBeatIndices);
        Assert.Equal(0.6, audio.Volume.GetValueOrDefault(), 6);
        Assert.Equal(MetronomeTimbre.Triangle, audio.Timbre);
    }

    [Fact]
    public async Task StartAsync_SectionsOfARun_ClicksThemInTheChosenSoundWithTheGroupingInItsMeterOnly()
    {
        var audio = new FakeMetronomeAudio(TimeSpan.FromSeconds(10));
        var metronome = new BrowserMetronome(audio);
        MetronomeSection[] sections = CreateRunSections();

        await metronome.StartAsync(
            sections,
            new MetronomeOptions { GroupLengths = [2, 3], Volume = 0.6, Timbre = MetronomeTimbre.Triangle });

        Assert.True(metronome.IsRunning);
        Assert.Equal(TimeSpan.FromMilliseconds(50), audio.Lead);
        Assert.Equal(sections, audio.Sections?.Select(section => section.Section));
        Assert.Equal([[0, 2], [0, 3]], audio.Sections?.Select(section => section.GroupStartBeatIndices));
        Assert.Equal(0.6, audio.Volume.GetValueOrDefault(), 6);
        Assert.Equal(MetronomeTimbre.Triangle, audio.Timbre);
    }

    /// <summary>A key is compared with the beats that click when it is pressed.</summary>
    [Fact]
    public async Task GetGridAt_SectionsOfARun_ReturnsTheGridInEffect()
    {
        var metronome = new BrowserMetronome(new FakeMetronomeAudio(TimeSpan.FromSeconds(10)));
        MetronomeSection[] sections = CreateRunSections();
        await metronome.StartAsync(sections, new MetronomeOptions());

        Assert.Same(sections[0].Grid, metronome.GetGridAt(TimeSpan.FromSeconds(7)));
        Assert.Same(sections[0].Grid, metronome.GetGridAt(TimeSpan.FromSeconds(12.9)));
        Assert.Same(sections[1].Grid, metronome.GetGridAt(TimeSpan.FromSeconds(13)));

        await metronome.StopAsync();

        Assert.Null(metronome.GetGridAt(TimeSpan.FromSeconds(13)));
    }

    private static MetronomeSection[] CreateRunSections()
    {
        TimeSpan start = TimeSpan.FromSeconds(8);
        TimeSpan change = TimeSpan.FromSeconds(13);
        return
        [
            new MetronomeSection(start, new MetronomeGrid(start, new Tempo(120), new TimeSignature(5, new NoteValue(8)))),
            new MetronomeSection(change, new MetronomeGrid(change, new Tempo(120), new TimeSignature(6, new NoteValue(8)))),
        ];
    }

    [Fact]
    public async Task SetSoundAsync_RunningMetronome_UpdatesSoundWithoutRestartingTheGrid()
    {
        var audio = new FakeMetronomeAudio(TimeSpan.FromSeconds(10));
        var metronome = new BrowserMetronome(audio);
        await metronome.StartAsync(new TimeSignature(4, new NoteValue(4)), new Tempo(120));
        var grid = metronome.Grid;

        await metronome.SetSoundAsync(0.3, MetronomeTimbre.Triangle);

        Assert.Same(grid, metronome.Grid);
        Assert.Equal(1, audio.StartCount);
        Assert.Equal(1, audio.SetSoundCount);
        Assert.Equal(0.3, audio.Volume.GetValueOrDefault(), 6);
        Assert.Equal(MetronomeTimbre.Triangle, audio.Timbre);
    }

    /// <summary>No click may sound while the metronome is off, whatever starts it: only its beats are needed then.</summary>
    [Fact]
    public async Task StartAsync_Silenced_KeepsTheGridButStartsAudioWithoutSound()
    {
        var timeSignature = new TimeSignature(4, new NoteValue(4));
        var tempo = new Tempo(120);
        MetronomeOptions options = new() { Volume = 0.6 };
        Func<BrowserMetronome, ValueTask>[] starts =
        [
            metronome => metronome.StartAsync(timeSignature, tempo, options: options),
            metronome => metronome.StartAsync(timeSignature, tempo, TimeSpan.FromSeconds(12), options: options),
            metronome => metronome.StartAsync(CreateRunSections(), options),
        ];

        foreach (Func<BrowserMetronome, ValueTask> start in starts)
        {
            var audio = new FakeMetronomeAudio(TimeSpan.FromSeconds(10));
            var metronome = new BrowserMetronome(audio) { IsSilenced = () => true };

            await start(metronome);

            Assert.Equal(0, audio.Volume);
            Assert.True(metronome.IsRunning);
            Assert.False(metronome.IsSounding);
        }
    }

    [Fact]
    public async Task RefreshSoundAsync_SilencedAndHeardAgain_KeepsTheGridAndTheChosenSound()
    {
        bool isSilenced = false;
        var audio = new FakeMetronomeAudio(TimeSpan.FromSeconds(10));
        var metronome = new BrowserMetronome(audio) { IsSilenced = () => isSilenced };
        await metronome.StartAsync(
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            options: new MetronomeOptions { Volume = 0.6, Timbre = MetronomeTimbre.Triangle });
        MetronomeGrid? grid = metronome.Grid;
        Assert.True(metronome.IsSounding);

        isSilenced = true;
        await metronome.RefreshSoundAsync();

        Assert.Equal(0, audio.Volume);
        Assert.False(metronome.IsSounding);

        isSilenced = false;
        await metronome.RefreshSoundAsync();

        Assert.Equal(0.6, audio.Volume);
        Assert.Equal(MetronomeTimbre.Triangle, audio.Timbre);
        Assert.Same(grid, metronome.Grid);
        Assert.Equal(1, audio.StartCount);
    }

    [Fact]
    public async Task RefreshSoundAsync_StoppedOrUnchanged_LeavesTheAudioAlone()
    {
        bool isSilenced = false;
        var audio = new FakeMetronomeAudio(TimeSpan.FromSeconds(10));
        var metronome = new BrowserMetronome(audio) { IsSilenced = () => isSilenced };
        await metronome.StartAsync(new TimeSignature(4, new NoteValue(4)), new Tempo(120));

        await metronome.RefreshSoundAsync();
        await metronome.StopAsync();
        isSilenced = true;
        await metronome.RefreshSoundAsync();

        Assert.Equal(0, audio.SetSoundCount);
    }

    /// <summary>Starting takes a while in the browser, long enough to turn the metronome off in the meantime.</summary>
    [Fact]
    public async Task StartAsync_SilencedWhileTheAudioStarts_EndsUpSilent()
    {
        bool isSilenced = false;
        var audio = new FakeMetronomeAudio(TimeSpan.FromSeconds(10)) { Starting = () => isSilenced = true };
        var metronome = new BrowserMetronome(audio) { IsSilenced = () => isSilenced };

        await metronome.StartAsync(new TimeSignature(4, new NoteValue(4)), new Tempo(120));

        Assert.Equal(0, audio.Volume);
    }

    [Fact]
    public async Task SetSoundAsync_Silenced_StaysSilentAndSoundsAsChosenLater()
    {
        bool isSilenced = true;
        var audio = new FakeMetronomeAudio(TimeSpan.FromSeconds(10));
        var metronome = new BrowserMetronome(audio) { IsSilenced = () => isSilenced };
        await metronome.StartAsync(new TimeSignature(4, new NoteValue(4)), new Tempo(120));

        await metronome.SetSoundAsync(0.3, MetronomeTimbre.Triangle);
        Assert.Equal(0, audio.Volume);

        isSilenced = false;
        await metronome.RefreshSoundAsync();
        Assert.Equal(0.3, audio.Volume);
        Assert.Equal(MetronomeTimbre.Triangle, audio.Timbre);
    }

    [Fact]
    public async Task StopAndStartAsync_RunningMetronome_ClearsAndReanchorsGrid()
    {
        var audio = new FakeMetronomeAudio(TimeSpan.FromSeconds(10));
        var metronome = new BrowserMetronome(audio);
        var timeSignature = new TimeSignature(4, new NoteValue(4));
        var tempo = new Tempo(120);
        await metronome.StartAsync(timeSignature, tempo);

        await metronome.StopAsync();

        Assert.False(metronome.IsRunning);
        Assert.Null(metronome.Grid);
        Assert.Equal(1, audio.StopCount);

        audio.CurrentTime = TimeSpan.FromSeconds(20);
        await metronome.StartAsync(timeSignature, tempo);

        Assert.Equal(TimeSpan.FromSeconds(20.05), metronome.Grid?.Anchor);
        Assert.Equal(2, audio.StartCount);
    }

    private sealed class FakeMetronomeAudio(TimeSpan currentTime) : IBrowserMetronomeAudio
    {
        internal TimeSpan CurrentTime { get; set; } = currentTime;

        internal TimeSpan? Anchor { get; private set; }

        internal TimeSpan? BeatDuration { get; private set; }

        internal int? BeatsPerMeasure { get; private set; }

        internal int? BeatsPerGroup { get; private set; }

        internal IReadOnlyList<int>? GroupStartBeatIndices { get; private set; }

        internal double? Volume { get; private set; }

        internal MetronomeTimbre? Timbre { get; private set; }

        internal TimeSpan? Lead { get; private set; }

        internal IReadOnlyList<MetronomeClickSection>? Sections { get; private set; }

        internal int StartCount { get; private set; }

        internal int StopCount { get; private set; }

        internal int SetSoundCount { get; private set; }

        /// <summary>What happens on the page while the audio engine starts the click.</summary>
        internal Action? Starting { get; init; }

        public ValueTask MoveMetronomeDownbeatAsync(int beats, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;

        public ValueTask StartMetronomeAlongAsync(
            TimeSpan lead,
            IReadOnlyList<MetronomeClickSection> sections,
            double volume,
            MetronomeTimbre timbre,
            CancellationToken cancellationToken = default)
        {
            Lead = lead;
            Sections = sections;
            Volume = volume;
            Timbre = timbre;
            return ValueTask.CompletedTask;
        }

        public ValueTask<TimeSpan> StartMetronomeRunAsync(
            TimeSpan lead,
            IReadOnlyList<MetronomeClickSection> sections,
            double volume,
            MetronomeTimbre timbre,
            CancellationToken cancellationToken = default)
        {
            Lead = lead;
            Sections = sections;
            Volume = volume;
            Timbre = timbre;
            return ValueTask.FromResult(CurrentTime + lead);
        }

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
            TimeSpan anchor = CurrentTime + lead;
            await StartMetronomeAsync(
                anchor, beatDuration, beatsPerMeasure, groupStartBeatIndices, volume, timbre, beatCount, cancellationToken);
            return anchor;
        }

        public ValueTask StartMetronomeAsync(
            TimeSpan anchor,
            TimeSpan beatDuration,
            int beatsPerMeasure,
            IReadOnlyList<int> groupStartBeatIndices,
            double volume,
            MetronomeTimbre timbre,
            int? beatCount = null,
            CancellationToken cancellationToken = default)
        {
            StartCount++;
            Anchor = anchor;
            BeatDuration = beatDuration;
            BeatsPerMeasure = beatsPerMeasure;
            GroupStartBeatIndices = groupStartBeatIndices;
            BeatsPerGroup = groupStartBeatIndices.Count == 2
                ? groupStartBeatIndices[1]
                : 1;
            Volume = volume;
            Timbre = timbre;
            Starting?.Invoke();
            return ValueTask.CompletedTask;
        }

        public ValueTask StopMetronomeAsync(CancellationToken cancellationToken = default)
        {
            StopCount++;
            return ValueTask.CompletedTask;
        }

        public ValueTask SetMetronomeSoundAsync(
            double volume,
            MetronomeTimbre timbre,
            CancellationToken cancellationToken = default)
        {
            SetSoundCount++;
            Volume = volume;
            Timbre = timbre;
            return ValueTask.CompletedTask;
        }
    }
}
