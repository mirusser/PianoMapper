using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class PagePanelVisibilityTests
{
    [Theory]
    [InlineData(PagePanel.DeviceStorage, true)]
    [InlineData(PagePanel.ImportedScore, true)]
    [InlineData(PagePanel.LoadedScore, true)]
    [InlineData(PagePanel.FreePlay, true)]
    [InlineData(PagePanel.Notation, true)]
    [InlineData(PagePanel.TimingAndMetronome, true)]
    [InlineData(PagePanel.PianoKeyboard, true)]
    [InlineData(PagePanel.NoteReadingExercise, true)]
    [InlineData(PagePanel.Progress, false)]
    [InlineData(PagePanel.Waveform, false)]
    [InlineData(PagePanel.FrequencySpectrum, false)]
    [InlineData(PagePanel.NotationHelp, true)]
    public void IsVisible_NewPage_ShowsPracticeThePianoAndTheCardsAndKeepsTheExtraPanelsHidden(PagePanel panel, bool expected)
    {
        var visibility = new PagePanelVisibility();

        Assert.Equal(expected, visibility.IsVisible(panel));
    }

    [Theory]
    [InlineData(PagePanel.Notation, false)]
    [InlineData(PagePanel.Waveform, true)]
    public void Toggle_Panel_FlipsItsVisibility(PagePanel panel, bool expected)
    {
        var visibility = new PagePanelVisibility();

        visibility.Toggle(panel);

        Assert.Equal(expected, visibility.IsVisible(panel));
    }

    [Fact]
    public void Toggle_Twice_RestoresThePanel()
    {
        var visibility = new PagePanelVisibility();

        visibility.Toggle(PagePanel.FreePlay);
        visibility.Toggle(PagePanel.FreePlay);

        Assert.True(visibility.IsVisible(PagePanel.FreePlay));
    }

    [Theory]
    [InlineData(PagePanel.DeviceStorage)]
    [InlineData(PagePanel.ImportedScore)]
    [InlineData(PagePanel.Progress)]
    public void Hide_ShownOrHiddenPanel_LeavesItHidden(PagePanel panel)
    {
        var visibility = new PagePanelVisibility();

        visibility.Hide(panel);

        Assert.False(visibility.IsVisible(panel));
    }

    [Theory]
    [InlineData(PagePanel.Waveform, true)]
    [InlineData(PagePanel.Waveform, false)]
    [InlineData(PagePanel.Notation, true)]
    [InlineData(PagePanel.Notation, false)]
    public void SetVisible_Panel_GivesItThatVisibility(PagePanel panel, bool isVisible)
    {
        var visibility = new PagePanelVisibility();

        visibility.SetVisible(panel, isVisible);

        Assert.Equal(isVisible, visibility.IsVisible(panel));
    }

    [Fact]
    public void Hide_OnePanel_LeavesTheOthersAsTheyWere()
    {
        var visibility = new PagePanelVisibility();

        visibility.Hide(PagePanel.Notation);

        Assert.True(visibility.IsVisible(PagePanel.FreePlay));
        Assert.False(visibility.IsVisible(PagePanel.Waveform));
    }
}
