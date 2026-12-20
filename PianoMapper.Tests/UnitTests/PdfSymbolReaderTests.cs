using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class PdfSymbolReaderTests
{
    private const int StaffSpace = 20;

    private static readonly PdfCharacterKey Head = new("Music", "a", 20, 10, 1.2, 0.5, 0);
    private static readonly PdfCharacterKey Clef = new("Music", "b", 20, 70, 0.4, 0.4, 0);
    private static readonly PdfCharacterKey Other = new("Music", "c", 20, 25, 0.5, 0.5, 0);

    private readonly List<PdfCharacter> characters = [];
    private readonly List<ProjectSymbol> recognized = [];

    [Fact]
    public void Read_CharacterMostlyRecognizedAsOneSymbol_IsThatSymbolEverywhere()
    {
        Print(Head, 100, "NOTEHEAD_BLACK");
        Print(Head, 200, "NOTEHEAD_BLACK");
        Print(Head, 300, "NOTEHEAD_VOID");
        Print(Head, 400, recognizedAs: null);

        Assert.Equal(Enumerable.Repeat("NOTEHEAD_BLACK", 4), Read());
    }

    [Fact]
    public void Read_CharacterSeldomRecognized_HasNoName()
    {
        Print(Head, 100, "NOTEHEAD_BLACK");
        Print(Other, 200, "SHARP");
        Print(Other, 300, recognizedAs: null);
        Print(Other, 400, recognizedAs: null);

        Assert.Equal(["NOTEHEAD_BLACK", null, null, null], Read());
    }

    // Audiveris can miss most clefs, and nothing else is as large.
    [Fact]
    public void Read_ClefSeldomRecognized_IsStillAClef()
    {
        Print(Clef, 100, "G_CLEF");
        Print(Clef, 200, recognizedAs: null);
        Print(Clef, 300, recognizedAs: null);

        Assert.Equal(["G_CLEF", "G_CLEF", "G_CLEF"], Read());
    }

    [Fact]
    public void Read_SameOutlineAtAnotherSize_IsTheSameSymbol()
    {
        Print(Clef, 100, "G_CLEF");
        Print(Clef with { Value = "d", Size = 16, Height = 56 }, 200, recognizedAs: null);
        Print(Clef with { Value = "e", Proportion = 0.5 }, 300, recognizedAs: null);

        Assert.Equal(["G_CLEF", "G_CLEF", null], Read());
    }

    // Some programs draw part of the symbols as shapes. What is missing among the characters then says nothing.
    [Fact]
    public void Read_NoteheadsAreNotPrintedAsCharacters_GivesNothing()
    {
        Print(Head, 100, "NOTEHEAD_BLACK");
        Recognize(200, "NOTEHEAD_BLACK", grade: 0.8);

        Assert.Empty(Read());
    }

    // Audiveris is unsure of most noteheads it invents.
    [Fact]
    public void Read_UnsureNoteheadIsNoCharacter_DoesNotMatter()
    {
        Print(Head, 100, "NOTEHEAD_BLACK");
        Recognize(200, "NOTEHEAD_BLACK", grade: 0.2);

        Assert.Equal(["NOTEHEAD_BLACK"], Read());
    }

    private void Print(PdfCharacterKey key, int x, string? recognizedAs)
    {
        characters.Add(new PdfCharacter(key, new PageBox(x, 100, 24, 20)));
        if (recognizedAs is not null)
        {
            // Audiveris draws its boxes a little wider.
            Recognize(x - 2, recognizedAs, grade: 0.8);
        }
    }

    private void Recognize(int x, string shape, double grade) => recognized.Add(new ProjectSymbol(
        $"{recognized.Count}", shape.StartsWith("NOTEHEAD", StringComparison.Ordinal) ? ProjectPage.HeadKind : "other", shape,
        Staff: "1", Pitch: null, grade, new PageBox(x, 98, 27, 23)));

    private IEnumerable<string?> Read() => PdfSymbolReader
        .Read(characters, new ProjectPage(1000, 1000, StaffSpace, StaffSpace, [], recognized, Image: null))
        .Select(symbol => symbol.Shape);
}
