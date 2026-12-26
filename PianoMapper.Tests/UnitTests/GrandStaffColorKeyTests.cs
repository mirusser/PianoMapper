using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class GrandStaffColorKeyTests
{
    private static readonly string[] ScoreCues = ["Next note", "Other score note", "Playing now"];
    private static readonly string[] Grades =
        ["Correct", "Wrong pitch", "Extra", "Missed", "Early", "Late", "Too short", "Too long"];
    private static readonly string[] GradeMarks =
    [
        "grade-mark-correct", "grade-mark-wrong-pitch", "grade-mark-extra", "grade-mark-missed",
        "grade-mark-early", "grade-mark-late", "grade-mark-too-short", "grade-mark-too-long",
    ];
    private const string ReviewRingsHeading = "Review rings";

    [Fact]
    public async Task GrandStaffColorKey_ScoreWithoutGrading_ListsOnlyTheScoreCues()
    {
        string html = await RenderKeyAsync(isScoreView: true);

        Assert.All(ScoreCues, cue => Assert.Contains(cue, html, StringComparison.Ordinal));
        Assert.DoesNotContain("Correct", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Wrong pitch", html, StringComparison.Ordinal);
        Assert.DoesNotContain(ReviewRingsHeading, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GrandStaffColorKey_Grading_ListsEveryGradeInOrderWithoutTheReviewRings()
    {
        string html = await RenderKeyAsync(isScoreView: true, showsGrades: true);

        int[] positions = Grades.Select(grade => html.IndexOf($"</svg>{grade}</span>", StringComparison.Ordinal)).ToArray();
        Assert.All(positions, position => Assert.InRange(position, 0, int.MaxValue));
        Assert.Equal(positions.Order(), positions);
        Assert.DoesNotContain(ReviewRingsHeading, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GrandStaffColorKey_Grading_ShowsEachGradeWithTheMarkTheStaffDrawsBesideItsHead()
    {
        string html = await RenderKeyAsync(isScoreView: true, showsGrades: true);

        int[] positions = GradeMarks.Select(mark => html.IndexOf($"grade-mark {mark}", StringComparison.Ordinal)).ToArray();
        Assert.All(positions, position => Assert.InRange(position, 0, int.MaxValue));
        Assert.Equal(positions.Order(), positions);
    }

    [Fact]
    public async Task GrandStaffColorKey_ExerciseReview_ListsOneReviewRingPerKind()
    {
        string html = await RenderKeyAsync(isScoreView: true, showsGrades: true, showsReviewRings: true);

        Assert.Contains(ReviewRingsHeading, html, StringComparison.Ordinal);
        Assert.Contains("legend-mark-review-timing", html, StringComparison.Ordinal);
        Assert.Contains("legend-mark-review-pitch", html, StringComparison.Ordinal);
        Assert.Contains("legend-mark-review-missed", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GrandStaffColorKey_LengthAndPlayedBars_AddTheirEntriesOnlyWhenDrawn()
    {
        string without = await RenderKeyAsync(isScoreView: true);
        string with = await RenderKeyAsync(isScoreView: true, showsLengthBars: true, showsPlayedBars: true);

        Assert.DoesNotContain("Note length", without, StringComparison.Ordinal);
        Assert.DoesNotContain("Pressed, wrong key", without, StringComparison.Ordinal);
        Assert.Contains("Note length", with, StringComparison.Ordinal);
        Assert.Contains("Pressed by you", with, StringComparison.Ordinal);
        Assert.Contains("Pressed, wrong key", with, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GrandStaffColorKey_FreePlay_ListsPressedAndReleasedOnly()
    {
        string html = await RenderKeyAsync(isScoreView: false, showsGrades: true, showsReviewRings: true);

        Assert.Contains("Pressed by you", html, StringComparison.Ordinal);
        Assert.Contains("Released", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Next note", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Wrong pitch", html, StringComparison.Ordinal);
        Assert.DoesNotContain(ReviewRingsHeading, html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task GrandStaffColorKey_LightMode_UsesTheLightStaffMarkColors(bool isLightMode, bool expectedLightMarks)
    {
        string html = await RenderKeyAsync(isScoreView: true, isLightMode: isLightMode);

        Assert.Equal(expectedLightMarks, html.Contains("legend-light", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PianoCanvas_Rendered_KeepsTheColorKeyClosedBehindItsButton(bool isScoreView)
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IJSRuntime, UnusedJsRuntime>()
            .AddSingleton<PianoCanvasScript>()
            .BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());

        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<PianoCanvas>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(PianoCanvas.IsScoreView)] = isScoreView,
                [nameof(PianoCanvas.ShowsGradeColors)] = true,
            }))).ToHtmlString());

        Assert.Contains("aria-expanded=\"false\"", html, StringComparison.Ordinal);
        Assert.Contains("Color key", html, StringComparison.Ordinal);
            Assert.DoesNotContain("id=\"grand-staff-color-key\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Pressed by you", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Other score note", html, StringComparison.Ordinal);
    }

    private static async Task<string> RenderKeyAsync(
        bool isScoreView,
        bool isLightMode = false,
        bool showsGrades = false,
        bool showsReviewRings = false,
        bool showsLengthBars = false,
        bool showsPlayedBars = false)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<GrandStaffColorKey>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(GrandStaffColorKey.IsScoreView)] = isScoreView,
                [nameof(GrandStaffColorKey.IsLightMode)] = isLightMode,
                [nameof(GrandStaffColorKey.ShowsGrades)] = showsGrades,
                [nameof(GrandStaffColorKey.ShowsReviewRings)] = showsReviewRings,
                [nameof(GrandStaffColorKey.ShowsLengthBars)] = showsLengthBars,
                [nameof(GrandStaffColorKey.ShowsPlayedBars)] = showsPlayedBars,
            }))).ToHtmlString());
    }

    private sealed class UnusedJsRuntime : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            throw new InvalidOperationException("JavaScript should not run during static rendering.");
    }
}
