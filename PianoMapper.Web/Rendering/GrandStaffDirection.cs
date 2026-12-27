namespace PianoMapper.Web.Rendering;

/// <summary>
/// One row's part of a marking that belongs to a point or a stretch of the music rather than to a note. <see cref="Y"/> is
/// the middle of its lane; the canvas moves marks of one lane apart where their text would overlap.
/// </summary>
/// <param name="EndsAtX">Whether the text ends at <see cref="X"/>, a barline, instead of starting there.</param>
/// <param name="EndX">Where a hairpin ends; its start is at <see cref="X"/>.</param>
/// <param name="StartOpening">How far a hairpin is open at <see cref="X"/>, from 0 (closed) to 1.</param>
/// <param name="EndOpening">How far a hairpin is open at <see cref="EndX"/>, from 0 (closed) to 1.</param>
public sealed record GrandStaffDirection(
    GrandStaffDirectionKind Kind,
    string Text,
    double X,
    double Y,
    bool EndsAtX = false,
    double? EndX = null,
    double StartOpening = 0,
    double EndOpening = 0);
