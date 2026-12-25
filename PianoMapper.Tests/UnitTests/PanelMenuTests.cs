using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class PanelMenuTests
{
    private static readonly string[] PanelsInPageOrder =
    [
        "88-key piano",
        "Scores",
        "Loaded score",
        "Free play",
        "Fingering tools",
        "Timing &amp; metronome",
        "Practice",
        "Progress",
        "Waveform",
        "Frequency spectrum",
        "Notation &amp; sound help",
        "Device storage",
    ];

    [Fact]
    public async Task PanelMenu_LoadedScore_ListsEveryPanelInPageOrder()
    {
        string html = await RenderMenuAsync(new PagePanelVisibility(), hasLoadedScore: true);

        int[] positions = PanelsInPageOrder.Select(label => FindItem(html, label).Index).ToArray();
        Assert.All(positions, position => Assert.InRange(position, 0, int.MaxValue));
        Assert.Equal(positions.Order(), positions);
        Assert.Equal(PanelsInPageOrder.Length, CountCheckboxes(html));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PanelMenu_Rendered_GroupsPanelsByPurpose(bool hasLoadedScore)
    {
        string html = await RenderMenuAsync(new PagePanelVisibility(), hasLoadedScore);

        MatchCollection groups = Regex.Matches(html,
            "<div class=\"panel-menu-group\" role=\"group\" aria-label=\"(?<heading>[^\"]+)\"[^>]*>(?<items>.*?)</div>",
            RegexOptions.Singleline);
        Assert.Equal(new[] { "Play &amp; scores", "Practice tools", "Analysis &amp; help" },
            groups.Select(group => group.Groups["heading"].Value));
        string[][] expected =
        [
            hasLoadedScore ? ["88-key piano", "Scores", "Loaded score", "Free play"] : ["88-key piano", "Scores", "Free play"],
            ["Fingering tools", "Timing &amp; metronome", "Practice", "Progress"],
            ["Waveform", "Frequency spectrum", "Notation &amp; sound help", "Device storage"],
        ];
        for (int index = 0; index < expected.Length; index++)
        {
            string items = groups[index].Groups["items"].Value;
            Assert.All(expected[index], label => Assert.True(FindItem(items, label).Success, label));
            Assert.Equal(expected[index].Length, CountCheckboxes(items));
        }
    }

    [Fact]
    public async Task PanelMenu_NoLoadedScore_LeavesOutTheLoadedScoreCard()
    {
        string html = await RenderMenuAsync(new PagePanelVisibility(), hasLoadedScore: false);

        Assert.False(FindItem(html, "Loaded score").Success);
        Assert.False(IsChecked(html, "Device storage"));
        Assert.True(FindItem(html, "Scores").Success);
        Assert.Equal(PanelsInPageOrder.Length - 1, CountCheckboxes(html));
    }

    [Fact]
    public async Task PanelMenu_ChangedVisibility_ChecksOnlyTheShownPanels()
    {
        var visibility = new PagePanelVisibility();
        visibility.Hide(PagePanel.TimingAndMetronome);
        visibility.Toggle(PagePanel.Notation);

        string html = await RenderMenuAsync(visibility, hasLoadedScore: true);

        Assert.True(IsChecked(html, "Scores"));
        Assert.False(IsChecked(html, "Timing &amp; metronome"));
        Assert.True(IsChecked(html, "Fingering tools"));
        Assert.False(IsChecked(html, "Frequency spectrum"));
    }

    [Fact]
    public async Task PanelMenu_Rendered_OpensTheListFromTheMenuButton()
    {
        string html = await RenderMenuAsync(new PagePanelVisibility(), hasLoadedScore: false);

        Assert.Contains("popovertarget=\"panel-menu\"", html, StringComparison.Ordinal);
        Assert.Matches("<div[^>]* id=\"panel-menu\"[^>]* popover", html);
    }

    [Fact]
    public async Task PanelMenu_Rendered_IsHeadedPanelsAndGivesEveryItemItsOwnIcon()
    {
        string html = await RenderMenuAsync(new PagePanelVisibility(), hasLoadedScore: true);

        Assert.Matches("id=\"panel-menu-heading\"[^>]*>Panels</h2>", html);
        string[] icons = PanelsInPageOrder.Select(label => FindItem(html, label).Groups["icon"].Value).ToArray();
        Assert.All(icons, icon => Assert.Matches("<(path|circle)", icon));
        Assert.Equal(icons.Length, icons.Distinct().Count());
    }

    private static Match FindItem(string html, string label) =>
        Regex.Match(html, $"<input type=\"checkbox\"(?<checked> checked)?[^>]*>\\s*(?<icon><svg(?:(?!</svg>).)*</svg>)\\s*{Regex.Escape(label)}\\s*</label>", RegexOptions.Singleline);

    private static bool IsChecked(string html, string label)
    {
        Match item = FindItem(html, label);
        Assert.True(item.Success, $"No menu item for {label}.");
        return item.Groups["checked"].Success;
    }

    private static int CountCheckboxes(string html) =>
        Regex.Count(html, "<input type=\"checkbox\"");

    private static async Task<string> RenderMenuAsync(PagePanelVisibility visibility, bool hasLoadedScore)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<PanelMenu>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(PanelMenu.Visibility)] = visibility,
                [nameof(PanelMenu.HasLoadedScore)] = hasLoadedScore,
            }))).ToHtmlString());
    }
}
