using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class PdfBoxPageRendererTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];

    [Fact]
    public async Task RenderAsync_Pages_ReturnsThemInNumericalOrderAndRemovesTemporaryFiles()
    {
        string? directory = null;
        var runner = new FakeRunner(command =>
        {
            string prefix = ArgumentAfter(command, "-prefix");
            directory = Path.GetDirectoryName(prefix);
            Assert.Equal("java", command.ExecutablePath);
            Assert.Equal(["-Djava.awt.headless=true", "-Xmx1g", "-cp", "app.jar:plugin.jar",
                "org.apache.pdfbox.tools.PDFBox", "render", "-i", Path.Combine(directory!, "score.pdf"),
                "-format", "png", "-dpi", "200", "-endPage", "21", "-color", "GRAY", "-prefix", prefix], command.Arguments);
            for (int page = 1; page <= 10; page++)
            {
                File.WriteAllBytes($"{prefix}-{page}.png", [.. Png, (byte)page]);
            }
            return new AudiverisProcessResult(0, string.Empty);
        });
        var renderer = new PdfBoxPageRenderer(new PdfRendererOptions("java", "app.jar:plugin.jar", TimeSpan.FromSeconds(30)), runner);

        var pages = await renderer.RenderAsync("%PDF-test"u8.ToArray(), CancellationToken.None);

        Assert.Equal(Enumerable.Range(1, 10), pages.Select(page => (int)page[^1]));
        Assert.False(Directory.Exists(directory));
    }

    [Theory]
    [InlineData("too many")]
    [InlineData("empty")]
    [InlineData("gap")]
    [InlineData("invalid")]
    [InlineData("exit")]
    public async Task RenderAsync_BadRendererOutput_ThrowsAndCleansUp(string failure)
    {
        string? directory = null;
        var runner = new FakeRunner(command =>
        {
            string prefix = ArgumentAfter(command, "-prefix");
            directory = Path.GetDirectoryName(prefix);
            if (failure == "too many")
            {
                for (int page = 1; page <= 21; page++) File.WriteAllBytes($"{prefix}-{page}.png", Png);
            }
            if (failure == "gap")
            {
                File.WriteAllBytes(prefix + "-1.png", Png);
                File.WriteAllBytes(prefix + "-3.png", Png);
            }
            if (failure == "invalid") File.WriteAllBytes(prefix + "-1.png", [1, 2, 3]);
            return new AudiverisProcessResult(failure == "exit" ? 4 : 0, string.Empty);
        });
        var renderer = new PdfBoxPageRenderer(new PdfRendererOptions("java", "classpath", TimeSpan.FromSeconds(30)), runner);

        await Assert.ThrowsAsync<PdfRendererException>(() => renderer.RenderAsync([1], CancellationToken.None));
        Assert.False(Directory.Exists(directory));
    }

    [Fact]
    public async Task RenderAsync_PageNeedsTooMuchMemory_IsStoppedForThat()
    {
        var renderer = new PdfBoxPageRenderer(new PdfRendererOptions("java", "classpath", TimeSpan.FromSeconds(30)),
            new FakeRunner(_ => new AudiverisProcessResult(1, "Exception in thread \"main\" java.lang.OutOfMemoryError: Java heap space")));

        var exception = await Assert.ThrowsAsync<ImportStoppedException>(() => renderer.RenderAsync([1], CancellationToken.None));

        Assert.Equal(ImportLimit.Memory, exception.Limit);
    }

    [Fact]
    public async Task RenderAsync_NotConfigured_ReportsUnavailable()
    {
        var renderer = new PdfBoxPageRenderer(new PdfRendererOptions(null, null, TimeSpan.FromSeconds(30)),
            new FakeRunner(_ => throw new InvalidOperationException()));
        await Assert.ThrowsAsync<PdfRendererUnavailableException>(() => renderer.RenderAsync([1], CancellationToken.None));
    }

    [Fact]
    public async Task RenderAsync_MissingJava_ReportsUnavailable()
    {
        var renderer = new PdfBoxPageRenderer(new PdfRendererOptions("/missing/pianomapper-java", "classpath", TimeSpan.FromSeconds(30)),
            new AudiverisProcessRunner());
        await Assert.ThrowsAsync<PdfRendererUnavailableException>(() => renderer.RenderAsync([1], CancellationToken.None));
    }

    [Fact]
    public async Task RenderAsync_Timeout_RemovesTemporaryFiles()
    {
        string? directory = null;
        var renderer = new PdfBoxPageRenderer(new PdfRendererOptions("java", "classpath", TimeSpan.FromSeconds(30)),
            new FakeRunner(command =>
            {
                directory = Path.GetDirectoryName(ArgumentAfter(command, "-prefix"));
                throw new TimeoutException();
            }));
        await Assert.ThrowsAsync<TimeoutException>(() => renderer.RenderAsync([1], CancellationToken.None));
        Assert.False(Directory.Exists(directory));
    }

    private static string ArgumentAfter(AudiverisCommand command, string name) =>
        command.Arguments[command.Arguments.ToList().IndexOf(name) + 1];

    private sealed class FakeRunner(Func<AudiverisCommand, AudiverisProcessResult> run) : IAudiverisProcessRunner
    {
        public Task<AudiverisProcessResult> RunAsync(AudiverisCommand command, TimeSpan timeout, CancellationToken cancellationToken) =>
            Task.FromResult(run(command));
    }
}
