using System.Xml.Linq;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class KeySignaturesTests
{
    private const string Note = "<note/>";

    [Fact]
    public void GetFifths_KeyChanges_AreInForceFromTheirPlaceOn()
    {
        KeySignatures keys = Read(
            Note,
            CreateKey(3) + Note,
            Note + CreateKey(-2),
            Note,
            CreateKey(1, "number=\"2\"") + Note);

        Assert.Equal([0, 3, 3, -2, -2], Enumerable.Range(0, 5).Select(measure => keys.GetFifths(measure, 1)));
        Assert.Equal([0, 3, 3, -2, 1], Enumerable.Range(0, 5).Select(measure => keys.GetFifths(measure, 2)));
    }

    private static string CreateKey(int fifths, string attributes = "") =>
        $"<attributes><key {attributes}><fifths>{fifths}</fifths></key></attributes>";

    private static KeySignatures Read(params string[] measures) =>
        new(measures.Select(measure => XElement.Parse($"<measure>{measure}</measure>")));
}
