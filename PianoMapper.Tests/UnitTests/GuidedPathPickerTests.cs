using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PianoMapper.Practice;
using PianoMapper.Web.Components;
using PianoMapper.Web.Practice;

namespace PianoMapper.Tests.UnitTests;

public sealed class GuidedPathPickerTests
{
    /// <summary>Under a title that already says it, the caption goes, but a screen reader still hears what is chosen.</summary>
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task GuidedPathPicker_Rendered_KeepsItsNameWithAndWithoutTheCaption(bool showsCaption, int captionCount)
    {
        await using ServiceProvider services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<GuidedPathPicker>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(GuidedPathPicker.Name)] = "path",
                [nameof(GuidedPathPicker.Paths)] = ProgressViews.Build(SightReadingHistory.Empty, TimeProvider.System).Paths,
                [nameof(GuidedPathPicker.Path)] = PracticeExerciseKind.Scales,
                [nameof(GuidedPathPicker.ShowsCaption)] = showsCaption,
            }))).ToHtmlString());

        Assert.Contains("role=\"radiogroup\" aria-label=\"Guided path\"", html, StringComparison.Ordinal);
        Assert.Equal(captionCount, html.Split(">Guided path<").Length - 1);
        Assert.Equal(3, html.Split("type=\"radio\"").Length - 1);
    }
}
