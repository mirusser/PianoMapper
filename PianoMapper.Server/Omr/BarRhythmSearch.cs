namespace PianoMapper.Server.Omr;

/// <summary>
/// Looks for the rhythm a bar was printed with when the one Audiveris read does not add up: the one that changes the fewest
/// of the read symbols, and in which the bar is full and what is printed above each other starts together.
/// </summary>
internal sealed class BarRhythmSearch
{
    /// <summary>Chords this close, in tenths of a staff space, are printed above each other.</summary>
    private const double ColumnWidth = 8;

    // Costs count in quarters of a misread symbol: a dot, a note value read twice or half as long, or a beam.
    internal const int SymbolCost = 4;

    /// <summary>A voice that starts or stops inside the bar, which is common but easily explains away a misread symbol.</summary>
    internal const int VoiceChangeCost = 3;

    /// <summary>A voice that pauses without a rest.</summary>
    private const int GapCost = 5;

    /// <summary>A rhythm further from what was read is a guess.</summary>
    private const int MaximumRepairCost = 13;

    // Engravers space notes by roughly this power of how long they last.
    private const double SpacingExponent = 0.6;

    /// <summary>How much more evenly spaced the best of several equally cheap rhythms must be to be trusted.</summary>
    private const double ClearSpacingLead = 0.03;

    /// <summary>Ten times what the densest test score needs, and a fraction of a second.</summary>
    private const int MaximumSteps = 200_000;

    /// <summary>How many of the next note ends the next column can start at.</summary>
    private const int MaximumNextStarts = 3;

    private const int MaximumDots = 2;

    private readonly IReadOnlyList<BarChord> chords;
    private readonly BarRhythm rhythm;
    private readonly int[][] columns;
    private readonly Dictionary<int, int> beamSizes;
    private readonly Dictionary<int, BeamProgress> beams = [];
    private readonly ChordRhythm[] current;
    private readonly List<ChordRhythm[]> cheapest = [];
    private int lowestCost;
    private int steps;

    private BarRhythmSearch(IReadOnlyList<BarChord> chords, BarRhythm rhythm, int maximumCost)
    {
        this.chords = chords;
        this.rhythm = rhythm;
        lowestCost = maximumCost;
        current = [.. chords.Select(chord => chord.Written with { Onset = 0 })];
        columns = GetColumns(chords);
        beamSizes = chords.Where(chord => chord.BeamGroup is not null).CountBy(chord => chord.BeamGroup!.Value).ToDictionary();
    }

    /// <returns>
    /// The rhythm, one entry per chord, that repairs the bar; null when nothing fits or several rhythms fit equally well.
    /// </returns>
    internal static ChordRhythm[]? FindRepair(IReadOnlyList<BarChord> chords, BarRhythm rhythm)
    {
        var ranked = FindCheapest(chords, rhythm, MaximumRepairCost)
            .Select(found => (Rhythm: found, Unevenness: GetSpacingUnevenness(chords, found, rhythm)))
            .OrderBy(candidate => candidate.Unevenness)
            .Take(2)
            .ToArray();
        return ranked.Length == 0 || (ranked.Length == 2 && ranked[1].Unevenness - ranked[0].Unevenness < ClearSpacingLead)
            ? null
            : ranked[0].Rhythm;
    }

    /// <returns>
    /// Every rhythm with the lowest cost, one entry per chord; none when all cost more than
    /// <paramref name="maximumCost"/> or the search takes too long.
    /// </returns>
    internal static IReadOnlyList<ChordRhythm[]> FindCheapest(IReadOnlyList<BarChord> chords, BarRhythm rhythm, int maximumCost)
    {
        var search = new BarRhythmSearch(chords, rhythm, maximumCost);
        if (search.columns.Length > 0)
        {
            search.EnterColumn(0, 0, [], 0);
        }

        return search.steps > MaximumSteps ? [] : search.cheapest;
    }

