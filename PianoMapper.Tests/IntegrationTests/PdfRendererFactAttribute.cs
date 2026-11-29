namespace PianoMapper.Tests.IntegrationTests;

public sealed class PdfRendererFactAttribute : FactAttribute
{
    public PdfRendererFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("PIANOMAPPER_PDF_RENDERER_TESTS") != "1" ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("Omr__JavaExecutable")) ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("Omr__PdfRendererClassPath")))
        {
            Skip = "PDF renderer integration settings are not configured.";
        }
    }
}
