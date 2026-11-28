using System.IO.Compression;
using System.Xml.Linq;
using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

public sealed class AiScoreImportFixtureTests
{
    private static string Fixture(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", name);

    [Theory]
    [InlineData("clean.musicxml", 4)]
    [InlineData("dense.musicxml", 8)]
    [InlineData("synthetic-errors.musicxml", 4)]
    [InlineData("clean-audiveris.mxl", 4)]
    [InlineData("dense-audiveris.mxl", 8)]
    [InlineData("clean-blurred-audiveris.mxl", 4)]
    [InlineData("dense-blurred-audiveris.mxl", 8)]
    public void Read_EvaluationScore_IsUsableByTheApplication(string name, int measures)
    {
        var score = new MusicXmlScoreReader().Read(Fixture(name));

        Assert.Equal(measures, score.Measures.Count);
        Assert.Contains(score.Measures.SelectMany(measure => measure.Notes), note => note.Staff == Staff.Treble);
        Assert.Contains(score.Measures.SelectMany(measure => measure.Notes), note => note.Staff == Staff.Bass);
    }

    [Fact]
    public void EvaluationScores_BlurredAudiverisOutput_ContainsDocumentedRestAndChordErrors()
    {
        using var archive = ZipFile.OpenRead(Fixture("clean-blurred-audiveris.mxl"));
        using var stream = archive.GetEntry("score.xml")!.Open();
        var score = XDocument.Load(stream);
        var measures = score.Descendants("measure").ToArray();
        var first = measures[0].Elements("note").ToArray();
        var third = measures[2].Elements("note").ToArray();

        Assert.Equal("G", first[3].Element("pitch")?.Element("step")?.Value);
        Assert.Equal("half", first[3].Element("type")?.Value);
        Assert.Equal("B", third[6].Element("pitch")?.Element("step")?.Value);
        Assert.NotNull(third[6].Element("chord"));
        Assert.Equal("2", third[6].Element("staff")?.Value);
    }

    [Fact]
    public void EvaluationScores_BlurredDenseOutput_ContainsDocumentedRhythmError()
    {
        var reference = XDocument.Load(Fixture("dense.musicxml"));
        using var archive = ZipFile.OpenRead(Fixture("dense-blurred-audiveris.mxl"));
        using var stream = archive.GetEntry("score.xml")!.Open();
        var recognized = XDocument.Load(stream);
        var expected = reference.Descendants("measure").ElementAt(6).Elements("note").ElementAt(3);
        var actual = recognized.Descendants("measure").ElementAt(6).Elements("note").ElementAt(3);

        Assert.Equal("D", expected.Element("pitch")?.Element("step")?.Value);
        Assert.Equal("D", actual.Element("pitch")?.Element("step")?.Value);
        Assert.Equal("eighth", expected.Element("type")?.Value);
        Assert.Equal("quarter", actual.Element("type")?.Value);
    }

    [Fact]
    public void EvaluationScores_RealAudiverisOutput_ContainsDocumentedFingeringErrors()
    {
        var reference = XDocument.Load(Fixture("clean.musicxml"));
        using var archive = ZipFile.OpenRead(Fixture("clean-audiveris.mxl"));
        using var stream = archive.GetEntry("score.xml")!.Open();
        var recognized = XDocument.Load(stream);

        var expectedNotes = reference.Descendants("measure").First().Elements("note").ToArray();
        var actualNotes = recognized.Descendants("measure").First().Elements("note").ToArray();
        Assert.Equal(7, actualNotes.Length);
        Assert.Equal("3", expectedNotes[1].Element("notations")?.Element("technical")?.Element("fingering")?.Value);
        Assert.Equal("1", actualNotes[1].Element("notations")?.Element("technical")?.Element("fingering")?.Value);
        Assert.Equal("5", expectedNotes[5].Element("notations")?.Element("technical")?.Element("fingering")?.Value);
        Assert.Equal("2", actualNotes[5].Element("notations")?.Element("technical")?.Element("fingering")?.Value);
    }
}
