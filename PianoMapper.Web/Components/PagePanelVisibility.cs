namespace PianoMapper.Web.Components;

/// <summary>
/// Which panels the page shows. A new page shows Practice, the 88-key piano, the settings cards and the notation help,
/// and keeps the extra views hidden; <see cref="BrowserPanelVisibilityStore"/> remembers the learner's choice, which
/// wins over these defaults.
/// </summary>
public sealed class PagePanelVisibility
{
    private readonly HashSet<PagePanel> visiblePanels =
    [
        PagePanel.DeviceStorage,
        PagePanel.ImportedScore,
        PagePanel.LoadedScore,
        PagePanel.FreePlay,
        PagePanel.Notation,
        PagePanel.TimingAndMetronome,
        PagePanel.PianoKeyboard,
        PagePanel.NoteReadingExercise,
        PagePanel.NotationHelp,
    ];

    public bool IsVisible(PagePanel panel) => visiblePanels.Contains(panel);

    public void Toggle(PagePanel panel) => SetVisible(panel, !IsVisible(panel));

    public void Hide(PagePanel panel) => SetVisible(panel, isVisible: false);

    public void SetVisible(PagePanel panel, bool isVisible)
    {
        if (isVisible)
        {
            visiblePanels.Add(panel);
        }
        else
        {
            visiblePanels.Remove(panel);
        }
    }
}
