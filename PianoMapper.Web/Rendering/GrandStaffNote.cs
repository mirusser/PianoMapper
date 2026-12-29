using PianoMapper.Rendering;
using PianoMapper.Practice;

namespace PianoMapper.Web.Rendering;

public sealed record GrandStaffNote(
    string Label,
    double X,
    double Y,
    double DurationSeconds,
    bool IsActive,
    bool IsFilled = true,
    bool HasStem = false,
    StemDirection StemDirection = StemDirection.Up,
    bool HasDot = false,
    int FlagCount = 0,
    Verdict? Verdict = null,
    double? DurationEndX = null,
    double? StemEndY = null,
    double? LabelY = null,
    double LabelFontScale = 1.0,
    double? ScoreOnsetBeats = null,
    double? ScoreEndBeats = null,
    string? Fingering = null,
    double? FingeringY = null,
    ScoreNoteAddress? Address = null,
    ReviewMark? ReviewMark = null,
    int? ReviewMarkGroup = null,
    // A live held note whose duration trail the browser grows from the audio clock, like the cursor: the X it must not
    // grow past, the end of its measure. Such a note has no DurationEndX of its own.
    double? DurationGrowthLimitX = null,
    // The X of the head a dotted note's dot stands beside: the rightmost head of its moment, so a chord's dots are one
    // column. Null is the note's own head.
    double? DotAnchorX = null,
    // How far the dot is above (or, negative, below) its note, so it is in a space and never on a line.
    int DotOffsetInHalfSpaces = 0,
    // The X of the next thing at the dot's height (a head, an accidental or a rest, each about a head wide), which a dot in a
    // narrow row gives way to. Null when nothing follows it in its measure.
    double? DotLimitX = null,
    // A whole note's open head is wider than a half note's and has a shape of its own. No stem does not tell them apart: only
    // one head of a chord of half notes draws it.
    bool IsWhole = false,
    GrandStaffTremolo? Tremolo = null,
    bool IsFingeringBelow = false);
