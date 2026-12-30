using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pianoer.Web.Components;

namespace Pianoer.Tests.UnitTests;

/// <summary>Browser/staff-size.mjs presses the buttons.</summary>
public sealed class StaffSizePickerTests
{
    [Theory]
    [InlineData(50, true, false)]
    [InlineData(100, false, false)]
    [InlineData(150, false, true)]
    public async Task Render_Size_StandsBetweenButtonsThatStopAtTheEnds(int size, bool isSmallerDisabled, bool isLargerDisabled)
    {
        string html = await RenderAsync(size);

        (string Name, bool IsDisabled, int Position)[] buttons = Regex.Matches(html, "<button([^>]*)>")
            .Select(button => (
                Regex.Match(button.Groups[1].Value, "aria-label=\"([^\"]+)\"").Groups[1].Value,
                Regex.IsMatch(button.Groups[1].Value, "\\sdisabled(\\s|=|$)"),
                button.Index))
            .ToArray();
        Assert.Equal(
            [("Smaller staff", isSmallerDisabled), ("Larger staff", isLargerDisabled)],
            buttons.Select(button => (button.Name, button.IsDisabled)));
        Assert.InRange(html.IndexOf($">{size}%<", StringComparison.Ordinal), buttons[0].Position, buttons[1].Position);
    }

    [Fact]
    public void Sizes_NewPagesSize_IsOneOfThem()
    {
        Assert.Contains(new PageOptions().StaffSize, StaffSizePicker.Sizes);
        Assert.Equal(StaffSizePicker.Sizes.Order(), StaffSizePicker.Sizes);
    }

    private static async Task<string> RenderAsync(int size)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = new Dictionary<string, object?> { [nameof(StaffSizePicker.Size)] = size };
        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<StaffSizePicker>(ParameterView.FromDictionary(parameters))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }
}
