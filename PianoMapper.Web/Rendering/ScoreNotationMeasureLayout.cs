namespace PianoMapper.Web.Rendering;

/// <summary>
/// The shared horizontal geometry of one measure in a cached score window.
/// </summary>
/// <param name="StartX">Where the measure's own content may start: its barline, or past the repeat sign there.</param>
internal readonly record struct ScoreNotationMeasureLayout(
    double StartX,
    double NoteAreaStartX,
    double NoteAreaEndX,
    IReadOnlyList<(double Beat, double Fraction)> SpacingAnchors);
