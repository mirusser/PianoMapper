using PianoMapper.Server.Omr;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace PianoMapper.Tests.UnitTests;

public sealed class PageInkTests
{
    [Fact]
    public void FindLostHeads_InkThatNothingExplains_IsFoundWhereItStands()
    {
        RecognizedPage page = new RecognizedPage(bars: 1).AddGoodBars(0).AddMissedNote(0, staff: 1, 1.5, position: 10);
        PageBox printed = page.GetHeadBox(0, staff: 1, 1.5, position: 10);

        PrintedSymbol found = Assert.Single(PageInk.Read(page.ReadPage())!.FindLostHeads());

        Assert.Equal(PrintedSymbol.BlackNotehead, found.Shape);
        Assert.Equal(printed.CenterX, found.Box.CenterX, 2.0);
        Assert.Equal(printed.CenterY, found.Box.CenterY, 2.0);
    }

    [Fact]
    public void FindLostHeads_EverythingWasRecognized_FindsNone() =>
        Assert.Empty(PageInk.Read(new RecognizedPage(bars: 2).AddGoodBars(0, 1).ReadPage())!.FindLostHeads());

    // Fingerings and dots are smaller, pieces of beams longer.
    [Theory]
    [InlineData(12, 12)]
    [InlineData(60, 22)]
    public void FindLostHeads_InkOfAnotherSize_IsNoNotehead(int width, int height)
    {
        ProjectPage page = new RecognizedPage(bars: 1).AddGoodBars(0).ReadPage();
        using Image<L8> picture = Image.Load<L8>(page.Image);
        for (int y = 300; y < 300 + height; y++)
        {
            for (int x = 460; x < 460 + width; x++)
            {
                picture[x, y] = new L8(0);
            }
        }

        Assert.Empty(PageInk.Read(page with { Image = Save(picture) })!.FindLostHeads());
    }

    [Fact]
    public void IsPieceOfBeam_InkFillsTheNotehead_IsTrue()
    {
        ProjectPage page = new RecognizedPage(bars: 1).AddQuarters(0, staff: 1, 0).AddInventedNote(0, staff: 1, 1, position: 12).ReadPage();
        PageInk ink = PageInk.Read(page)!;

        Assert.Equal([false, true], page.Bars[0].Chords.Select(chord => ink.IsPieceOfBeam(chord.Symbols[0])));
    }

    [Fact]
    public void IsPieceOfBeam_OnlyTheNoteBoxIsFilled_IsFalse()
    {
        ProjectPage page = new RecognizedPage(bars: 1).AddGoodBars(0).ReadPage();
        ProjectSymbol head = page.Bars[0].Chords[0].Symbols[0];
        using Image<L8> picture = Image.Load<L8>(page.Image);
        for (int y = (int)head.Box.Top; y < head.Box.Bottom; y++)
        {
            for (int x = (int)head.Box.Left; x < head.Box.Right; x++)
            {
                picture[x, y] = new L8(0);
            }
        }

        Assert.False(PageInk.Read(page with { Image = Save(picture) })!.IsPieceOfBeam(head));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void HasUnreadAccidental_SharpBeforeANote_IsTrueUnlessItWasRead(bool isRecognized, bool expected)
    {
        ProjectPage page = new RecognizedPage(bars: 1).AddQuarters(0, staff: 1, 0, 1).AddSharp(0, staff: 1, 1, position: 4, isRecognized).ReadPage();
        PageInk ink = PageInk.Read(page)!;

        Assert.Equal([false, expected], page.Bars[0].Chords.Select(chord => ink.HasUnreadAccidental(page.Bars[0], chord.Symbols[0])));
    }

    [Fact]
    public void Read_NoPicture_IsNull() =>
        Assert.Null(PageInk.Read(new RecognizedPage(bars: 1).AddGoodBars(0).ReadPage() with { Image = null }));

    // A picture is only decoded when it has the size the page says, so a small file cannot claim a huge one.
    [Fact]
    public void Read_PictureOfAnotherSize_Throws()
    {
        ProjectPage page = new RecognizedPage(bars: 1).AddGoodBars(0).ReadPage();

        Assert.Throws<InvalidDataException>(() => PageInk.Read(page with { Width = page.Width + 1 }));
    }

    private static byte[] Save(Image picture)
    {
        using var output = new MemoryStream();
        picture.SaveAsPng(output);
        return output.ToArray();
    }
}
