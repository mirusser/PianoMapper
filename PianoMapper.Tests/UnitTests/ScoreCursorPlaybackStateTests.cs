using System.Text.Json;
using PianoMapper.Music;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScoreCursorPlaybackStateTests
{
    private static readonly ScoreCursorPlaybackState state = new(10, 120, 4, [0, 4], 0, 20, -0.5, 0.5, 5, []);

    [Fact]
    public void Segments_ByDefault_AreEmpty() => Assert.Empty(state.Segments);

    // canvas.js reads this name (draw).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Serialize_FillsLengthBars_HasTheNameTheCanvasReads(bool fillsLengthBars)
    {
        ScoreCursorPlaybackState fillState = state with { FillsLengthBars = fillsLengthBars };

        using JsonDocument json = JsonDocument.Parse(JsonSerializer.Serialize(fillState, JsonSerializerOptions.Web));

        Assert.Equal(fillsLengthBars, json.RootElement.GetProperty("fillsLengthBars").GetBoolean());
    }

    // canvas.js reads these names (toWrittenBeats), with the options Blazor passes arguments to JavaScript with.
    [Fact]
    public void Serialize_Segments_HasTheNamesTheCanvasReads()
    {
        ScoreCursorPlaybackState withSegments = state with
        {
            Segments = [new ScorePerformanceSegment(0, 0), new ScorePerformanceSegment(16, 8)],
        };

        using JsonDocument json = JsonDocument.Parse(JsonSerializer.Serialize(withSegments, JsonSerializerOptions.Web));

        JsonElement segment = json.RootElement.GetProperty("segments")[1];
        Assert.Equal(16, segment.GetProperty("playedStartBeat").GetDouble());
        Assert.Equal(8, segment.GetProperty("writtenStartBeat").GetDouble());
    }
}
