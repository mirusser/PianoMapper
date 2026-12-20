using System.Xml.Linq;
using PianoMapper.Music;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class AudiverisGrandStaffRepairTests
{
    [Fact]
    public void TryJoin_GrandStaffWithAlignedSplitSystem_PreservesBothHands()
    {
        AudiverisReading reading = CreateReading();
        AudiverisReading joined = Assert.IsType<AudiverisReading>(AudiverisGrandStaffRepair.TryJoin(reading, Layout(aligned: true)));
        byte[] normalized = new AudiverisMusicXmlNormalizer().Normalize(joined.CompressedMusicXml);
        using var stream = new MemoryStream(normalized);
        Score score = new MusicXmlScoreReader().Read(stream, "joined.mxl");

        Assert.Equal(2, score.Measures.Count);
        Assert.Equal(["E4", "C3"], score.Measures[1].Notes.Select(note => note.Pitch.ToString()));
        Assert.Equal([Staff.Treble, Staff.Bass], score.Measures[1].Notes.Select(note => note.Staff));
        Assert.Equal([2], AudiverisReadingCheck.Find(normalized, string.Empty).SuspectMeasures);
    }

    [Fact]
    public void TryJoin_SeparateStavesWithoutAlignedBarlines_RejectsGrouping() =>
        Assert.Null(AudiverisGrandStaffRepair.TryJoin(CreateReading(), Layout(aligned: false)));

    [Fact]
    public void TryJoin_IndependentNotesInTheSupposedPlaceholder_RejectsGrouping()
    {
        AudiverisReading reading = CreateReading();
        var archive = MusicXmlArchive.Open(reading.CompressedMusicXml);
        archive.Score.Descendants("part").First().Descendants("rest").First().ReplaceWith(XElement.Parse("<pitch><step>G</step><octave>4</octave></pitch>"));

        Assert.Null(AudiverisGrandStaffRepair.TryJoin(reading with { CompressedMusicXml = archive.Save() }, Layout(aligned: true)));
    }

    private static ProjectSystemLayout[] Layout(bool aligned) =>
        [new(["3"], ["1"], 2, false), new(["1", "2"], ["2"], 2, aligned)];

    private static AudiverisReading CreateReading()
    {
        const string common = "<divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time>";
        const string treble = "<clef><sign>G</sign><line>2</line></clef>";
        const string bass = "<clef><sign>F</sign><line>4</line></clef>";
        const string rest = "<note><rest measure=\"yes\"/><duration>4</duration></note>";
        const string top = "<note><pitch><step>E</step><octave>4</octave></pitch><duration>4</duration><type>whole</type></note>";
        const string bottom = "<note><pitch><step>C</step><octave>3</octave></pitch><duration>4</duration><type>whole</type></note>";
        var archive = MusicXmlArchive.Open(RecognizedScore.Create(string.Empty));
        XElement root = archive.Score.Root!;
        root.Elements().Remove();
        root.Add(XElement.Parse("<part-list><score-part id=\"P1\"><part-name>Upper</part-name></score-part><score-part id=\"P2\"><part-name>Lower</part-name></score-part><score-part id=\"P3\"><part-name>Piano</part-name></score-part></part-list>"));
        root.Add(XElement.Parse($"<part id=\"P1\"><measure number=\"1\"><attributes>{common}{treble}</attributes>{rest}</measure><measure number=\"2\">{top}</measure></part>"));
        root.Add(XElement.Parse($"<part id=\"P2\"><measure number=\"1\"><attributes>{common}{bass}</attributes>{rest}</measure><measure number=\"2\">{bottom}</measure></part>"));
        root.Add(XElement.Parse($"<part id=\"P3\"><measure number=\"1\"><attributes>{common}<staves>2</staves>{treble}<clef number=\"2\"><sign>F</sign><line>4</line></clef></attributes>{top}<backup><duration>4</duration></backup>{bottom.Replace("</note>", "<staff>2</staff></note>")}</measure><measure number=\"2\">{rest}<backup><duration>4</duration></backup>{rest}</measure></part>"));
        return new AudiverisReading(archive.Save(), string.Empty);
    }
}
