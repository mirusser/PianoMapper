using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PianoMapper.Music;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class MusicXmlArchiveTests
{
    [Fact]
    public void BuildReviewXml_RestsChordsAndGraceNotes_IndexesAllDirectEventsWithoutChangingArchive()
    {
        var archive = MusicXmlArchive.Open(CreateArchive("score.xml", """
            <score-partwise>
              <part id="P1"><measure number="12"><note><rest/></note><backup><duration>2</duration></backup>
                <note><grace/><pitch><step>C</step></pitch></note><note><chord/><pitch><step>E</step></pitch></note>
              </measure><measure number="17"><note><rest/></note></measure></part>
            </score-partwise>
            """));

        XDocument review = XDocument.Parse(archive.BuildReviewXml());

        var measures = review.Descendants("measure").ToArray();
        Assert.Equal(["0", "1"], measures.Select(measure => measure.Attribute("review-index")?.Value));
        Assert.Equal(["0", "1", "2"], measures[0].Elements("note").Select(note => note.Attribute("review-index")?.Value));
        Assert.Equal("0", measures[1].Element("note")?.Attribute("review-index")?.Value);
        Assert.Null(measures[0].Element("backup")?.Attribute("review-index"));
        Assert.DoesNotContain("review-index", archive.Score.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Open_RealNormalizedArchive_ExtractsAndRepackagesWithoutChangingOriginal()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", "clean-audiveris.mxl");
        byte[] original = File.ReadAllBytes(path);
        byte[] before = (byte[])original.Clone();

        var archive = MusicXmlArchive.Open(original);
        byte[] repackaged = archive.Save();
        using var originalStream = new MemoryStream(original);
        using var resultStream = new MemoryStream(repackaged);
        var reader = new MusicXmlScoreReader();

        Assert.Equal(before, original);
        Assert.Contains("<score-partwise", archive.XmlText, StringComparison.Ordinal);
        Assert.Equal(reader.Read(originalStream, "original.mxl").Measures.Count,
            reader.Read(resultStream, "result.mxl").Measures.Count);
    }

    [Theory]
    [InlineData("../score.xml")]
    [InlineData("/score.xml")]
    [InlineData("nested\\score.xml")]
    public void Open_UnsafeEntryName_RejectsArchive(string scorePath)
    {
        byte[] archive = CreateArchive(scorePath, "<score-partwise />");

        Assert.Throws<InvalidDataException>(() => MusicXmlArchive.Open(archive));
    }

    [Fact]
    public void Open_ExternalEntity_RejectsArchive()
    {
        byte[] archive = CreateArchive("score.xml", """
            <!DOCTYPE score-partwise [<!ENTITY secret SYSTEM "file:///etc/passwd">]>
            <score-partwise>&secret;</score-partwise>
            """);

        Assert.Throws<InvalidDataException>(() => MusicXmlArchive.Open(archive));
    }

    [Fact]
    public void Open_DuplicateEntryNames_RejectsArchive()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(archive, "META-INF/container.xml", "<container><rootfile full-path=\"score.xml\" /></container>");
            Add(archive, "score.xml", "<score-partwise />");
            Add(archive, "score.xml", "<score-partwise />");
        }

        Assert.Throws<InvalidDataException>(() => MusicXmlArchive.Open(stream.ToArray()));
    }

    [Fact]
    public void Open_CompressedEntryExpandsBeyondLimit_RejectsArchive()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(archive, "META-INF/container.xml", "<container><rootfile full-path=\"score.xml\" /></container>");
            Add(archive, "score.xml", "<score-partwise />");
            using var output = archive.CreateEntry("other.bin", CompressionLevel.Optimal).Open();
            output.Write(new byte[10 * 1024 * 1024 + 1]);
        }

        Assert.True(stream.Length < 10 * 1024 * 1024);
        Assert.Throws<InvalidDataException>(() => MusicXmlArchive.Open(stream.ToArray()));
    }

    [Fact]
    public void Open_TooManyEntries_RejectsArchive()
    {
        byte[] archive = Build(zip =>
        {
            Add(zip, "META-INF/container.xml", "<container><rootfile full-path=\"score.xml\" /></container>");
            Add(zip, "score.xml", "<score-partwise />");
            for (int index = 0; index < MusicXmlArchive.MaximumEntries - 1; index++)
            {
                Add(zip, $"extra/{index}.txt", "x");
            }
        });

        AssertRejected(archive, "too many entries");
    }

    [Fact]
    public void Open_MissingContainer_RejectsArchive() =>
        AssertRejected(Build(zip => Add(zip, "score.xml", "<score-partwise />")), "no valid container");

    [Fact]
    public void Open_SeveralRootFiles_RejectsArchive() => AssertRejected(Build(zip =>
    {
        Add(zip, "META-INF/container.xml",
            "<container><rootfiles><rootfile full-path=\"a.xml\" /><rootfile full-path=\"b.xml\" /></rootfiles></container>");
        Add(zip, "a.xml", "<score-partwise />");
        Add(zip, "b.xml", "<score-partwise />");
    }), "no valid score");

    [Fact]
    public void Open_ScoreLargerThanTheLimit_RejectsArchive() =>
        AssertRejected(CreateArchive("score.xml", $"<score-partwise>{new string(' ', MusicXmlArchive.MaximumArchiveBytes)}</score-partwise>"),
            "invalid entry");

    [Fact]
    public void OpenAndSave_ScoreOfManyDensePages_KeepsEveryMeasure()
    {
        // Six dense pages already take more than 1 MiB. These are about 5 MiB.
        const int measureCount = 5000;
        string measure = "<measure>" + string.Concat(Enumerable.Repeat(
            "<note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration><voice>1</voice><type>16th</type></note>", 9)) +
            "</measure>";
        string xml = $"<score-partwise><part id=\"P1\">{string.Concat(Enumerable.Repeat(measure, measureCount))}</part></score-partwise>";
        Assert.InRange(xml.Length, 4 * 1024 * 1024, MusicXmlArchive.MaximumArchiveBytes);

        byte[] saved = MusicXmlArchive.Open(CreateArchive("score.xml", xml)).Save();

        Assert.Equal(measureCount, MusicXmlArchive.Open(saved).Score.Descendants("measure").Count());
    }

    [Fact]
    public void Open_TimewiseScore_RejectsArchive() =>
        AssertRejected(CreateArchive("score.xml", "<score-timewise />"), "unsupported");

    [Fact]
    public void Open_EntriesTogetherExpandBeyondLimit_RejectsArchive()
    {
        // Each entry alone fits; only the running total crosses the limit.
        byte[] archive = Build(zip =>
        {
            Add(zip, "META-INF/container.xml", "<container><rootfile full-path=\"score.xml\" /></container>");
            Add(zip, "score.xml", "<score-partwise />");
            foreach (string name in new[] { "a.bin", "b.bin" })
            {
                using var output = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
                output.Write(new byte[(MusicXmlArchive.MaximumArchiveBytes / 2) + 1]);
            }
        });

        AssertRejected(archive, "expanded size limit");
    }

    private static void AssertRejected(byte[] archive, string reason)
    {
        var exception = Assert.Throws<InvalidDataException>(() => MusicXmlArchive.Open(archive));
        Assert.Contains(reason, exception.Message, StringComparison.Ordinal);
    }

    private static byte[] Build(Action<ZipArchive> fill)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            fill(archive);
        }

        return stream.ToArray();
    }

    private static byte[] CreateArchive(string scorePath, string xml)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(archive, "META-INF/container.xml", $"<container><rootfiles><rootfile full-path=\"{scorePath}\" /></rootfiles></container>");
            Add(archive, scorePath, xml);
        }

        return stream.ToArray();
    }

    private static void Add(ZipArchive archive, string name, string content)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open(), Encoding.UTF8);
        writer.Write(content);
    }
}
