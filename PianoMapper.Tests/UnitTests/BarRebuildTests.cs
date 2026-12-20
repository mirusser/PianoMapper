using System.Xml.Linq;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

/// <summary>What the pages show is tested with <see cref="AudiverisPageRepair"/>; these are the cases it does not reach.</summary>
public sealed class BarRebuildTests
{
    private const int EighthTypeIndex = 3;
    private const int SixteenthTypeIndex = 4;

    // Its first note is the one MusicXML lets the others join.
    [Fact]
    public void Write_InventedNoteLedItsChord_TheNextOneTakesItsPlace()
    {
        RecognizedPage page = new RecognizedPage(bars: 1)
            .AddQuarters(0, staff: 1, 0).AddChord(0, staff: 1, 1, "quarter", 2, 4).AddDroppedChord(0, staff: 1, 2, "quarter", 4)
            .AddQuarters(0, staff: 2, 0, 1, 2);
        XDocument score = MusicXmlArchive.Open(page.CreateMusicXml()).Score;
        RecognizedBar recognized = RecognizedBar.ReadAll(score)[0];

        BarRebuildResult? result = Find(page.ReadPage(), recognized, invented: 2);
        Assert.NotNull(result);
        result.Write(score, recognized.Measure, recognized.Divisions);

        List<TimedChord> upper = [.. TimedChord.ReadAll(recognized.Measure).Where(chord => chord.Staff == 1)];
        Assert.Equal([0, 8, 16], upper.Select(chord => chord.Start));
        Assert.All(upper, chord => Assert.Equal((34, 0), MusicXmlPitch.Read(Assert.Single(chord.Notes))));
    }

    // Where one beam ends and the next begins at the same stem, the note is still an eighth.
    [Theory]
    [InlineData(-60, 0, EighthTypeIndex)]
    [InlineData(0, 0, SixteenthTypeIndex)]
    public void Find_ChordLeftOutUnderBeams_HasAsManyAsOnItsFullerSide(int firstLeft, int secondLeft, int expected)
    {
        RecognizedPage page = new RecognizedPage(bars: 1)
            .AddQuarters(0, staff: 1, 0).AddDroppedChord(0, staff: 1, 1, "quarter", 4).AddQuarters(0, staff: 1, 2)
            .AddQuarters(0, staff: 2, 0, 1, 2);
        ProjectPage read = page.ReadPage();
        double stem = page.GetHeadBox(0, staff: 1, 1, position: 4).Right;
        ProjectSymbol[] beams = [.. new[] { firstLeft, secondLeft }.Select((left, index) =>
            new ProjectSymbol($"beam{index}", "beam", "BEAM", "1", null, 0.8, new PageBox(stem + left, 100, 60, 10)))];
        ProjectBar bar = read.Bars[0] with
        {
            Chords = [.. read.Bars[0].Chords.Select(chord => chord.IsTimed ? chord : chord with { Beams = beams })],
        };

        BarRebuildResult? result = Find(
            read with { Bars = [bar] }, RecognizedBar.ReadAll(MusicXmlArchive.Open(page.CreateMusicXml()).Score)[0], invented: null);

        Assert.NotNull(result);
        Assert.Equal(expected, result.Chords.Where(chord => chord.Staff == 1).OrderBy(chord => chord.X).ElementAt(1).Written.TypeIndex);
    }

    /// <param name="invented">The line or space of the notes that are not printed.</param>
    private static BarRebuildResult? Find(ProjectPage page, RecognizedBar recognized, int? invented)
    {
        ProjectStaff staff = page.Bars[0].Staves[0];
        return BarRebuild.Find(
            PlacedBar.Create(recognized.Measure, page, page.Bars[0]),
            recognized,
            head => invented is not null && head.Staff == staff.Id && head.Pitch == (ProjectStaff.TopLinePosition / 2) - invented,
            head => new PrintedNote(new PrintedSymbol(head.Shape, head.Box), staff, 4, 34, 0, Accidental: null, head));
    }
}
