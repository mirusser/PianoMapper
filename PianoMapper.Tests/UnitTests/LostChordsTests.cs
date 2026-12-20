using System.Xml.Linq;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

/// <summary>A bar in 3/4 with two divisions of a quarter. In the upper staff, a missed note stands at the second beat.</summary>
public sealed class LostChordsTests
{
    private const int StaffSpace = 20;
    private const int SecondBeat = 120;

    private const string Bass =
        """
        <backup><duration>6</duration></backup>
        <note default-x="10"><rest/><duration>2</duration><voice>5</voice><staff>2</staff></note>
        <note default-x="60"><rest/><duration>2</duration><voice>5</voice><staff>2</staff></note>
        <note default-x="110"><rest/><duration>2</duration><voice>5</voice><staff>2</staff></note>
        """;

    private static readonly ProjectStaff Upper = new("1", 1, [(0, 100)], [(0, 180)]);
    private static readonly ProjectStaff Lower = new("2", 2, [(0, 300)], [(0, 380)]);

    [Theory]
    [InlineData(1, "eighth", 0)]
    [InlineData(2, "quarter", 0)]
    [InlineData(3, "quarter", 1)]
    public void TryRestore_StaffIsSilentThere_LastsAsLongAsTheSilence(int silence, string type, int dots)
    {
        XElement measure = CreateMeasure(
            Note(10, 2, voice: 3) + Forward(silence) + (silence < 4 ? Note(110, 4 - silence, voice: 3) : string.Empty) +
            Bass + "<barline location=\"right\"/>");

        Assert.True(Restore(measure, PrintedSymbol.BlackNotehead));

        XElement note = measure.Elements("note").Single(element => element.Element("type") is not null);
        Assert.Equal(
            (type, dots, $"{silence}", "3"),
            (note.Element("type")!.Value, note.Elements("dot").Count(), note.Element("duration")!.Value, note.Element("voice")!.Value));
        Assert.Equal((2, 2 + silence), TimedChord.ReadAll(measure).Where(chord => chord.Notes[0] == note).Select(chord => (chord.Start, chord.End)).Single());
        Assert.Empty(ReadBar(measure).FindSilentGaps(staves: 2));
        Assert.Equal("barline", measure.Elements().Last().Name.LocalName);
    }

    [Theory]
    [InlineData(PrintedSymbol.BlackNotehead, 4)]
    [InlineData(PrintedSymbol.VoidNotehead, 2)]
    [InlineData(PrintedSymbol.WholeNotehead, 4)]
    public void TryRestore_NoteheadCannotLastThatLong_LeavesTheBar(string head, int silence)
    {
        XElement measure = CreateMeasure(Note(10, 2) + Forward(silence) + (silence < 4 ? Note(110, 4 - silence) : string.Empty) + Bass);
        var before = new XElement(measure);

        Assert.False(Restore(measure, head));
        Assert.True(XNode.DeepEquals(before, measure));
    }

    [Fact]
    public void TryRestore_StaffIsNotSilentThere_LeavesTheBar()
    {
        XElement measure = CreateMeasure(Note(10, 2) + Note(85, 2) + Forward(2) + Bass);

        Assert.False(Restore(measure, PrintedSymbol.BlackNotehead));
    }

    // A rest without a place stands between two silences, and either could be the missed note's.
    [Fact]
    public void TryRestore_TwoSilencesItCouldFill_LeavesTheBar()
    {
        XElement measure = CreateMeasure(
            Note(10, 1) + Forward(1) + Note(0, 1).Replace("default-x=\"0\"", string.Empty, StringComparison.Ordinal) + Forward(1) + Note(110, 2) +
            Bass.Replace("default-x=\"60\"", string.Empty, StringComparison.Ordinal));

        Assert.False(Restore(measure, PrintedSymbol.BlackNotehead));
    }

    [Fact]
    public void TryRestore_PitchCannotBeTold_LeavesTheBar()
    {
        XElement measure = CreateMeasure(Note(10, 2) + Forward(2) + Note(110, 2) + Bass);

        Assert.False(Restore(measure, PrintedSymbol.BlackNotehead, key: null));
    }

    private static string Note(int x, int duration, int voice = 1) =>
        $"<note default-x=\"{x}\"><rest/><duration>{duration}</duration><voice>{voice}</voice><staff>1</staff></note>";

    private static string Forward(int duration) => $"<forward><duration>{duration}</duration></forward>";

    private static XElement CreateMeasure(string content) => XDocument.Parse(
        $"<part><measure><attributes><divisions>2</divisions><time><beats>3</beats><beat-type>4</beat-type></time></attributes>{content}</measure></part>")
        .Root!.Element("measure")!;

    private static bool Restore(XElement measure, string head, int? key = 33)
    {
        var page = new ProjectPage(400, 500, StaffSpace, StaffSpace, [], [], Image: null);
        var bar = new PlacedBar(measure, page, new ProjectBar(0, 400, [Upper, Lower], []), []);
        var symbol = new PrintedSymbol(head, new PageBox(SecondBeat, 130, 26, 20));
        return LostChords.TryRestore(bar, [new PrintedNote(symbol, Upper, 3, key, 0, Accidental: null, Head: null)], () => ReadBar(measure));
    }

    private static RecognizedBar ReadBar(XElement measure) => RecognizedBar.ReadAll(measure.Document!)[0];
}
