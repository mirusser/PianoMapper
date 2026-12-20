using System.Xml.Linq;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

/// <summary>The bars below are in 2/4 with two divisions of a quarter.</summary>
public sealed class RecognizedBarTests
{
    private const string Upper = "<note><rest/><duration>1</duration><staff>1</staff></note>";
    private const string LowerBar = "<note><rest/><duration>4</duration><staff>2</staff></note>";
    private const string Back = "<backup><duration>4</duration></backup>";
    private const string Wait = "<forward><duration>1</duration></forward>";

    [Theory]
    [InlineData(Upper + Upper + Upper + Upper, "")]
    [InlineData(Upper + Wait + Upper + Upper, "1-2")]
    [InlineData(Wait + Upper + Wait + Upper, "0-1 2-3")]
    [InlineData(Upper + Upper + Wait + Wait, "2-4")]
    public void FindSilentGaps_StaffWithoutNotesOrRests_IsSilentThere(string upper, string expected)
    {
        RecognizedBar bar = CreateBar(upper + Back + LowerBar);

        Assert.Equal(expected, string.Join(' ', bar.FindSilentGaps(staves: 2).Select(gap => $"{gap.Start}-{gap.End}")));
        Assert.All(bar.FindSilentGaps(staves: 2), gap => Assert.Equal(1, gap.Staff));
    }

    // Unless the page was looked at, a staff without anything may just not be printed there.
    [Fact]
    public void FindSilentGaps_EmptyStaff_IsSilentOnlyWhenItIsKnownToBeThere()
    {
        RecognizedBar bar = CreateBar(LowerBar);

        Assert.Empty(bar.FindSilentGaps(staves: null));
        Assert.Equal([new SilentGap(1, 0, 4)], bar.FindSilentGaps(staves: 2));
    }

    [Fact]
    public void FindSilentGaps_Pickup_HasNone() => Assert.Empty(CreateBar(Upper, "implicit=\"yes\"").FindSilentGaps(staves: 2));

    private static RecognizedBar CreateBar(string notes, string attributes = "") => Assert.Single(RecognizedBar.ReadAll(XDocument.Parse(
        $"<part><measure {attributes}><attributes><divisions>2</divisions><time><beats>2</beats><beat-type>4</beat-type></time></attributes>{notes}</measure></part>")));
}
