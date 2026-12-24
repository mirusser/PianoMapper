using PianoMapper.Music;
using PianoMapper.Rendering;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// Where a tie stands against the noteheads it joins: above or below them, reaching over both heads, on the side of the
/// staff's middle line its note is on. A chord's ties curve away from its middle, and one that would run into another of
/// the chord's heads stays beside its own. Shared by the score and live grand staffs; canvas.js draws the arc.
/// </summary>
internal static class GrandStaffTiePlacement
{
    // A head's ink reaches 0.44 staff space from its centre, so a tip at 0.7 leaves 0.26 of air, and an arc 0.3 to 0.45 high
    // stays inside the space next to a note that sits in one, clear of the line after it.
    private const double TipOffsetInStaffSpaces = 0.7;
    // From a note on a line the next line is a whole staff space away, right where that arc would lie along it and read as
    // a thick piece of the line. Tips just past the line put the whole arc in the space beyond it.
    private const double TipOffsetPastStaffLineInStaffSpaces = 1.1;
    private const double TipOffsetBesideHeadsInStaffSpaces = 0.12;
    // Beside a head in a space, the line half a staff space away is where that arc would lie. This one stays in the head's
    // own space, from a little behind its centre to a little past it.
    private const double TipOffsetBesideHeadsInASpaceInStaffSpaces = -0.2;
    private const double InsetOverHeadInStaffSpaces = 0.2;
    // Half a 1.2 staff space head and 0.2 of air. A stem stands 0.5 from the centre, so it clears that too.
    private const double InsetBesideHeadInStaffSpaces = 0.8;
    // A whole note's head is drawn from where the others start, so only its right side reaches further: 1.035 staff spaces.
    private const double InsetRightOfWholeHeadInStaffSpaces = 1.25;
    // The arc's outer edge at its highest: canvas.js's 0.45 of height and half its 2 px of thickness, which is 0.13 of the
    // 7.5 px staff space of the smallest score canvas, rounded up.
    private const double ArcReachInStaffSpaces = 0.6;
    // A head this close on the tie's side leaves no room for the arc between it and the tie's own head.
    private const double RoomInStaffSpaces = 2;
    // Heads whose onsets are this close in scene X are one chord. Half of what separates two thirty-second notes of a
    // five-measure row, and 25 ms of a live one at 120 BPM, about as unevenly as a chord is played.
    internal const double OnsetTolerance = 0.004;
    private const double StaffLineTolerance = 0.001;

