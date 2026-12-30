using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Pianoer.Web.Components;

namespace Pianoer.Tests.UnitTests;

public sealed class ActionIconTests
{
    /// <summary>The square is as large as the outline it replaced, whose line stood 0.9 outside its path.</summary>
    [Fact]
    public async Task ActionIcon_Stop_IsAFilledSquareWithRoundedCorners()
    {
        string html = await RenderAsync(ActionIconKind.Stop);

        Assert.Contains(
            "<rect x=\"4\" y=\"4\" width=\"12\" height=\"12\" rx=\"1.6\" fill=\"currentColor\" stroke=\"none\"></rect>",
            html,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ActionIconKind.Play)]
    [InlineData(ActionIconKind.Pause)]
    public async Task ActionIcon_PlayAndPause_StayOutlines(ActionIconKind kind)
    {
        Assert.DoesNotContain("fill=\"currentColor\"", await RenderAsync(kind), StringComparison.Ordinal);
    }

    private static async Task<string> RenderAsync(ActionIconKind kind)
    {
        await using ServiceProvider services = new ServiceCollection().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<ActionIcon>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(ActionIcon.Kind)] = kind,
            }))).ToHtmlString());
    }
}
