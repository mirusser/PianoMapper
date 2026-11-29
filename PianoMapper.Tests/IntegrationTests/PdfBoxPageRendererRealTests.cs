using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.IntegrationTests;

public sealed class PdfBoxPageRendererRealTests
{
    [PdfRendererFact]
    public async Task RenderAsync_ThreePageFixture_ReturnsThreePngImages()
    {
        string fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import", "multipage.pdf");
        var renderer = new PdfBoxPageRenderer(new PdfRendererOptions(
            Environment.GetEnvironmentVariable("Omr__JavaExecutable"),
            Environment.GetEnvironmentVariable("Omr__PdfRendererClassPath"), TimeSpan.FromMinutes(1)),
            new AudiverisProcessRunner());
        var pages = await renderer.RenderAsync(await File.ReadAllBytesAsync(fixture), CancellationToken.None);
        Assert.Equal(3, pages.Count);
        Assert.All(pages, page => Assert.True(page.Length > 8));
    }
}
