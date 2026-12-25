using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class GuidedPathTests
{
    private static readonly SightReadingSessionSummary Session = new(
        SightReadingSessionSummary.CurrentSchemaVersion,
        Guid.Empty,
        new DateTimeOffset(2026, 12, 1, 18, 0, 0, TimeSpan.Zero),
        "FiveNote",
        Staff.Treble,
        NoteReadingMode.PitchAndOrder,
        8,
        TimeSpan.FromSeconds(30),
        8,
        0,
        []);

    [Fact]
    public async Task Path_IsAnOrderedListOfEveryLevelWithItsPicture()
    {
        string html = await RenderAsync();

        Assert.Matches("^\\s*<ol[^>]*>.*</ol>\\s*$", html.ReplaceLineEndings(" "));
        string[] items = Items(html);
        Assert.Equal(ExerciseLevelCatalog.NoteReadingLevels.Count, items.Length);
        Assert.All(items, item => Assert.Equal(1, Regex.Count(item, "class=\"[^\"]*level-picture\"")));
        Assert.Equal(ExerciseLevelCatalog.NoteReadingLevels.Select(level => $"{level.Number}"), items.Select(item => Text(item, "progress-path-number")));
        Assert.DoesNotMatch("<(button|a|input)\\b", html);
    }

    /// <summary>The picture and the short label are hidden from a screen reader, which gets one full sentence per level.</summary>
    [Fact]
    public async Task Level_IsReadOutWithItsFullNameAndStatus()
    {
        string[] items = Items(await RenderAsync(
            (LevelStatus.Passed, [true, true, true]),
            (LevelStatus.Recommended, [true, false]),
            (LevelStatus.InProgress, [false])));

        Assert.Equal(
            [
                "1. Five notes · Treble · Pitch only. Passed.",
                "2. Five notes · Bass · Pitch only. Next step · 1 of 2 runs passed.",
                "3. Five notes · Grand staff · Pitch only. In progress · 0 of 1 run passed.",
                "4. One octave · Treble · Pitch only. Not tried yet.",
            ],
            items.Take(4).Select(item => Text(item, "progress-path-spoken")));
        Assert.All(items, item => Assert.Matches("class=\"progress-path-label\" aria-hidden=\"true\"", item));
    }

    [Fact]
    public async Task ScaleAndChordLevels_AreNamedByTheirKeyWithTheHandsBelow()
    {
        string scale = Items(await RenderAsync(ExerciseLevelCatalog.ScaleLevels, (LevelStatus.Passed, [true, true, true])))[2];
        string chords = Items(await RenderAsync(ExerciseLevelCatalog.ChordLevels))[6];

        Assert.Equal("3. C major · Both hands, divergent. Not tried yet.", Text(scale, "progress-path-spoken"));
        Assert.Contains("<strong>C major</strong>", scale, StringComparison.Ordinal);
        Assert.Contains("<small>Both\u00a0hands, divergent</small>", scale, StringComparison.Ordinal);
        Assert.Contains("<strong>A minor</strong>", chords, StringComparison.Ordinal);
        Assert.Contains("<small>i–iv–V–i · Both\u00a0hands</small>", chords, StringComparison.Ordinal);
    }

    /// <summary>Neither the paper nor a color is the only sign of a status.</summary>
    [Theory]
    [InlineData(LevelStatus.Passed, "✓✓✓", 1, 0, 0, false)]
    [InlineData(LevelStatus.Recommended, "", 0, 0, 0, true)]
    [InlineData(LevelStatus.Recommended, "✓✗✓", 0, 3, 2, true)]
    [InlineData(LevelStatus.InProgress, "✗", 0, 3, 0, false)]
    [InlineData(LevelStatus.NotTried, "", 0, 0, 0, false)]
    public async Task Status_HasItsOwnMark(
        LevelStatus status,
        string runs,
        int expectedTicks,
        int expectedDots,
        int expectedPassedDots,
        bool isNextStep)
    {
        string item = Items(await RenderAsync((status, runs.Select(run => run == '✓').ToArray())))[0];

        Assert.Equal(expectedTicks, Regex.Count(item, "progress-tick"));
        Assert.Equal(expectedDots, Regex.Count(item, "<i\\b"));
        Assert.Equal(expectedPassedDots, Regex.Count(item, "<i class=\"is-passed\""));
        Assert.Equal(isNextStep, item.Contains("<b>Next step</b>", StringComparison.Ordinal));
        Assert.Equal(isNextStep, item.Contains("aria-current=\"step\"", StringComparison.Ordinal));
        Assert.Contains($"data-status=\"{status}\"", item, StringComparison.Ordinal);
    }

    private static string[] Items(string html) =>
        Regex.Matches(html, "<li.*?</li>", RegexOptions.Singleline).Select(match => match.Value).ToArray();

    private static string Text(string html, string cssClass) =>
        Regex.Match(html, $"class=\"{cssClass}\"[^>]*>([^<]*)<").Groups[1].Value;

    /// <summary>The path with these levels first; the rest have not been tried.</summary>
    private static Task<string> RenderAsync(params (LevelStatus Status, bool[] Runs)[] first) =>
        RenderAsync(ExerciseLevelCatalog.NoteReadingLevels, first);

    private static async Task<string> RenderAsync(IReadOnlyList<ExerciseLevel> path, params (LevelStatus Status, bool[] Runs)[] first)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        LevelProgress[] levels = path
            .Select((level, index) =>
            {
                (LevelStatus status, bool[] runs) = index < first.Length ? first[index] : (LevelStatus.NotTried, []);
                return new LevelProgress(level, status, runs.Select(isPassed => new LevelRun(Session, isPassed)).ToArray(), null, null, null);
            })
            .ToArray();
        var parameters = new Dictionary<string, object?> { [nameof(GuidedPath.Levels)] = levels };
        string html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<GuidedPath>(ParameterView.FromDictionary(parameters))).ToHtmlString());
        return WebUtility.HtmlDecode(html);
    }
}
