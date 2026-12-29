namespace PianoMapper.Web.Input;

internal enum BrowserInputCommandKind
{
    None,
    NoteOn,
    NoteOff,
    PedalUp,
    Clear,
    OctaveChanged,
    PreviousMeasures,
    NextMeasures,
    StartScorePlayback,
    StartPractice,
    PlayRandomMeasure,
    ReleaseHeldNotes,
}
