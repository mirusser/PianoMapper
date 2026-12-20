using System.Xml.Linq;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class PitchCorrectionTests
{
    private const int C5 = 35;
    private const int F4 = 31;

    private static readonly ProjectStaff Staff = new("1", 1, [(0, 100)], [(0, 180)]);

    private readonly PitchCorrection correction = new();

    [Fact]
    public void Apply_OtherPitchIsPrinted_ReplacesItAndItsAccidental()
    {
        XElement note = CreateNote("E", 5, "<accidental>flat</accidental>", alter: -1);

        Apply(note, F4, alter: 1, accidental: "SHARP");

        Assert.Equal((F4, 1), MusicXmlPitch.Read(note));
        Assert.Equal("sharp", Assert.Single(note.Elements("accidental")).Value);
        // The reader goes by the order MusicXML prescribes.
        Assert.Equal(["pitch", "duration", "voice", "type", "accidental", "staff"], note.Elements().Select(element => element.Name.LocalName));
    }

    [Fact]
    public void Apply_PitchCannotBeTold_KeepsWhatWasRead()
    {
        XElement note = CreateNote("E", 5);

        Apply(note, key: null);

        Assert.Equal((C5 + 2, 0), MusicXmlPitch.Read(note));
    }

    // Under an 8va the notes sound an octave higher than they are printed, and Audiveris writes what sounds.
    [Theory]
    [InlineData(true, C5 + 7)]
    [InlineData(false, C5)]
    public void Apply_UnderAnOctaveShift_KeepsTheOctaveThatWasRead(bool hasOctaveShift, int expected)
    {
        XElement note = CreateNote("D", 6);

        Apply(note, C5, hasOctaveShift: hasOctaveShift);

        Assert.Equal((expected, 0), MusicXmlPitch.Read(note));
    }

    // The accidental is not printed again behind a barline.
    [Fact]
    public void Apply_NoteTiedToAnEarlierBar_KeepsItsAccidental()
    {
        XElement first = CreateNote("F", 4, "<tie type=\"start\"/>");
        XElement second = CreateNote("F", 4, "<tie type=\"stop\"/>");
        XElement third = CreateNote("F", 4);

        Apply(first, F4, alter: 1, accidental: "SHARP");
        Apply(second, F4);
        Apply(third, F4);

        Assert.Equal([(F4, 1), (F4, 1), (F4, 0)], new[] { first, second, third }.Select(note => MusicXmlPitch.Read(note)!.Value));
    }

    [Fact]
    public void Apply_TiedNoteWithItsOwnAccidental_GetsThatOne()
    {
        XElement first = CreateNote("F", 4, "<tie type=\"start\"/>");
        XElement second = CreateNote("F", 4, "<tie type=\"stop\"/>");

        Apply(first, F4, alter: 1, accidental: "SHARP");
        Apply(second, F4, alter: 0, accidental: "NATURAL");

        Assert.Equal((F4, 0), MusicXmlPitch.Read(second));
    }

    private static XElement CreateNote(string step, int octave, string content = "", int alter = 0) => XElement.Parse(
        $"<note><pitch><step>{step}</step>{(alter == 0 ? string.Empty : $"<alter>{alter}</alter>")}<octave>{octave}</octave></pitch>" +
        $"<duration>1</duration>{(content.Contains("tie", StringComparison.Ordinal) ? content : string.Empty)}<voice>1</voice><type>quarter</type>" +
        $"{(content.Contains("accidental", StringComparison.Ordinal) ? content : string.Empty)}<staff>1</staff></note>");

    private void Apply(XElement note, int? key, int alter = 0, string? accidental = null, bool hasOctaveShift = false)
    {
        var head = new ProjectSymbol("1", ProjectPage.HeadKind, PrintedSymbol.BlackNotehead, "1", 0, 0.8, default);
        var page = new ProjectPage(100, 100, 20, 20, [], [], Image: null);
        var bar = new PlacedBar(new XElement("measure", note), page, new ProjectBar(0, 100, [Staff], []), [new PlacedNote(note, Staff, head)]);
        correction.Apply(
            bar,
            _ => new PrintedNote(
                new PrintedSymbol(PrintedSymbol.BlackNotehead, default), Staff, 0, key, alter,
                accidental is null ? null : new PrintedSymbol(accidental, default), head),
            hasOctaveShift);
    }
}
