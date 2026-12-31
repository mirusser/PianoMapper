using Pianoer.Music;
using Pianoer.Web.Audio;
using Pianoer.Web.Playback;
using Pianoer.Web.Practice;

namespace Pianoer.Tests.UnitTests;

public sealed class ExerciseClickTests
{
    [Fact]
    public async Task StartAsync_Score_ClicksAtTheScoresMeterAndTempo()
    {
        var audio = new FakeMetronomeAudio();
        var metronome = new BrowserMetronome(audio);
        var click = new ExerciseClick(metronome);
        Score score = CreateScore(new TimeSignature(6, new NoteValue(8)), new Tempo(120));

        await click.StartAsync(score);

        Assert.True(click.IsRunning);
        Assert.Equal(score.TimeSignature, metronome.Grid?.TimeSignature);
        Assert.Equal(score.Tempo, metronome.Grid?.Tempo);
        Assert.Equal(6, audio.BeatsPerMeasure);
        Assert.Equal(TimeSpan.FromMilliseconds(500), audio.BeatDuration);
    }

    [Fact]
    public async Task StartAsync_Score_ReturnsWhenTheFirstBeatSounds()
    {
        var metronome = new BrowserMetronome(new FakeMetronomeAudio());
        var click = new ExerciseClick(metronome);

        TimeSpan firstBeat = await click.StartAsync(CreateScore(new TimeSignature(4, new NoteValue(4)), new Tempo(90)));

        Assert.Equal(TimeSpan.FromSeconds(10.05), firstBeat);
        Assert.Equal(firstBeat, metronome.Grid?.Anchor);
    }

    [Fact]
    public async Task StartAsync_ExplicitAnchor_ClicksFromThatAnchor()
    {
        var audio = new FakeMetronomeAudio();
        var metronome = new BrowserMetronome(audio);
        var click = new ExerciseClick(metronome);
        var anchor = TimeSpan.FromSeconds(42.5);

        await click.StartAsync(CreateScore(new TimeSignature(4, new NoteValue(4)), new Tempo(90)), anchor);

        Assert.True(click.IsRunning);
        Assert.Equal(anchor, metronome.Grid?.Anchor);
    }

    /// <summary>Its first click is at 10.05 s. A click on its way to a MIDI piano cannot be taken back, so it is not started again.</summary>
    [Fact]
    public async Task StartAsync_AnchorOnABeatOfTheLearnersMetronome_CountsItFromThereWithoutRestartingIt()
    {
        var audio = new FakeMetronomeAudio();
        var metronome = new BrowserMetronome(audio);
        var click = new ExerciseClick(metronome);
        Score score = CreateScore(new TimeSignature(4, new NoteValue(4)), new Tempo(60));
        await metronome.StartAsync(score.TimeSignature, score.Tempo, options: new MetronomeOptions { Volume = 0.3 });
        TimeSpan firstBeat = TimeSpan.FromSeconds(16.05);

        await click.StartAsync(score, firstBeat);

        Assert.True(click.IsRunning);
        Assert.Equal((1, 0), (audio.StartCount, audio.StopCount));
        // The seventh click is beat 1 now. The measure it is counted from starts before it, as the click can still be ahead.
        Assert.Equal(-2, audio.MovedDownbeat);
        Assert.Equal(TimeSpan.FromSeconds(8.05), metronome.Grid?.Anchor);
        Assert.Equal(0, metronome.Grid?.GetNearestBeatIndex(firstBeat) % 4);
        await click.StopAsync();
        Assert.Equal(1, audio.StopCount);
    }