    /// <summary>How unevenly the rhythm is printed: longer notes should have more room after them, in one proportion.</summary>
    private static double GetSpacingUnevenness(IReadOnlyList<BarChord> chords, ChordRhythm[] found, BarRhythm rhythm)
    {
        (long Onset, double X)[] starts = [.. chords.Zip(found)
            .Where(pair => !pair.First.FillsBar)
            .GroupBy(pair => pair.Second.Onset, pair => pair.First.X!.Value)
            .Select(column => (column.Key, column.Min()))
            .OrderBy(start => start.Key)];
        double[] proportions = [.. starts.Zip(starts.Skip(1), (start, next) =>
            Math.Log(Math.Max(next.X - start.X, 1)) -
            (SpacingExponent * Math.Log((double)(next.Onset - start.Onset) / rhythm.TicksPerQuarter)))];
        if (proportions.Length < 2)
        {
            return 0;
        }

        double mean = proportions.Average();
        return Math.Sqrt(proportions.Average(proportion => Math.Pow(proportion - mean, 2)));
    }

    private static int[][] GetColumns(IReadOnlyList<BarChord> chords)
    {
        var columns = new List<List<int>>();
        foreach (int index in Enumerable.Range(0, chords.Count).Where(index => !chords[index].FillsBar).OrderBy(index => chords[index].X))
        {
            if (columns.Count > 0 && chords[index].X - chords[columns[^1][0]].X <= ColumnWidth)
            {
                columns[^1].Add(index);
            }
            else
            {
                columns.Add([index]);
            }
        }

        return [.. columns.Select(column => column.ToArray())];
    }

    /// <param name="before">What sounded when the column before this one started.</param>
    private void EnterColumn(int column, long time, List<SoundingChord> before, int cost)
    {
        var sounding = new List<SoundingChord>();
        foreach (var staff in before.GroupBy(chord => chord.Staff))
        {
            int starting = columns[column].Count(index => chords[index].Staff == staff.Key);
            int ended = staff.Count(chord => chord.End <= time);
            int endedEarlier = staff.Count(chord => chord.End < time);
            if (starting == 0 && ended == staff.Count())
            {
                // The staff would fall silent without a rest.
                return;
            }

            cost += (Math.Abs(starting - ended) * VoiceChangeCost) + (Math.Min(starting, endedEarlier) * GapCost);
            sounding.AddRange(staff.Where(chord => chord.End > time));
        }

        if (column > 0)
        {
            // A staff with nothing in it so far.
            cost += columns[column].Count(index => before.All(chord => chord.Staff != chords[index].Staff)) * VoiceChangeCost;
        }

        PlaceChords(column, 0, time, sounding, cost);
    }

    private void PlaceChords(int column, int position, long time, List<SoundingChord> sounding, int cost)
    {
        if (cost > lowestCost || ++steps > MaximumSteps)
        {
            return;
        }

        if (position == columns[column].Length)
        {
            LeaveColumn(column, sounding, cost);
            return;
        }

        int index = columns[column][position];
        BarChord chord = chords[index];
        BeamProgress beam = chord.BeamGroup is { } group ? beams.GetValueOrDefault(group) : default;
        if (beam.End > time)
        {
            // Notes under one beam follow each other.
            return;
        }

        foreach (var (ratio, ratioCost) in GetRatios(chord, beam))
        {
            foreach (var (value, symbolCost) in GetValues(chord, beam))
            {
                var placed = value with { Onset = time, ActualNotes = ratio.ActualNotes, NormalNotes = ratio.NormalNotes };
                long end = time + rhythm.GetLength(placed);
                if (end > rhythm.Length || (ratioCost > 0 && symbolCost > 0))
                {
                    continue;
                }

                current[index] = placed;
                sounding.Add(new SoundingChord(chord.Staff, end));
                SetBeam(chord, new BeamProgress(ratio, end, value.TypeIndex - chord.Written.TypeIndex));
                PlaceChords(column, position + 1, time, sounding, cost + ratioCost + symbolCost);
                SetBeam(chord, beam);
                sounding.RemoveAt(sounding.Count - 1);
            }
        }
    }

