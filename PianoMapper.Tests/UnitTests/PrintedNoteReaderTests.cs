using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

/// <summary>Two bars in one line: the first from 100 to 500 pixels, with room for a clef and a key, the second to 800.</summary>
public sealed class PrintedNoteReaderTests
{
    private const int StaffSpace = 20;
    private const string Head = PrintedSymbol.BlackNotehead;

    private static readonly ProjectStaff Upper = CreateStaff(1, 200);
    private static readonly ProjectStaff Lower = CreateStaff(2, 440);

    private readonly List<PrintedSymbol> symbols = [];

    public PrintedNoteReaderTests()
    {
        Print("G_CLEF", Upper, 110, 4, width: 50, height: 130);
        Print("F_CLEF", Lower, 110, 4, width: 50, height: 70);
    }

    [Fact]
    public void Read_NoteheadsOnBothStaves_HaveThePitchesOfTheirClefs()
    {
        Print(Head, Upper, 300, 0);
        Print(Head, Upper, 600, 10);
        Print(Head, Lower, 300, 0);
        Print(Head, Lower, 600, -3);

        Assert.Equal(["E4 G2", "A5 D2"], Read());
    }

    [Fact]
    public void Read_SmallClefWithinTheLine_CountsFromThere()
    {
        Print(Head, Lower, 300, 4);
        Print("G_CLEF_SMALL", Lower, 400, 4, width: 40, height: 100);
        Print(Head, Lower, 470, 4);
        Print(Head, Lower, 600, 4);

        Assert.Equal(["D3 B4", "B4"], Read());
    }

    [Fact]
    public void Read_AccidentalBeforeANote_HoldsOnItsLineUntilTheBarEnds()
    {
        Print("SHARP", Upper, 260, 2, width: 18, height: 55);
        Print(Head, Upper, 300, 2);
        Print(Head, Upper, 340, 9);
        Print(Head, Upper, 380, 2);
        Print(Head, Upper, 600, 2);

        Assert.Equal(["G#4 G5 G#4", "G4"], Read());
    }

    // The bowl of a flat, not its middle, is on the line of its note.
    [Fact]
    public void Read_Flat_IsForTheLineOfItsBowl()
    {
        Print("FLAT", Upper, 260, 4, width: 18, height: 50, centerOffset: -15);
        Print(Head, Upper, 300, 4);

        Assert.Equal(["Bb4", ""], Read());
    }

    [Fact]
    public void Read_KeySignatureOfTheReading_AltersItsNotes()
    {
        Print(Head, Upper, 300, 1);
        Print(Head, Upper, 340, 4);
        Print("NATURAL", Upper, 560, 1, width: 14, height: 55);
        Print(Head, Upper, 600, 1);

        Assert.Equal(["F#4 B4", "F4"], Read(fifths: 1));
    }

    // Every staff prints the same signature, so what both show is more certain than what was read.
    [Fact]
    public void Read_BothStavesPrintAnotherKeySignature_UsesThatOne()
    {
        PrintSharps(Upper, 8, 5);
        PrintSharps(Lower, 6, 3);
        Print(Head, Upper, 300, 1);
        Print(Head, Upper, 340, 5);
        Print(Head, Lower, 380, 3);
        Print(Head, Upper, 600, 5);

        Assert.Equal(["F#4 C#5 C#3", "C#5"], Read(fifths: 1));
    }

    [Fact]
    public void Read_StavesPrintDifferentSignatures_UsesTheOneOfTheReading()
    {
        PrintSharps(Upper, 8, 5);
        PrintSharps(Lower, 6);
        Print(Head, Upper, 300, 5);
        Print(Head, Lower, 380, 3);

        Assert.Equal(["C5 C3", ""], Read(fifths: 1));
    }

    // Either could change the pitch, so it must not be corrected.
    [Theory]
    [InlineData(260, 2, 18, 55, "? ?", "G4")]
    [InlineData(230, 4, 40, 100, "? ?", "?")]
    public void Read_UnnamedSymbolThatCouldBeAnAccidentalOrClef_LeavesThePitchOpen(
        int x, int position, int width, int height, string first, string second)
    {
        Print(shape: null, Upper, x, position, width, height);
        Print(Head, Upper, 300, 2);
        Print(Head, Upper, 380, 2);
        Print(Head, Upper, 600, 2);

        Assert.Equal([first, second], Read());
    }

    [Fact]
    public void Read_NoteheadAudiverisRead_IsKnownToBeRead()
    {
        Print(Head, Upper, 300, 2);
        Print(Head, Upper, 340, 2);
        var head = new ProjectSymbol("7", ProjectPage.HeadKind, Head, Upper.Id, Pitch: 2, Grade: 0.8, symbols[^2].Box);

        PrintedNote[] notes = ReadNotes(0, head)[0];

        Assert.Equal([head, null], notes.Select(note => note.Head));
    }

    private static ProjectStaff CreateStaff(int number, int top) =>
        new($"{number}", number, [(100, top)], [(100, top + (4 * StaffSpace))]);

    private void PrintSharps(ProjectStaff staff, params int[] positions)
    {
        foreach (var (index, position) in positions.Index())
        {
            Print("SHARP", staff, 170 + (index * 20), position, width: 18, height: 55);
        }
    }

    private void Print(
        string? shape, ProjectStaff staff, int x, int position, int width = 26, int height = 20, int centerOffset = 0) =>
        symbols.Add(new PrintedSymbol(shape, new PageBox(
            x, staff.GetBottom(x) - (position * StaffSpace / 2.0) - (height / 2.0) + centerOffset, width, height)));

    private PrintedNote[][] ReadNotes(int fifths, params ProjectSymbol[] heads)
    {
        ProjectChord[] chords = [.. heads.Select(head => new ProjectChord(head.Id, head.Staff!, [head], [], 0, 0, IsTimed: true, HasStemUp: null))];
        ProjectBar[] bars = [new(100, 500, [Upper, Lower], chords), new(500, 800, [Upper, Lower], [])];
        return new PrintedNoteReader(new ProjectPage(900, 700, StaffSpace, StaffSpace, bars, heads, Image: null), symbols).Read((_, _) => fifths);
    }

    /// <returns>The pitches of each bar from left to right, such as "G#4", or "?" for one that cannot be told.</returns>
    private IEnumerable<string> Read(int fifths = 0) => ReadNotes(fifths).Select(bar => string.Join(' ', bar.Select(note => note.Key is { } key
        ? $"{MusicXmlPitch.GetStep(key)}{(note.Alter switch { 1 => "#", -1 => "b", _ => string.Empty })}{key / MusicXmlPitch.KeysPerOctave}"
        : "?")));
}
