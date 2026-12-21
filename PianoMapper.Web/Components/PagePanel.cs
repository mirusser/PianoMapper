namespace PianoMapper.Web.Components;

/// <summary>
/// A part of the page that the panel menu shows or hides. Audio and the grand staff are always shown. The member names
/// are stored in the browser (see <see cref="BrowserPanelVisibilityStore"/>), so renaming one forgets its choice.
/// </summary>
public enum PagePanel
{
    ImportedScore, // Stored panel-visibility key for Saved scores.
    LoadedScore,
    FreePlay,
    Notation, // Stored panel-visibility key for Fingering tools.
    TimingAndMetronome,
    PianoKeyboard,
    NoteReadingExercise, // Stored panel-visibility key for Practice.
    Progress,
    Waveform,
    FrequencySpectrum,
    NotationHelp,
    DeviceStorage,
}