    private void SetBeam(BarChord chord, BeamProgress progress)
    {
        if (chord.BeamGroup is { } group)
        {
            beams[group] = progress;
        }
    }

    private void LeaveColumn(int column, List<SoundingChord> sounding, int cost)
    {
        if (column < columns.Length - 1)
        {
            // The next column starts where a chord ends.
            foreach (long end in sounding.Select(chord => chord.End).Distinct().Order().Take(MaximumNextStarts))
            {
                if (end < rhythm.Length)
                {
                    EnterColumn(column + 1, end, sounding, cost);
                }
            }

            return;
        }

        cost += sounding.Count(chord => chord.End < rhythm.Length) * VoiceChangeCost;
        if (cost > lowestCost || sounding.GroupBy(chord => chord.Staff).Any(staff => staff.Max(chord => chord.End) != rhythm.Length))
        {
            return;
        }

        if (cost < lowestCost)
        {
            lowestCost = cost;
            cheapest.Clear();
        }

        cheapest.Add([.. current]);
    }

    /// <summary>
    /// The tuplets the chord can be in. A beam is in one as a whole: five, seven or nine under a beam are nearly always a
    /// tuplet, six often are, and three can be one whose number was not read.
    /// </summary>
    private IEnumerable<(ChordRhythm Ratio, int Cost)> GetRatios(BarChord chord, BeamProgress beam)
    {
        ChordRhythm written = chord.Written;
        yield return (beam.Ratio ?? written, 0);
        if (chord.BeamGroup is not { } group || beam.Ratio is not null || written.IsTuplet)
        {
            yield break;
        }

        (int Actual, int Normal, int Cost)[] tuplets = beamSizes[group] switch
        {
            3 => [(3, 2, SymbolCost)],
            5 => [(5, 4, 1)],
            6 => [(6, 4, 2)],
            7 => [(7, 4, 1), (7, 8, 1)],
            9 => [(9, 8, 1)],
            _ => [],
        };
        foreach (var (actual, normal, cost) in tuplets)
        {
            yield return (written with { ActualNotes = actual, NormalNotes = normal }, cost);
        }
    }

    private static IEnumerable<(ChordRhythm Value, int Cost)> GetValues(BarChord chord, BeamProgress beam)
    {
        ChordRhythm written = chord.Written;
        int[] shifts = chord.BeamGroup is null ? [0, 1, -1] : [0, 1, 2, -1];
        int longest = chord.BeamGroup is null ? 0 : BarRhythm.EighthTypeIndex;
        foreach (int shift in shifts.Where(shift => written.TypeIndex + shift >= longest && written.TypeIndex + shift < BarRhythm.Types.Length))
        {
            // A beam missed, or read where there is none, is one symbol however many notes it joins.
            int symbols = Math.Max(0, shift - Math.Max(0, beam.AddedBeams)) + Math.Max(0, -shift - Math.Max(0, -beam.AddedBeams));
            yield return (written with { TypeIndex = written.TypeIndex + shift }, symbols * SymbolCost);
        }

        if (written.Dots > 0)
        {
            yield return (written with { Dots = written.Dots - 1 }, SymbolCost);
        }

        // Nobody prints a dotted 128th.
        if (written.Dots < MaximumDots && written.TypeIndex < BarRhythm.Types.Length - 1)
        {
            yield return (written with { Dots = written.Dots + 1 }, SymbolCost);
        }
    }

    /// <param name="End">When the chord ends, in ticks.</param>
    private readonly record struct SoundingChord(int Staff, long End);

    /// <summary>How far the search is with the notes under one beam.</summary>
    /// <param name="Ratio">The tuplet chosen for the whole beam, or null before its first chord.</param>
    /// <param name="End">When its last placed chord ends, in ticks.</param>
    /// <param name="AddedBeams">How many more beams than read that chord got; negative for fewer.</param>
    private readonly record struct BeamProgress(ChordRhythm? Ratio, long End, int AddedBeams);
}
