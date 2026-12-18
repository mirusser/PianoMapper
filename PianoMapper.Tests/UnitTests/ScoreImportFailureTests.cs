using PianoMapper.Music;
using PianoMapper.Web.Importing;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScoreImportFailureTests
{
    private const string UnreadableMusicXml = "This file isn't readable MusicXML. Export it again as .musicxml or .mxl.";

    [Fact]
    public void Describe_MalformedXml_SaysTheFileIsNotReadableMusicXml()
    {
        Exception exception = ReadFailure(
            new MemoryStream("<score-partwise><part>"u8.ToArray()),
            "broken.musicxml");

        Assert.Equal(UnreadableMusicXml, ScoreImportFailure.Describe(exception));
    }

    [Fact]
    public void Describe_CompressedFileThatIsNotAnArchive_SaysTheFileIsNotReadableMusicXml()
    {
        Exception exception = ReadFailure(new MemoryStream("not a zip archive"u8.ToArray()), "broken.mxl");

        Assert.Equal(UnreadableMusicXml, ScoreImportFailure.Describe(exception));
    }

    [Fact]
    public void Describe_UnsupportedMusicXml_KeepsItsReadableReason()
    {
        var exception = new NotSupportedException("Unsupported MusicXML element <part>: at least one part is required.");

        Assert.Equal(
            "Could not load score: Unsupported MusicXML element <part>: at least one part is required.",
            ScoreImportFailure.Describe(exception));
    }

    private static Exception ReadFailure(Stream stream, string sourceName) =>
        Assert.ThrowsAny<Exception>(() => new MusicXmlScoreReader().Read(stream, sourceName));
}
