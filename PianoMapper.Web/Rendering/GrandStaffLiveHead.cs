using PianoMapper.Music;
using PianoMapper.Rendering;

namespace PianoMapper.Web.Rendering;

/// <summary>One head of a live note: where its key was pressed, or where a measure starts that the key is held into.</summary>
/// <param name="Note">The key press.</param>
/// <param name="Segment">The part of it that this head stands for.</param>
/// <param name="MeasureStartX">The barline before the head.</param>
/// <param name="MeasureEndX">The barline after it.</param>
/// <param name="X">Where the head is drawn.</param>
/// <param name="IsActive">Whether the key is held and this is its last head.</param>
/// <param name="NoteValue">What the head looks like, unknown while its key is held.</param>
/// <param name="StemDirection">The way its stem points.</param>
/// <param name="StemEndY">The end of the stem drawn from this head, if any.</param>
/// <param name="FlagCount">The flags on that stem.</param>
internal readonly record struct GrandStaffLiveHead(
    PerformedNote Note,
    LiveNoteSegmentLayout Segment,
    double MeasureStartX,
    double MeasureEndX,
    double X,
    bool IsActive,
    NoteValue? NoteValue,
    StemDirection StemDirection,
    double? StemEndY,
    int FlagCount)
{
    /// <summary>The X of the chord that the head belongs to, which a displaced head stands beside.</summary>
    public double ColumnX { get; init; } = X;

    /// <summary>The index of the input note in the collection from which this head was built.</summary>
    public int InputIndex { get; init; }

    public Staff Staff => Segment.Position.Staff;

    public double Y => GrandStaffLayout.SeparateStaffY(Segment.Position.Y, Staff);

    public bool IsFilled => NoteValue is not { Denominator: < 4 };

    public bool IsWhole => NoteValue is { Denominator: 1 };
}
