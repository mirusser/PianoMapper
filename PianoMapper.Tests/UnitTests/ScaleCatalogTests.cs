using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScaleCatalogTests
{
    /// <summary>The ids are stored in the practice history next to the range names, so they are unique and never one of them.</summary>
    [Fact]
    public void Scales_EveryId_IsUniqueAndFindsItsScale()
    {
        Assert.Equal(36, ScaleCatalog.Scales.Select(scale => scale.Id).Distinct().Count());
        Assert.All(ScaleCatalog.Scales, scale =>
        {
            Assert.Same(scale, ScaleCatalog.Find(scale.Id));
            Assert.False(Enum.TryParse<SightReadingPresetId>(scale.Id, out _));
        });
    }

    [Fact]
    public void Find_UnknownId_IsNull()
    {
        Assert.Null(ScaleCatalog.Find(nameof(SightReadingPresetId.GMajor)));
    }

    [Theory]
    [InlineData(ScaleType.Major)]
    [InlineData(ScaleType.NaturalMinor)]
    [InlineData(ScaleType.HarmonicMinor)]
    public void GetNext_FromAnyKey_VisitsAllTwelveKeysOfItsTypeAndReturns(ScaleType type)
    {
        Scale first = ScaleCatalog.Scales.First(scale => scale.Type == type);
        var visited = new List<Scale> { first };
        for (Scale scale = ScaleCatalog.GetNext(first); scale != first; scale = ScaleCatalog.GetNext(scale))
        {
            visited.Add(scale);
        }

        Assert.Equal(ScaleCatalog.Scales.Where(scale => scale.Type == type), visited);
        Assert.Equal(0, first.KeyFifths);
    }
}
