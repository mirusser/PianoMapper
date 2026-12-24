using System.Net;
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

    /// <summary>Each browser words a failed request its own way; none of them is for the learner.</summary>
    [Theory]
    [InlineData("TypeError: Failed to fetch")]
    [InlineData("TypeError: NetworkError when attempting to fetch resource.")]
    public void Describe_ServerUnreachable_SaysSoAndWhatStillWorks(string browserMessage)
    {
        Assert.Equal(
            "Could not reach the server, so images and PDFs can't be imported right now. Check your connection and try " +
            "again. MusicXML files still work.",
            ScoreImportFailure.Describe(new HttpRequestException(browserMessage)));
    }

    [Fact]
    public void Describe_ServerAnsweredWithAnError_KeepsItsReason()
    {
        var exception = new HttpRequestException("The upload took too long.", null, HttpStatusCode.RequestTimeout);

        Assert.Equal("Could not load score: The upload took too long.", ScoreImportFailure.Describe(exception));
    }

    private static Exception ReadFailure(Stream stream, string sourceName) =>
        Assert.ThrowsAny<Exception>(() => new MusicXmlScoreReader().Read(stream, sourceName));
}