    [Theory]
    [InlineData(90, 1)]
    [InlineData(60, 0)]
    public async Task StartAsync_MetronomeAtAnotherTempoOrSilent_StartsTheClickOnTheKey(int metronomeTempo, double volume)
    {
        var audio = new FakeMetronomeAudio();
        var metronome = new BrowserMetronome(audio);
        var click = new ExerciseClick(metronome);
        Score score = CreateScore(new TimeSignature(4, new NoteValue(4)), new Tempo(60));
        await metronome.StartAsync(
            score.TimeSignature, new Tempo(metronomeTempo), options: new MetronomeOptions { Volume = volume });

        Assert.Null(click.GetHeardBeats(score));
        await click.StartAsync(score, TimeSpan.FromSeconds(16.05));

        Assert.Equal((2, (int?)null), (audio.StartCount, audio.MovedDownbeat));
        Assert.Equal(TimeSpan.FromSeconds(16.05), metronome.Grid?.Anchor);
    }

    /// <summary>Alone, the count-in is as long as the run waits: in 3/4 with a pickup of one beat 1-2-3-1-2.</summary>
    [Theory]
    [InlineData("3/4 3/4", ExerciseMetronome.CountInOnly, 3, 1)]
    [InlineData("3/4=1 3/4", ExerciseMetronome.CountInOnly, 5, 1)]
    [InlineData("3/4=1 3/4", ExerciseMetronome.Off, 5, 0)]
    public async Task StartScoreRunAsync_NoClickInTheRun_ClicksOrCountsOnlyTheCountIn(
        string measures, ExerciseMetronome choice, int expectedClicks, double expectedVolume)
    {
        var audio = new FakeMetronomeAudio();
        var metronome = new BrowserMetronome(audio);
        var click = new ExerciseClick(metronome);

        TimeSpan countInStart = await click.StartScoreRunAsync(ScoresInMeters.Create(measures), choice);

        Assert.Equal(TimeSpan.FromSeconds(10.05), countInStart);
        Assert.True(click.IsRunning);
        Assert.Equal(expectedClicks, audio.BeatCount);
        Assert.Equal(expectedVolume, audio.Volume);
        Assert.Equal(expectedVolume > 0, metronome.IsSounding);
        Assert.Null(audio.RunSections);
    }

    [Fact]
    public async Task StartScoreRunAsync_On_ClicksTheCountInAndEveryMeasureInItsMeter()
    {
        var audio = new FakeMetronomeAudio();
        var metronome = new BrowserMetronome(audio);
        var click = new ExerciseClick(metronome);

        TimeSpan countInStart = await click.StartScoreRunAsync(ScoresInMeters.Create("3/4=1 3/4 4/4"), ExerciseMetronome.On);

        Assert.True(click.IsRunning);
        Assert.Equal([0, 9], audio.RunSections!.Select(clicks => clicks.Section.Start.TotalSeconds));
        // Two beats are left of the count-in's second measure when the pickup comes, and the piece goes on from there.
        Assert.Equal(new TimeSignature(3, new NoteValue(4)), metronome.GetGridAt(countInStart + TimeSpan.FromSeconds(8))?.TimeSignature);
        Assert.Equal(countInStart, metronome.GetGridAt(countInStart + TimeSpan.FromSeconds(8))?.Anchor);
        Assert.Equal(countInStart + TimeSpan.FromSeconds(9), metronome.GetGridAt(countInStart + TimeSpan.FromSeconds(9))?.Anchor);
        await click.StopAsync();
        Assert.False(metronome.IsRunning);
    }

    [Fact]
    public async Task IsRunning_ManualMetronomeStartedOverTheClick_IsFalse()
    {
        var metronome = new BrowserMetronome(new FakeMetronomeAudio());
        var click = new ExerciseClick(metronome);
        var anchor = TimeSpan.FromSeconds(42.5);
        await click.StartAsync(CreateScore(new TimeSignature(4, new NoteValue(4)), new Tempo(90)), anchor);
        await metronome.StartAsync(new TimeSignature(4, new NoteValue(4)), new Tempo(90), anchor);

        Assert.False(click.IsRunning);
    }

