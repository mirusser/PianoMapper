using PianoMapper.Music;
using PianoMapper.Rendering;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// Gives the chords of a live row that have neighbouring notes the look they have in a score: one column with one stem, and
/// the heads of each 2nd on either side of it. The keys of a chord come one by one, so a chord is what was pressed almost at
/// once and sounded together. Every other note stays exactly where it was played.
/// </summary>
internal static class GrandStaffLiveChordPlacement
{
    // As far apart as a beginner's fingers land. Two sixteenths at 120 BPM are 125 ms apart.
    private static readonly TimeSpan longestSpread = TimeSpan.FromMilliseconds(80);

    /// <summary>Places the chords among <paramref name="heads"/> and returns how canvas.js has to move their displaced heads.</summary>
    internal static GrandStaffHeadShift[] Place(GrandStaffLiveHead[] heads, Tempo tempo)
    {
        List<(int[] Chord, int[] Measure)>? chords = null;
        double longestSpreadInBeats = GetLongestSpreadInBeats(tempo);
        foreach (var measure in Enumerable.Range(0, heads.Length).GroupBy(index => (heads[index].Staff, heads[index].MeasureStartX)))
        {
            int[] measureHeads = [.. measure.OrderBy(index => heads[index].Segment.StartBeat)];
            var chord = new List<int>();
            foreach (int index in measureHeads)
            {
                if (chord.Count > 0 && !IsPressedWith(heads[chord[0]], heads[index], longestSpreadInBeats))
                {
                    AddIfItHasSeconds(chord, measureHeads);
                    chord.Clear();
                }

                chord.Add(index);
            }

            AddIfItHasSeconds(chord, measureHeads);
        }

        if (chords is null)
        {
            return [];
        }

        foreach (var (chord, measure) in chords)
        {
            PlaceChord(heads, chord, measure);
        }

        var shifts = new Dictionary<double, GrandStaffHeadShift>();
        foreach (var (chord, measure) in chords)
        {
            var (_, distanceInStaffSpaces) = GetSecondDisplacement(heads, chord);
            GrandStaffLiveHead anchor = heads[chord[0]];
            double leftLimit = GetNeighbourX(heads, measure, anchor, -1) ?? anchor.MeasureStartX;
            double rightLimit = GetNeighbourX(heads, measure, anchor, 1) ?? anchor.MeasureEndX;
            foreach (GrandStaffLiveHead head in chord.Select(index => heads[index]).Where(head => head.X != head.ColumnX))
            {
                int side = Math.Sign(head.X - head.ColumnX);
                shifts.TryAdd(head.X, new GrandStaffHeadShift(
                    head.X,
                    head.ColumnX,
                    side * distanceInStaffSpaces,
                    side < 0 ? leftLimit : rightLimit)
                {
                    ColumnLimitX = side < 0 ? rightLimit : leftLimit,
                });
            }
        }

        return [.. shifts.Values];

        void AddIfItHasSeconds(List<int> chord, int[] measure)
        {
            if (chord.Count > 1 && GrandStaffSceneBuilder.FindDisplacedSeconds([.. GetOffsets(heads, chord)]).Contains(true))
            {
                (chords ??= []).Add(([.. chord], measure));
            }
        }
    }

    internal static double GetLongestSpreadInBeats(Tempo tempo) => MusicalTime.DurationToBeats(longestSpread, tempo);

    internal static bool IsPressedWith(GrandStaffLiveHead first, GrandStaffLiveHead head, double longestSpreadInBeats) =>
        head.Segment.StartBeat - first.Segment.StartBeat <= longestSpreadInBeats &&
        head.Note.StartTime < (first.Note.ReleaseTime ?? TimeSpan.MaxValue);

    // The places of a chord's notes on the staff, from its lowest.
    private static IEnumerable<int> GetOffsets(GrandStaffLiveHead[] heads, IEnumerable<int> chord) =>
        chord.Select(index => heads[index].Segment.Position.DiatonicPosition.DiatonicOffset).Distinct().Order();

    private static (double X, double InStaffSpaces) GetSecondDisplacement(GrandStaffLiveHead[] heads, int[] chord) =>
        GrandStaffSceneBuilder.GetSecondDisplacement(
            chord.Any(index => heads[index].IsWhole), chord.Any(index => !heads[index].IsFilled));

    private static void PlaceChord(GrandStaffLiveHead[] heads, int[] chord, int[] measure)
    {
        Staff staff = heads[chord[0]].Staff;
        StemDirection direction = GrandStaffSceneBuilder.GetChordStemDirection(
            chord.Select(index => heads[index].Segment.Position.Y), staff);
        int side = direction == StemDirection.Up ? 1 : -1;
        int[] offsets = [.. GetOffsets(heads, chord)];
        if (direction == StemDirection.Down)
        {
            Array.Reverse(offsets);
        }

        bool[] displaced = GrandStaffSceneBuilder.FindDisplacedSeconds(offsets);
        bool IsDisplaced(int index) =>
            displaced[Array.IndexOf(offsets, heads[index].Segment.Position.DiatonicPosition.DiatonicOffset)];
        // A note that needs the stem has to stand at it, also when a whole note under it was held on.
        if (!chord.Any(index => heads[index].IsActive) &&
            chord.Any(index => heads[index].StemEndY is not null) &&
            chord.All(index => heads[index].StemEndY is null || IsDisplaced(index)))
        {
            displaced = Array.ConvertAll(displaced, isDisplaced => !isDisplaced);
        }

        double columnX = heads[chord[0]].X;
        foreach (int index in chord)
        {
            heads[index] = heads[index] with { ColumnX = columnX };
        }

        double requested = GetSecondDisplacement(heads, chord).X;
        double displacement = GetNeighbourX(heads, measure, heads[chord[0]], side) is { } neighbourX
            ? Math.Clamp(Math.Abs(neighbourX - columnX) - GrandStaffSceneBuilder.MinimumOnsetClearance, 0, requested)
            : requested;

        // The stem starts at the head farthest from its end, and says the value of the longest note.
        int[] atTheStem = [.. chord.Where(index => heads[index].StemEndY is not null && !IsDisplaced(index))];
        int? owner = atTheStem.Length == 0 ? null : atTheStem.MinBy(index => side * heads[index].Y);
        double stemEndY = GrandStaffLayout.GetUsualStemEndY(side * chord.Max(index => side * heads[index].Y), staff, direction);
        int flagCount = atTheStem.Select(index => heads[index].FlagCount).DefaultIfEmpty().Min();
        foreach (int index in chord)
        {
            heads[index] = heads[index] with
            {
                X = IsDisplaced(index) ? columnX + (side * displacement) : columnX,
                StemDirection = direction,
                StemEndY = index == owner ? stemEndY : null,
                FlagCount = index == owner ? flagCount : 0,
            };
        }
    }

    // The nearest column in the measure on one side of a head's own.
    private static double? GetNeighbourX(GrandStaffLiveHead[] heads, int[] measure, GrandStaffLiveHead head, int side)
    {
        // Measure heads are ordered by onset. Collapsing a chord to its first column
        // preserves that order, including multiple columns clamped to a measure edge.
        int first = 0;
        int end = measure.Length;
        while (first < end)
        {
            int middle = first + (end - first) / 2;
            double column = heads[measure[middle]].ColumnX;
            if (column < head.ColumnX || (side > 0 && column == head.ColumnX))
            {
                first = middle + 1;
            }
            else
            {
                end = middle;
            }
        }

        int neighbor = side > 0 ? first : first - 1;
        return neighbor >= 0 && neighbor < measure.Length ? heads[measure[neighbor]].ColumnX : null;
    }
}
