using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class PieceHeadingTests
{
    [Fact]
    public async Task PieceHeading_WithTitleAndDetails_ShowsBothAndTheirWholeTextOnHover()
    {
        string html = await RenderAsync("Burgmüller Arabesque", "Op. 100 No. 2 · 33 measures · A minor");

        Assert.Contains("<h2 title=\"Burgmüller Arabesque\">Burgmüller Arabesque</h2>", html, StringComparison.Ordinal);
        Assert.Contains(
            "<p title=\"Op. 100 No. 2 · 33 measures · A minor\">Op. 100 No. 2 · 33 measures · A minor</p>",
            html,
            StringComparison.Ordinal);
    }

    /// <summary>Its CSS keeps the empty space; screen readers get no empty heading.</summary>
    [Fact]
    public async Task PieceHeading_WithoutTitle_IsAnEmptySpace()
    {
        Assert.Equal("<div class=\"piece-heading\"></div>", await RenderAsync(null, null));
    }

    private static async Task<string> RenderAsync(string? title, string? details)
    {
        await using ServiceProvider services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        return System.Net.WebUtility.HtmlDecode(await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<PieceHeading>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(PieceHeading.Title)] = title,
                [nameof(PieceHeading.Details)] = details,
            }))).ToHtmlString()));
    }
}
