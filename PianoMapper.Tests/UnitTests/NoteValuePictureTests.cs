using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class NoteValuePictureTests
{
    // Hutchinson, "Music Theory for the 21st-Century Classroom", figure 4.2.1: the durations table.
    [Theory]
    [InlineData(1, true, false, 0)]
    [InlineData(2, true, true, 0)]
    [InlineData(4, false, true, 0)]
    [InlineData(8, false, true, 1)]
    [InlineData(16, false, true, 2)]
    public async Task Render_NoteValue_HasTheHeadStemAndFlagsOfItsLength(int denominator, bool isOpen, bool hasStem, int flagCount)
    {
        string html = await RenderAsync(denominator);

        // An open head is two ovals, the inner one cut out of the outer one.
        string head = Regex.Match(html, "<path d=\"([^\"]+)\" fill-rule=\"evenodd\"").Groups[1].Value;
        Assert.Equal(isOpen ? 2 : 1, head.Count(command => command == 'Z'));
        Assert.Equal(hasStem ? 1 : 0, Regex.Count(html, "<rect "));
        Assert.Equal(flagCount, Regex.Count(html, Regex.Escape(CanvasOutline.Flag.Outline)));
    }

    [Fact]
    public async Task Render_LearnerWithADecimalComma_WritesNumbersWithAPoint()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pl-PL");
            Assert.DoesNotMatch("=\"[^\"]*\\d,\\d", await RenderAsync(16));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    private static async Task<string> RenderAsync(int denominator)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = new Dictionary<string, object?> { [nameof(NoteValuePicture.Denominator)] = denominator };
        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<NoteValuePicture>(ParameterView.FromDictionary(parameters))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }
}
