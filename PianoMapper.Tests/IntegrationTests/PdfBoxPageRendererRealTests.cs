using PianoMapper.Server.Omr;
using PianoMapper.Scores;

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

    [PdfRendererFact]
    public async Task PrepareAsync_RealScans_AcceptsMusicAndRejectsAnEntirePdfWithABlankPage()
    {
        var renderer = new PdfBoxPageRenderer(new PdfRendererOptions(
            Environment.GetEnvironmentVariable("Omr__JavaExecutable"),
            Environment.GetEnvironmentVariable("Omr__PdfRendererClassPath"), TimeSpan.FromMinutes(1)),
            new AudiverisProcessRunner());
        var directory = Path.Combine(AppContext.BaseDirectory, "Fixtures", "ai-score-import");
        var scans = new ScoreUpload("score.pdf", "application/pdf", await File.ReadAllBytesAsync(Path.Combine(directory, "multipage-scanned.pdf")));
        var blank = new ScoreUpload("score.pdf", "application/pdf", await File.ReadAllBytesAsync(Path.Combine(directory, "blank-page.pdf")));

        Assert.Equal(3, (await scans.PrepareAsync(renderer, CancellationToken.None)).Pages.Count);
        await Assert.ThrowsAsync<ScoreUploadRejectedException>(() => blank.PrepareAsync(renderer, CancellationToken.None));
    }
}
