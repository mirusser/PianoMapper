namespace PianoMapper.Web.Rendering;

/// <summary>
/// The browser-facing time axis for one visible measure. Its endpoints are exported as two spacing anchors.
/// </summary>
public sealed record ScoreCursorMeasureLayout(
    int MeasureIndex,
    double StartBeat,
    double EndBeat,
    double NoteAreaStartX,
    double NoteAreaEndX,
    IReadOnlyList<double> SpacingAnchorBeats,
    IReadOnlyList<double> SpacingAnchorFractions);