    /// <summary>
    /// The tie from <paramref name="start"/> to <paramref name="end"/>. One of them is null when it is not in this row, and
    /// the tie then runs from or to <paramref name="edgeX"/>. <paramref name="noteheads"/> are all the heads of the row,
    /// whose treble staff stands <paramref name="trebleLift"/> over its usual place.
    /// </summary>
    internal static GrandStaffTie Create(
        GrandStaffTieNotehead? start,
        GrandStaffTieNotehead? end,
        double edgeX,
        bool isActive,
        IReadOnlyList<GrandStaffTieNotehead> noteheads,
        double trebleLift = 0)
    {
        GrandStaffTieNotehead note = start ?? end ??
            throw new ArgumentException("A tie joins at least one notehead.", nameof(start));
        double staffSpace = GrandStaffLayout.GetRenderedStaffSpace(note.Staff);
        GrandStaffTieNotehead[] chord = noteheads
            .Where(other => IsInChordOf(start, other) || IsInChordOf(end, other))
            .ToArray();
        StemDirection direction = GetCurveDirection(start, end, note, chord, trebleLift);
        int sign = direction == StemDirection.Up ? 1 : -1;
        bool hasRoom = !chord.Any(other =>
            (other.Y - note.Y) * sign is var distance &&
            distance > 0 &&
            distance < (RoomInStaffSpaces * staffSpace) - StaffLineTolerance);
        bool HasStaffLineOff(double distanceInStaffSpaces) =>
            GetStaffLineYs(note.Staff, trebleLift).Any(lineY =>
                Math.Abs(lineY - (note.Y + (sign * distanceInStaffSpaces * staffSpace))) <= StaffLineTolerance);
        double tipOffset = (hasRoom, HasStaffLineOff(hasRoom ? 1 : 0.5)) switch
        {
            (true, true) => TipOffsetPastStaffLineInStaffSpaces,
            (true, false) => TipOffsetInStaffSpaces,
            (false, true) => TipOffsetBesideHeadsInASpaceInStaffSpaces,
            (false, false) => TipOffsetBesideHeadsInStaffSpaces,
        };

        // An up stem stands on the right of its head, so it is in the way of a tie that starts there above the head; a down
        // stem stands on the left, in the way of one that arrives there below it.
        double GetInset(GrandStaffTieNotehead? head, StemDirection stemInTheWay, double insetBesideHead) =>
            head is null
                ? 0
                : !hasRoom || (direction == stemInTheWay && HasStemPast(head.Value, direction, noteheads))
                    ? insetBesideHead
                    : InsetOverHeadInStaffSpaces;

        return new GrandStaffTie(
            start?.X ?? edgeX,
            note.Y,
            end?.X ?? edgeX,
            end?.Y ?? note.Y,
            direction,
            isActive,
            tipOffset,
            GetInset(
                start,
                StemDirection.Up,
                start is { IsWhole: true } ? InsetRightOfWholeHeadInStaffSpaces : InsetBesideHeadInStaffSpaces),
            GetInset(end, StemDirection.Down, InsetBesideHeadInStaffSpaces));
    }

    /// <summary>How far, at most, the tie's ink reaches from its noteheads' centres on the side it curves to.</summary>
    internal static double GetReachInStaffSpaces(GrandStaffTie tie) => tie.TipOffsetInStaffSpaces + ArcReachInStaffSpaces;

    private static StemDirection GetCurveDirection(
        GrandStaffTieNotehead? start,
        GrandStaffTieNotehead? end,
        GrandStaffTieNotehead note,
        IReadOnlyList<GrandStaffTieNotehead> chord,
        double trebleLift)
    {
        int notesAboveLessBelow = chord.Sum(other => Math.Sign(other.Y - note.Y));
        if (notesAboveLessBelow != 0)
        {
            return notesAboveLessBelow < 0 ? StemDirection.Up : StemDirection.Down;
        }

        bool isSingleNote = chord.All(other => other.Y == note.Y);
        if (isSingleNote && start is { StemEndY: not null } first && end is { StemEndY: not null } second &&
            first.StemDirection == second.StemDirection)
        {
            return first.StemDirection == StemDirection.Up ? StemDirection.Down : StemDirection.Up;
        }

        double middleLineY = GetStaffLineYs(note.Staff, trebleLift).Average();
        return note.Y < middleLineY - StaffLineTolerance ? StemDirection.Down : StemDirection.Up;
    }

    private static bool IsInChordOf(GrandStaffTieNotehead? head, GrandStaffTieNotehead other) =>
        head is { } note && other.Staff == note.Staff && Math.Abs(other.OnsetX - note.OnsetX) <= OnsetTolerance;

    private static bool HasStemPast(
        GrandStaffTieNotehead head,
        StemDirection direction,
        IReadOnlyList<GrandStaffTieNotehead> noteheads) =>
        noteheads.Any(other =>
            IsInChordOf(head, other) &&
            other.StemDirection == direction &&
            other.StemEndY is { } stemEndY &&
            (direction == StemDirection.Up
                ? other.Y <= head.Y && stemEndY > head.Y
                : other.Y >= head.Y && stemEndY < head.Y));

    private static IEnumerable<double> GetStaffLineYs(Staff staff, double trebleLift) =>
        (staff == Staff.Treble ? GrandStaffLayout.TrebleLineYs : GrandStaffLayout.BassLineYs)
            .Select(y => GrandStaffLayout.SeparateStaffY(y, staff, trebleLift));
}
