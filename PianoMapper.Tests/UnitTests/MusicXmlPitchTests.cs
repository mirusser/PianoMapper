using System.Xml.Linq;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class MusicXmlPitchTests
{
    [Theory]
    [InlineData(0, "")]
    [InlineData(1, "F")]
    [InlineData(3, "FCG")]
    [InlineData(7, "FCGDAEB")]
    [InlineData(-1, "B")]
    [InlineData(-4, "BEAD")]
    public void GetKeyAlter_KeySignature_AltersItsSteps(int fifths, string altered)
    {
        foreach (string step in "CDEFGAB".Select(step => $"{step}"))
        {
            int expected = altered.Contains(step, StringComparison.Ordinal) ? Math.Sign(fifths) : 0;

            Assert.Equal(expected, MusicXmlPitch.GetKeyAlter(step, fifths));
        }
    }

    [Fact]
    public void Read_CreatedPitch_IsTheSame() =>
        Assert.Equal((33, -1), MusicXmlPitch.Read(new XElement("note", MusicXmlPitch.Create(XNamespace.None, 33, -1))));

    [Fact]
    public void Read_Rest_HasNone() => Assert.Null(MusicXmlPitch.Read(new XElement("note", new XElement("rest"))));
}
