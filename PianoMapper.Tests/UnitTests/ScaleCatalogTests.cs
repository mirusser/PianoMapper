using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScaleCatalogTests
{
    /// <summary>The ids are stored in the practice history next to the range names, so they are unique and never one of them.</summary>
    [Fact]
    public void Scales_EveryId_IsUniqueAndFindsItsScale()
    {
        Assert.Equal(48, ScaleCatalog.Scales.Select(scale => scale.Id).Distinct().Count());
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
    [InlineData(ScaleType.MelodicMinor)]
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

    /// <summary>Major to minor and back gives the relative key; between the two minors the tonic stays.</summary>
    [Theory]
    [InlineData("C major", ScaleType.NaturalMinor, "A natural minor")]
    [InlineData("D major", ScaleType.NaturalMinor, "B natural minor")]
    [InlineData("B♭ major", ScaleType.HarmonicMinor, "G harmonic minor")]
    [InlineData("A natural minor", ScaleType.Major, "C major")]
    [InlineData("C♯ harmonic minor", ScaleType.Major, "E major")]
    [InlineData("F♯ natural minor", ScaleType.HarmonicMinor, "F♯ harmonic minor")]
    [InlineData("G♯ harmonic minor", ScaleType.NaturalMinor, "G♯ natural minor")]
    [InlineData("G major", ScaleType.MelodicMinor, "E melodic minor")]
    [InlineData("C melodic minor", ScaleType.HarmonicMinor, "C harmonic minor")]
    [InlineData("E♭ major", ScaleType.Major, "E♭ major")]
    public void GetSameKeySignature_OtherType_KeepsTheKeySignature(string from, ScaleType type, string expected)
    {
        Assert.Equal(expected, ScaleCatalog.GetSameKeySignature(GetScale(from), type).Name);
    }

    /// <summary>
    /// The catalog writes six sharps for F♯ major and six flats for E♭ minor, as ABRSM does, so neither has a relative
    /// under the same signature: each gets the other, which sounds the same.
    /// </summary>
    [Theory]
    [InlineData("F♯ major", ScaleType.NaturalMinor, "E♭ natural minor")]
    [InlineData("F♯ major", ScaleType.HarmonicMinor, "E♭ harmonic minor")]
    [InlineData("F♯ major", ScaleType.MelodicMinor, "E♭ melodic minor")]
    [InlineData("E♭ natural minor", ScaleType.Major, "F♯ major")]
    [InlineData("E♭ harmonic minor", ScaleType.Major, "F♯ major")]
    public void GetSameKeySignature_SixAccidentals_TakesTheEnharmonicSpelling(string from, ScaleType type, string expected)
    {
        Assert.Equal(expected, ScaleCatalog.GetSameKeySignature(GetScale(from), type).Name);
    }

    /// <summary>The key buttons list each type in catalog order, so a switch of type keeps the key's place among them.</summary>
    [Theory]
    [InlineData(ScaleType.Major, ScaleType.NaturalMinor)]
    [InlineData(ScaleType.NaturalMinor, ScaleType.HarmonicMinor)]
    [InlineData(ScaleType.HarmonicMinor, ScaleType.MelodicMinor)]
    [InlineData(ScaleType.MelodicMinor, ScaleType.Major)]
    public void GetSameKeySignature_EveryKey_KeepsItsPlaceInItsTypesOrder(ScaleType from, ScaleType to)
    {
        Scale[] fromScales = ScaleCatalog.Scales.Where(scale => scale.Type == from).ToArray();
        Scale[] toScales = ScaleCatalog.Scales.Where(scale => scale.Type == to).ToArray();

        Assert.Equal(toScales, fromScales.Select(scale => ScaleCatalog.GetSameKeySignature(scale, to)));
    }

    private static Scale GetScale(string name) => ScaleCatalog.Scales.Single(scale => scale.Name == name);
}
