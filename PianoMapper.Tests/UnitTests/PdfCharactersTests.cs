using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class PdfCharactersTests
{
    [Fact]
    public void Read_PdfWithCharacters_GivesTheirPlacesInThePixelsOfThePage()
    {
        RecognizedPage page = new RecognizedPage(bars: 1).AddGoodBars(0);
        ProjectPage recognized = page.ReadPage();

        IReadOnlyList<PdfCharacter> characters = PdfCharacters.Read(page.CreatePdf(), 1, recognized.Width, recognized.Height);

        // Two clefs and six noteheads.
        Assert.Equal(8, characters.Count);
        PageBox printed = page.GetHeadBox(0, staff: 1, 0, position: 4);
        PdfCharacter head = characters[2];
        Assert.Equal(printed.CenterX, head.Box.CenterX, RecognizedPage.StaffSpace / 10.0);
        Assert.Equal(printed.CenterY, head.Box.CenterY, RecognizedPage.StaffSpace / 10.0);
        Assert.Equal(printed.Height, head.Box.Height, RecognizedPage.StaffSpace / 10.0);
        Assert.Equal(6, characters.Count(character => character.Key == head.Key));
    }

    [Fact]
    public void Read_Scan_HasNone() =>
        Assert.Empty(PdfCharacters.Read(File.ReadAllBytes(PrintedScore.GetFixturePath("Mozart_K331_1st-mov.pdf")), 1, 2480, 3508));

    [Theory]
    [InlineData(2, 900, 700)]
    [InlineData(1, 900, 900)]
    public void Read_OtherPageThanAudiverisRead_HasNone(int number, int width, int height)
    {
        byte[] pdf = new RecognizedPage(bars: 1).CreatePdf();

        Assert.Empty(PdfCharacters.Read(pdf, number, width, height));
    }
}
