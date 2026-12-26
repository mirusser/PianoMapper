namespace PianoMapper.Web.Rendering;

/// <summary>
/// The live grand-staff cursor data handed to the browser so its audio-clock position can move
/// independently of the C# scene refresh loop.
/// </summary>
/// <param name="AnchorSeconds">
/// The audio-clock time of the staff's first beat, or null while the cursor stands there waiting for the first key.
/// </param>
public sealed record LiveGrandStaffCursorState(
    double BeatsPerMinute,
    int BeatsPerMeasure,
    int FirstVisibleMeasure,
    double CursorY0,
    double CursorY1,
    double? AnchorSeconds);