    [Fact]
    public async Task StopAsync_ClickItStarted_StopsTheMetronome()
    {
        var audio = new FakeMetronomeAudio();
        var metronome = new BrowserMetronome(audio);
        var click = new ExerciseClick(metronome);
        await click.StartAsync(CreateScore(new TimeSignature(4, new NoteValue(4)), new Tempo(60)));

        await click.StopAsync();

        Assert.False(click.IsRunning);
        Assert.False(metronome.IsRunning);
        Assert.Equal(1, audio.StopCount);
    }

    [Fact]
    public async Task StopAsync_NothingStartedByTheExercise_LeavesAManualMetronomeRunning()
    {
        var audio = new FakeMetronomeAudio();
        var metronome = new BrowserMetronome(audio);
        var click = new ExerciseClick(metronome);
        await metronome.StartAsync(new TimeSignature(4, new NoteValue(4)), new Tempo(100));

        await click.StopAsync();

        Assert.True(metronome.IsRunning);
        Assert.Equal(0, audio.StopCount);
    }

    [Fact]
    public async Task StopAsync_MetronomeRestartedManuallyAfterTheClick_LeavesTheNewMetronomeRunning()
    {
        var audio = new FakeMetronomeAudio();
        var metronome = new BrowserMetronome(audio);
        var click = new ExerciseClick(metronome);
        await click.StartAsync(CreateScore(new TimeSignature(4, new NoteValue(4)), new Tempo(60)));
        await metronome.StopAsync();
        await metronome.StartAsync(new TimeSignature(3, new NoteValue(4)), new Tempo(100));

        await click.StopAsync();

        Assert.False(click.IsRunning);
        Assert.True(metronome.IsRunning);
    }

    [Fact]
    public async Task StopAsync_CalledTwice_StopsTheMetronomeOnlyOnce()
    {
        var audio = new FakeMetronomeAudio();
        var click = new ExerciseClick(new BrowserMetronome(audio));
        await click.StartAsync(CreateScore(new TimeSignature(4, new NoteValue(4)), new Tempo(60)));

        await click.StopAsync();
        await click.StopAsync();

        Assert.Equal(1, audio.StopCount);
    }

    /// <summary>
    /// The beats that click along with a score, counted from its first note, as "start, beat 1, seconds per beat, meter,
    /// accented beats".
    /// </summary>
    [Theory]
    [InlineData("4/4 4/4", "0 0 1 4/4 [0]")]
    [InlineData("6/8 6/8", "0 0 0.5 6/8 [0,3]")]
    // A pickup is the end of a measure: beat 1 comes on the first barline.
    [InlineData("4/4=1 4/4", "0 -3 1 4/4 [0]")]
    [InlineData("4/4=0.5 4/4", "0 -3.5 1 4/4 [0]")]
    [InlineData("4/4 3/4 6/8 4/4", "0 0 1 4/4 [0]", "4 4 1 3/4 [0]", "7 7 0.5 6/8 [0,3]", "10 10 1 4/4 [0]")]
    // A repeat back to a pickup, which completes the measure before it.
    [InlineData("4/4=1 4/4 4/4=3 4/4=1 4/4", "0 -3 1 4/4 [0]")]
    public void CreateScoreClick_Measures_PutsBeatOneOnEveryBarline(string measures, params string[] expected)
    {
        ScoreClick click = new ExerciseClick(new BrowserMetronome(new FakeMetronomeAudio()))
            .CreateScoreClick(ScoresInMeters.Create(measures));

        Assert.Equal(expected, click.Sections.Select(clicks => FormattableString.Invariant(
            $"{clicks.Section.Start.TotalSeconds} {clicks.Section.Grid.Anchor.TotalSeconds} {clicks.Section.Grid.BeatDuration.TotalSeconds} {clicks.Section.Grid.TimeSignature.Numerator}/{clicks.Section.Grid.TimeSignature.BeatNoteValue.Denominator} [{string.Join(',', clicks.GroupStartBeatIndices)}]")));
    }

