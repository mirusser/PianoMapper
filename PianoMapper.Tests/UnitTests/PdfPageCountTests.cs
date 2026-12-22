using System.IO.Compression;
using System.Text;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class PdfPageCountTests
{
    [Theory]
    [InlineData("bach-minuet-bwv-anh120")]
    [InlineData("pathetique-page-1")]
    [InlineData("chopin-prelude-9")]
    [InlineData("Mozart_K331_1st-mov")]
    public void Find_OnePagePdf_IsOne(string name) =>
        Assert.Equal(1, PdfPageCount.Find(File.ReadAllBytes(PrintedScore.GetFixturePath(name + ".pdf"))));

    [Fact]
    public void Find_PlainPageObjects_CountsThemButNotTheirTree()
    {
        byte[] pdf = Encoding.Latin1.GetBytes("""
            %PDF-1.4
            1 0 obj <</Type/Catalog/Pages 2 0 R/PageLabels 9 0 R>> endobj
            2 0 obj <</Type /Pages /Count 2 /Kids [3 0 R 4 0 R]>> endobj
            3 0 obj <</Type /Page /Parent 2 0 R>> endobj
            4 0 obj <</Type/Page/Parent 2 0 R>> endobj
            """);

        Assert.Equal(2, PdfPageCount.Find(pdf));
    }

    // Newer PDFs keep their page objects in compressed object streams.
    [Fact]
    public void Find_CompressedPageObjects_CountsThem()
    {
        using var compressed = new MemoryStream();
        using (var deflate = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write("3 0 4 20 <</Type/Page/Parent 2 0 R>> <</Type/Page/Parent 2 0 R>> <</Type/Pages/Count 3>>"u8);
        }

        byte[] pdf =
        [
            .. "%PDF-1.5\n4 0 obj <</Type/Page>> endobj\n5 0 obj <</Type/ObjStm/N 3/First 9/Filter/FlateDecode>>\nstream\r\n"u8,
            .. compressed.ToArray(),
            .. "\r\nendstream endobj\n"u8,
        ];

        Assert.Equal(3, PdfPageCount.Find(pdf));
    }

    [Fact]
    public void Find_ExcessiveObjectExpansion_StopsCounting()
    {
        using var compressed = new MemoryStream();
        using (var deflate = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            deflate.Write(new byte[11 * 1024 * 1024]);
        }

        byte[] pdf = [.. "%PDF-1.5\n<</Type/ObjStm>>stream\n"u8, .. compressed.ToArray()];

        Assert.Throws<InvalidDataException>(() => PdfPageCount.Find(pdf));
    }

    [Theory]
    [InlineData("%PDF-1.7\nnothing readable")]
    [InlineData("%PDF-1.5\n<</Type/ObjStm/N 3/Filter/FlateDecode>>\nstream\nencrypted")]
    public void Find_NoReadablePageObjects_IsUnknown(string pdf) =>
        Assert.Null(PdfPageCount.Find(Encoding.Latin1.GetBytes(pdf)));
}
