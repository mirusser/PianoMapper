using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PianoMapper.Web.Components;
using PianoMapper.Web.Practice;

namespace PianoMapper.Tests.UnitTests;

public sealed class ProgressChartPlotTests
{
    [Fact]
    public async Task Points_AreDrawnAcrossThePlotAndTheLatestIsReadToScreenReaders()
    {
        string html = await RenderAsync(Chart(
            new ProgressChartPoint(0, 0.5, "50%", "Sat 12 Dec · 4 of 8"),
            new ProgressChartPoint(0.25, 0.875, "88%", "Sun 13 Dec · 7 of 8"),
            new ProgressChartPoint(1, 1, "100%", "Today · 8 of 8")));

        Assert.Contains("class=\"progress-plot-line\" d=\"M0 50L25 12.5L100 0\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-valuetext=\"100%, Today · 8 of 8\"", html, StringComparison.Ordinal);
        Assert.Contains("aria-valuemax=\"3\"", html, StringComparison.Ordinal);
        Assert.Equal(3, Regex.Count(html, "progress-plot-dot"));
        // Nothing is read out on the plot itself until a day is pointed at.
        Assert.DoesNotContain("progress-tip", html, StringComparison.Ordinal);
        Assert.DoesNotContain("progress-plot-day\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ManyPoints_OnlyTheLatestHasADot()
    {
        ProgressChartPoint[] points = Enumerable.Range(0, 6)
            .Select(index => new ProgressChartPoint(index / 5.0, 0.5, "50%", $"Day {index}"))
            .ToArray();

        string html = await RenderAsync(Chart(points));

        Assert.Contains("left:100%;bottom:50%", Assert.Single(Regex.Matches(html, "progress-plot-dot[^>]*>")).Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoPoints_SaysWhatIsMissingAndIsNoStopForTheKeyboard()
    {
        string html = await RenderAsync(Chart());

        Assert.Contains("<p>No timed runs</p>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("tabindex", html, StringComparison.Ordinal);
        Assert.DoesNotContain("progress-plot-goal", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(80.0, true)]
    [InlineData(null, false)]
    public async Task PassLine_IsDrawnAndNamedOnlyWhereThereIsOne(double? goal, bool isDrawn)
    {
        string html = await RenderAsync(Chart(new ProgressChartPoint(0.5, 0.5, "50%", "Today · 4 of 8")) with { GoalPercent = goal });

        Assert.Equal(isDrawn, html.Contains("80% passes", StringComparison.Ordinal));
        Assert.Equal(isDrawn, html.Contains("class=\"progress-plot-goal\" style=\"bottom:80%\"", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("22 Dec", 2)]
    [InlineData(null, 1)]
    public async Task Days_OnePracticeDayIsNamedOnce(string? to, int expected)
    {
        string html = await RenderAsync(Chart(new ProgressChartPoint(0.5, 0.5, "50%", "Today · 4 of 8")), to);

        Match days = Regex.Match(html, "progress-plot-days\">(.*?)</div>", RegexOptions.Singleline);
        Assert.Equal(expected, Regex.Count(days.Groups[1].Value, "<span>"));
    }

    private static ProgressChart Chart(params ProgressChartPoint[] points) =>
        new("On time", null, ["100%", "50%", "0%"], points, "No timed runs");

    private static async Task<string> RenderAsync(ProgressChart chart, string? to = "22 Dec")
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        var parameters = new Dictionary<string, object?>
        {
            [nameof(ProgressChartPlot.Chart)] = chart,
            [nameof(ProgressChartPlot.From)] = "12 Dec",
            [nameof(ProgressChartPlot.To)] = to,
        };
        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<ProgressChartPlot>(ParameterView.FromDictionary(parameters))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }
}
