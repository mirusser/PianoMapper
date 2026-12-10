using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PianoMapper.Music;
using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class PracticePanelTests
{
    private const string PlayOtherStaffLabel = "Play the other staff in timed practice";
    private const string OtherStaffVolumeLabel = "Other staff volume";

    [Theory]
    [InlineData(Staff.Treble, true, true)]
    [InlineData(Staff.Bass, true, true)]
    [InlineData(null, true, false)]
    [InlineData(Staff.Treble, false, false)]
    public async Task PracticePanel_PracticeStaff_OffersTheOtherStaffOnlyWhenOneStaffCanBeChosen(
        Staff? selectedStaff,
        bool canChangeStaff,
        bool expectedEnabled)
    {
        string html = await RenderAsync(new Dictionary<string, object?>
        {
            [nameof(PracticePanel.SelectedStaff)] = selectedStaff,
            [nameof(PracticePanel.CanChangeStaff)] = canChangeStaff,
            [nameof(PracticePanel.PlayOtherStaff)] = true,
        });

        string checkbox = GetCheckboxBefore(html, PlayOtherStaffLabel);
        Assert.Contains("checked", checkbox, StringComparison.Ordinal);
        Assert.Equal(!expectedEnabled, checkbox.Contains("disabled", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(Staff.Treble, true, true, true)]
    [InlineData(Staff.Bass, true, true, true)]
    // The volume belongs to the other staff: it is set only while that is played.
    [InlineData(Staff.Treble, true, false, false)]
    [InlineData(null, true, true, false)]
    [InlineData(Staff.Treble, false, true, false)]
    public async Task PracticePanel_OtherStaffChoice_OffersItsVolumeOnlyWhileItIsPlayed(
        Staff? selectedStaff,
        bool canChangeStaff,
        bool playOtherStaff,
        bool expectedEnabled)
    {
        string html = await RenderAsync(new Dictionary<string, object?>
        {
            [nameof(PracticePanel.SelectedStaff)] = selectedStaff,
            [nameof(PracticePanel.CanChangeStaff)] = canChangeStaff,
            [nameof(PracticePanel.PlayOtherStaff)] = playOtherStaff,
        });

        string select = GetSelectAfter(html, OtherStaffVolumeLabel);
        Assert.Equal(!expectedEnabled, select.Contains("disabled", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0.3, "Quiet")]
    [InlineData(0.6, "Medium")]
    [InlineData(1.0, "Full")]
    public async Task PracticePanel_OtherStaffVolume_SelectsItsOption(double volume, string expectedOption)
    {
        string html = await RenderAsync(new Dictionary<string, object?>
        {
            [nameof(PracticePanel.SelectedStaff)] = Staff.Treble,
            [nameof(PracticePanel.CanChangeStaff)] = true,
            [nameof(PracticePanel.PlayOtherStaff)] = true,
            [nameof(PracticePanel.OtherStaffVolume)] = volume,
        });

        Assert.Equal(expectedOption, GetSelectedOption(html, OtherStaffVolumeLabel));
    }

    [Fact]
    public async Task PracticePanel_NoOtherStaffVolumeGiven_SelectsMedium()
    {
        string html = await RenderAsync(new Dictionary<string, object?>
        {
            [nameof(PracticePanel.SelectedStaff)] = Staff.Treble,
            [nameof(PracticePanel.CanChangeStaff)] = true,
            [nameof(PracticePanel.PlayOtherStaff)] = true,
        });

        Assert.Equal("Medium", GetSelectedOption(html, OtherStaffVolumeLabel));
    }

    private static async Task<string> RenderAsync(Dictionary<string, object?> parameters)
    {
        await using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        await using var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>());
        return await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<PracticePanel>(ParameterView.FromDictionary(parameters))).ToHtmlString());
    }

    private static string GetSelectAfter(string html, string label)
    {
        int labelIndex = html.IndexOf(label, StringComparison.Ordinal);
        Assert.InRange(labelIndex, 0, int.MaxValue);
        int selectIndex = html.IndexOf("<select", labelIndex, StringComparison.Ordinal);
        Assert.InRange(selectIndex, 0, int.MaxValue);
        return html[selectIndex..html.IndexOf('>', selectIndex)];
    }

    private static string GetSelectedOption(string html, string label)
    {
        int selectIndex = html.IndexOf(GetSelectAfter(html, label), StringComparison.Ordinal);
        string options = html[selectIndex..html.IndexOf("</select>", selectIndex, StringComparison.Ordinal)];
        int selectedIndex = options.IndexOf("selected", StringComparison.Ordinal);
        Assert.InRange(selectedIndex, 0, int.MaxValue);
        int textStart = options.IndexOf('>', selectedIndex) + 1;
        return options[textStart..options.IndexOf('<', textStart)];
    }

    private static string GetCheckboxBefore(string html, string label)
    {
        int labelIndex = html.IndexOf(label, StringComparison.Ordinal);
        Assert.InRange(labelIndex, 0, int.MaxValue);
        int inputIndex = html.LastIndexOf("<input", labelIndex, StringComparison.Ordinal);
        Assert.InRange(inputIndex, 0, int.MaxValue);
        return html[inputIndex..html.IndexOf('>', inputIndex)];
    }
}
