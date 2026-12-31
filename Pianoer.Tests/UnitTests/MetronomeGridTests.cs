using Pianoer.Music;

namespace Pianoer.Tests.UnitTests;

public sealed class MetronomeGridTests
{
    [Theory]
    [InlineData(9.6, -1, 0.1)]
    [InlineData(10.0, 0, 0.0)]
    [InlineData(10.4, 1, -0.1)]
    public void GetNearestBeat_TimeAroundAnchor_ReturnsSignedDeviation(
        double timeSeconds,
        long expectedBeatIndex,
        double expectedDeviationSeconds)
    {
        var grid = new MetronomeGrid(
            TimeSpan.FromSeconds(10),
            new Tempo(120),
            new TimeSignature(4, new NoteValue(4)));

        long beatIndex = grid.GetNearestBeatIndex(TimeSpan.FromSeconds(timeSeconds));
        TimeSpan deviation = grid.GetDeviation(TimeSpan.FromSeconds(timeSeconds));

        Assert.Equal(expectedBeatIndex, beatIndex);
        Assert.Equal(expectedDeviationSeconds, deviation.TotalSeconds, 6);
    }

    /// <summary>In 6/8 the pulse is a dotted quarter, so a key near the second or third click belongs to a beat further away.</summary>
    [Theory]
    [InlineData(4, 4, 10.7, 10.5)]
    [InlineData(4, 4, 10.8, 11)]
    [InlineData(6, 8, 10.7, 10)]
    [InlineData(6, 8, 10.8, 11.5)]
    public void GetNearestPulseTime_Time_ReturnsTheFeltPulseClosestToIt(
        int numerator, int denominator, double timeSeconds, double expectedSeconds)
    {
        var grid = new MetronomeGrid(
            TimeSpan.FromSeconds(10), new Tempo(120), new TimeSignature(numerator, new NoteValue(denominator)));

        Assert.Equal(expectedSeconds, grid.GetNearestPulseTime(TimeSpan.FromSeconds(timeSeconds)).TotalSeconds, 6);
    }

    [Theory]
    [InlineData(6, 8, 3)]
    [InlineData(9, 8, 3)]
    [InlineData(12, 8, 3)]
    [InlineData(4, 4, 1)]
    [InlineData(3, 4, 1)]
    [InlineData(2, 4, 1)]
    [InlineData(3, 8, 1)]
    [InlineData(5, 8, 1)]
    [InlineData(6, 4, 1)]
    public void BeatsPerGroup_TimeSignature_GroupsOnlyCompoundEighthNoteMeters(
        int numerator,
        int denominator,
        int expectedBeatsPerGroup)
    {
        var grid = new MetronomeGrid(
            TimeSpan.Zero,
            new Tempo(120),
            new TimeSignature(numerator, new NoteValue(denominator)));

        Assert.Equal(expectedBeatsPerGroup, grid.BeatsPerGroup);
    }

    [Fact]
    public void BeatsPerGroup_DottedEighthBeat_IsNotTreatedAsCompoundMeter()
    {
        var grid = new MetronomeGrid(
            TimeSpan.Zero,
            new Tempo(120),
            new TimeSignature(6, new NoteValue(8, dots: 1)));

        Assert.Equal(1, grid.BeatsPerGroup);
    }

    [Fact]
    public void BeatDuration_SixEightAtNinetyBpm_UsesEighthNoteBeat()
    {
        var grid = new MetronomeGrid(
            TimeSpan.Zero,
            new Tempo(90),
            new TimeSignature(6, new NoteValue(8)));

        Assert.Equal(2.0 / 3.0, grid.BeatDuration.TotalSeconds, 6);
        Assert.Equal(1.5, grid.GetBeatsElapsed(TimeSpan.FromSeconds(1)), 6);
    }

    [Fact]
    public void GetNearestBeatIndex_OnsetAfterEighthNoteTriplet_AgreesWithScoreDerivedBeat()
    {
        // A quarter note (beat 0) followed by an eighth-note triplet (beat 1, occupying exactly
        // one beat across its three notes) lands the next note's onset back on integer beat 2 —
        // the tuplet ratio must not leave a fractional drift in the independently-computed
        // metronome grid used for playback/grading.
        var grid = new MetronomeGrid(TimeSpan.Zero, new Tempo(120), new TimeSignature(4, new NoteValue(4)));
        TimeSpan onsetAfterTriplet = MusicalTime.BeatsToDuration(2, new Tempo(120));

        long beatIndex = grid.GetNearestBeatIndex(onsetAfterTriplet);
        TimeSpan deviation = grid.GetDeviation(onsetAfterTriplet);

        Assert.Equal(2, beatIndex);
        Assert.Equal(TimeSpan.Zero, deviation);
    }
}