    [Fact]
    public async Task FollowScoreAsync_ClickStartedWithTheScore_CountsItsMeasuresFromItsAnchorAndStopsWithTheRun()
    {
        var audio = new FakeMetronomeAudio();
        var metronome = new BrowserMetronome(audio);
        var click = new ExerciseClick(metronome);
        var anchor = TimeSpan.FromSeconds(42.5);

        await click.FollowScoreAsync(ScoresInMeters.Create("4/4 3/4"), anchor);

        Assert.True(click.IsRunning);
        Assert.Equal(anchor, metronome.GetGridAt(anchor)?.Anchor);
        MetronomeGrid? later = metronome.GetGridAt(anchor + TimeSpan.FromSeconds(5));
        Assert.Equal(new TimeSignature(3, new NoteValue(4)), later?.TimeSignature);
        Assert.Equal(anchor + TimeSpan.FromSeconds(4), later?.Anchor);
        // The audio engine started it with the score; starting it again would restart it late.
        Assert.Null(audio.BeatDuration);
        await click.StopAsync();
        Assert.False(click.IsRunning);
        Assert.Equal(1, audio.StopCount);
    }

    /// <summary>Its click starts together with the score, which can take a while to load its piano sounds.</summary>
    [Fact]
    public async Task FollowScoreAsync_MetronomeTurnedOffSinceTheClickWasCreated_SilencesIt()
    {
        bool isSilenced = false;
        var audio = new FakeMetronomeAudio();
        var click = new ExerciseClick(new BrowserMetronome(audio) { IsSilenced = () => isSilenced });
        Score score = ScoresInMeters.Create("4/4");
        Assert.Equal(1, click.CreateScoreClick(score).Volume);

        isSilenced = true;
        await click.FollowScoreAsync(score, TimeSpan.FromSeconds(42.5));

        Assert.Equal(0, audio.SetVolume);
        Assert.Equal(0, click.CreateScoreClick(score).Volume);
        Assert.True(click.IsRunning);
    }

    private static Score CreateScore(TimeSignature timeSignature, Tempo tempo) =>
        new("test", timeSignature, tempo, 0, []);

    private sealed class FakeMetronomeAudio : IBrowserMetronomeAudio
    {
        internal TimeSpan? BeatDuration { get; private set; }

        internal int? BeatsPerMeasure { get; private set; }

        internal int? BeatCount { get; private set; }

        internal double? Volume { get; private set; }

        internal IReadOnlyList<MetronomeClickSection>? RunSections { get; private set; }

        internal int StartCount { get; private set; }

        internal int StopCount { get; private set; }

        internal double? SetVolume { get; private set; }

        internal int? MovedDownbeat { get; private set; }

        public ValueTask MoveMetronomeDownbeatAsync(int beats, CancellationToken cancellationToken = default)
        {
            MovedDownbeat = beats;
            return ValueTask.CompletedTask;
        }

        public ValueTask StartMetronomeAlongAsync(
            TimeSpan lead,
            IReadOnlyList<MetronomeClickSection> sections,
            double volume,
            MetronomeTimbre timbre,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

        public ValueTask<TimeSpan> StartMetronomeRunAsync(
            TimeSpan lead,
            IReadOnlyList<MetronomeClickSection> sections,
            double volume,
            MetronomeTimbre timbre,
            CancellationToken cancellationToken = default)
        {
            RunSections = sections;
            Volume = volume;
            return ValueTask.FromResult(TimeSpan.FromSeconds(10) + lead);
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
            TimeSpan anchor = TimeSpan.FromSeconds(10) + lead;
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
            BeatDuration = beatDuration;
            BeatsPerMeasure = beatsPerMeasure;
            BeatCount = beatCount;
            Volume = volume;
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
            SetVolume = volume;
            return ValueTask.CompletedTask;
        }
    }
}
