using PianoMapper.Web.Components;

namespace PianoMapper.Tests.UnitTests;

public sealed class PagePanelVisibilityTests
{
    [Theory]
    [InlineData(PagePanel.DeviceStorage, false)]
    [InlineData(PagePanel.ImportedScore, true)]
    [InlineData(PagePanel.LoadedScore, true)]
    [InlineData(PagePanel.FreePlay, false)]
    [InlineData(PagePanel.Notation, false)]
    [InlineData(PagePanel.TimingAndMetronome, true)]
    [InlineData(PagePanel.PianoKeyboard, true)]
    [InlineData(PagePanel.NoteReadingExercise, true)]
    [InlineData(PagePanel.Progress, false)]
    [InlineData(PagePanel.Waveform, false)]
    [InlineData(PagePanel.FrequencySpectrum, false)]
    [InlineData(PagePanel.NotationHelp, false)]
    public void IsVisible_NewPage_ShowsScoresTimingThePianoAndPracticeAndHidesTheRest(PagePanel panel, bool expected)
    {
        var visibility = new PagePanelVisibility();

        Assert.Equal(expected, visibility.IsVisible(panel));
    }

    [Theory]
    [InlineData(PagePanel.TimingAndMetronome, false)]
    [InlineData(PagePanel.Notation, true)]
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

        visibility.Toggle(PagePanel.PianoKeyboard);
        visibility.Toggle(PagePanel.PianoKeyboard);

        Assert.True(visibility.IsVisible(PagePanel.PianoKeyboard));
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

        visibility.Hide(PagePanel.TimingAndMetronome);

        Assert.True(visibility.IsVisible(PagePanel.PianoKeyboard));
        Assert.False(visibility.IsVisible(PagePanel.Waveform));
    }
}
