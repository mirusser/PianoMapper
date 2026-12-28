using PianoMapper.Music;
using PianoMapper.Web.Audio;
using PianoMapper.Web.Playback;
using PianoMapper.Web.Practice;

namespace PianoMapper.Tests.UnitTests;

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

    [Fact]
    public async Task StartAsync_BeatCount_ClicksOnlyThatManyBeats()
    {
        var audio = new FakeMetronomeAudio();
        var click = new ExerciseClick(new BrowserMetronome(audio));

        await click.StartAsync(
            CreateScore(new TimeSignature(3, new NoteValue(4)), new Tempo(90)),
            beatCount: 3);

        Assert.True(click.IsRunning);
        Assert.Equal(3, audio.BeatCount);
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

        internal int StopCount { get; private set; }

        internal double? SetVolume { get; private set; }

        public ValueTask StartMetronomeAlongAsync(
            TimeSpan lead,
            IReadOnlyList<MetronomeClickSection> sections,
            double volume,
            MetronomeTimbre timbre,
            CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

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
            BeatDuration = beatDuration;
            BeatsPerMeasure = beatsPerMeasure;
            BeatCount = beatCount;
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
