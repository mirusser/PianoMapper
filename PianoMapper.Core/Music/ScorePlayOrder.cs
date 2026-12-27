using System.Globalization;

namespace PianoMapper.Music;

/// <summary>
/// The order a score's measures are played in when its repeat signs, endings and jumps (<see cref="ScoreJumps"/>) are followed.
/// The signs decide the structure and the ending numbers only refine it, because numbers are what recognition gets wrong.
/// </summary>
public static class ScorePlayOrder
{
    /// <summary>How often a section is played at most, so a file cannot ask for a million passes.</summary>
    public const int MaximumPassCount = 16;

    /// <summary>How many D.C. and D.S. are followed at most.</summary>
    public const int MaximumJumpCount = 16;

    /// <summary>
    /// The written measure indexes from <paramref name="firstMeasure"/> to <paramref name="lastMeasure"/> in the order they are
    /// played. A section repeats only when all of it, up to its last backward repeat, is in that range, and a D.C. or D.S. is
    /// followed only when it, the measure it goes back to and the coda it leads to are.
    /// </summary>
    /// <remarks>
    /// Each D.C. and D.S. is taken once, after the repeats of the measure it stands in. The music it goes back to is then played
    /// without its repeats, as on their last pass, unless the words ask for them; the coda is new, so its repeats count.
    /// </remarks>
    public static IReadOnlyList<int> Create(Score score, int firstMeasure, int lastMeasure)
    {
        ArgumentNullException.ThrowIfNull(score);
        ArgumentOutOfRangeException.ThrowIfNegative(firstMeasure);
        ArgumentOutOfRangeException.ThrowIfLessThan(lastMeasure, firstMeasure);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(lastMeasure, score.Measures.Count);

        Section[] sections =
        [
            .. FindSections(score).Where(section => section.First >= firstMeasure && section.Last <= lastMeasure),
        ];
        bool IsSelected(int measure) => measure >= firstMeasure && measure <= lastMeasure;
        ScoreJumps jumps = ScoreJumps.Find(score);
        Dictionary<int, int> openToCodas = jumps.CodasByToCoda.Where(pair => IsSelected(pair.Key)).ToDictionary();
        bool areCodasSelected = openToCodas.Values.All(IsSelected);
        List<ScoreJump> waiting =
        [
            .. jumps.Returns
                .Where(jump => IsSelected(jump.Measure) && IsSelected(jump.Target) && (!jump.GoesToCoda || areCodasSelected))
                .Take(MaximumJumpCount),
        ];
        var order = new List<int>(lastMeasure - firstMeasure + 1);
        List<int> leg = CreateLeg(sections, firstMeasure, lastMeasure, takesRepeats: true, isStop: _ => false);
        ScoreJump? jump = null;
        bool isInCoda = false;
        var closedEnding = new HashSet<int>();
        while (AddLeg() is { } start)
        {
            leg = CreateLeg(
                sections,
                start,
                lastMeasure,
                takesRepeats: isInCoda || jump!.TakesRepeats,
                isStop: measure => EndsAt(measure) || LeavesAt(measure));
            leg.RemoveAll(closedEnding.Contains);
        }

        return order;

        bool EndsAt(int measure) => jump is not null && (isInCoda || jump.GoesToFine) && jumps.Fines.Contains(measure);

        bool LeavesAt(int measure) => jump is { GoesToCoda: true } && !isInCoda && openToCodas.ContainsKey(measure);

        // Plays the leg up to the first mark that acts on it. Returns where that leads, or null at the end of the piece.
        int? AddLeg()
        {
            var lastVisits = new Dictionary<int, int>();
            for (int index = 0; index < leg.Count; index++)
            {
                lastVisits[leg[index]] = index;
            }

            for (int index = 0; index < leg.Count; index++)
            {
                int measure = leg[index];
                order.Add(measure);
                if (lastVisits[measure] != index)
                {
                    continue;
                }

                if (EndsAt(measure))
                {
                    return null;
                }

                if (LeavesAt(measure))
                {
                    isInCoda = true;
                    openToCodas.Remove(measure, out int coda);
                    return coda;
                }

                if (waiting.Find(candidate => candidate.Measure == measure) is { } found)
                {
                    waiting.Remove(found);
                    jump = found;
                    isInCoda = false;
                    closedEnding.UnionWith(GetEndingClosedBy(score, measure));
                    return found.Target;
                }
            }

            return null;
        }
    }

    /// <summary>
    /// The measures of the ending that a D.C. or D.S. at its end closes, when another ending follows it: the next time that
    /// other one is played, as after a repeat sign.
    /// </summary>
    private static IEnumerable<int> GetEndingClosedBy(Score score, int measure)
    {
        IReadOnlyList<ScoreEndingBracket> brackets = ScoreEndingBracket.Find(score);
        return brackets.FirstOrDefault(bracket => bracket.LastMeasure == measure) is { } ending &&
            brackets.Any(bracket => bracket.FirstMeasure == measure + 1)
                ? Enumerable.Range(ending.FirstMeasure, ending.LastMeasure - ending.FirstMeasure + 1)
                : [];
    }

    /// <summary>The measures from <paramref name="start"/> on, as if nothing jumped.</summary>
    /// <param name="isStop">Whether a mark that is looked for ends a measure.</param>
    private static List<int> CreateLeg(
        IReadOnlyList<Section> sections,
        int start,
        int lastMeasure,
        bool takesRepeats,
        Func<int, bool> isStop)
    {
        var leg = new List<int>();
        int next = start;
        foreach (Section section in sections.Where(section => section.Last >= start))
        {
            AddMeasures(leg, next, section.First - 1);
            if (takesRepeats && section.First >= start)
            {
                AddPasses(leg, section);
            }
            else
            {
                AddLastPass(leg, section, Math.Max(start, section.First), isStop);
            }

            next = section.Last + 1;
        }

        AddMeasures(leg, next, lastMeasure);
        return leg;
    }

    /// <summary>
    /// A section once, from <paramref name="start"/> on: with the ending that start or a mark that is looked for lies in, else
    /// with the last one.
    /// </summary>
    private static void AddLastPass(List<int> order, Section section, int start, Func<int, bool> isStop)
    {
        AddMeasures(order, start, GetBodyLast(section));
        Ending? ending = section.Endings.FirstOrDefault(candidate => candidate.First <= start && start <= candidate.Last) ??
            section.Endings.FirstOrDefault(candidate => candidate.Last <= section.Last &&
                Enumerable.Range(candidate.First, candidate.Last - candidate.First + 1).Any(isStop)) ??
            GetEnding(section, section.PassCount);
        if (ending is not null)
        {
            AddMeasures(order, Math.Max(start, ending.First), ending.Last);
        }
    }

    private static int GetBodyLast(Section section) =>
        section.Endings.Count == 0 ? section.Last : section.Endings[0].First - 1;

    private static void AddPasses(List<int> order, Section section)
    {
        int bodyLast = GetBodyLast(section);
        for (int pass = 1; pass <= section.PassCount; pass++)
        {
            AddMeasures(order, section.First, bodyLast);
            if (GetEnding(section, pass) is { } ending)
            {
                AddMeasures(order, ending.First, ending.Last);
            }
        }
    }

    /// <summary>The ending a pass plays before it goes back, or null when it goes on after the section.</summary>
    private static Ending? GetEnding(Section section, int pass)
    {
        if (pass == section.PassCount)
        {
            return section.Endings.Count > 1 && section.Endings[^1].Last <= section.Last ? section.Endings[^1] : null;
        }

        int passesBefore = 0;
        foreach (Ending ending in section.Endings)
        {
            passesBefore += ending.PassCount;
            if (pass <= passesBefore)
            {
                return ending;
            }
        }

        // One ending and more passes than its numbers name: it is played on every pass but the last.
        return section.Endings.Count == 0 ? null : section.Endings[0];
    }

    private static List<Section> FindSections(Score score)
    {
        Dictionary<int, ScoreEndingBracket> brackets = ScoreEndingBracket.Find(score).ToDictionary(bracket => bracket.FirstMeasure);
        var sections = new List<Section>();
        int first = 0;
        int? firstEnding = null;
        for (int measure = 0; measure < score.Measures.Count; measure++)
        {
            if (score.Measures[measure].LeftBarline?.Repeat == ScoreRepeatDirection.Forward)
            {
                first = measure;
                firstEnding = null;
            }

            if (brackets.ContainsKey(measure))
            {
                firstEnding = measure;
            }

            if (!HasBackwardRepeat(score, measure))
            {
                continue;
            }

            Section section = CreateSection(score, brackets, first, firstEnding, measure);
            sections.Add(section);
            measure = section.Last;
            first = section.Last + 1;
            firstEnding = null;
            // An ending belongs to one section only: the final ending is not the first ending of the next section.
            foreach (Ending ending in section.Endings)
            {
                brackets.Remove(ending.First);
            }
        }

        return sections;
    }

    private static Section CreateSection(
        Score score,
        Dictionary<int, ScoreEndingBracket> brackets,
        int first,
        int? firstEnding,
        int last)
    {
        int repeatTimes = score.Measures[last].RightBarline!.RepeatTimes;
        if (firstEnding is not { } firstEndingMeasure)
        {
            return new Section(first, last, [], Math.Clamp(repeatTimes, 1, MaximumPassCount));
        }

        // The first ending reaches to the backward repeat, even if its printed bracket is shorter.
        var group = new List<ScoreEndingBracket> { brackets[firstEndingMeasure] with { LastMeasure = last } };
        while (brackets.TryGetValue(group[^1].LastMeasure + 1, out ScoreEndingBracket? next) &&
            HasBackwardRepeat(score, group[^1].LastMeasure) &&
            score.Measures[next.FirstMeasure].LeftBarline?.Repeat != ScoreRepeatDirection.Forward)
        {
            group.Add(next);
        }

        int lastRepeat = group.Last(bracket => HasBackwardRepeat(score, bracket.LastMeasure)).LastMeasure;
        int[] passCounts = GetPassCounts(score, group);
        Ending[] endings =
            [.. group.Select((bracket, index) => new Ending(bracket.FirstMeasure, bracket.LastMeasure, passCounts[index]))];
        int passCount = passCounts.Sum();
        if (endings.Length == 1)
        {
            passCount = Math.Max(repeatTimes, passCount + 1);
        }
        else if (endings[^1].Last > lastRepeat)
        {
            // Nothing leads back out of an ending without a repeat sign, so its first pass is the last one.
            passCount -= endings[^1].PassCount - 1;
        }

        return new Section(first, lastRepeat, endings, Math.Min(passCount, MaximumPassCount));
    }

    /// <summary>
    /// How many passes each ending of a group is played on: what their numbers say if these are exactly 1, 2, 3 and so on in
    /// order, otherwise one each.
    /// </summary>
    private static int[] GetPassCounts(Score score, IReadOnlyList<ScoreEndingBracket> group)
    {
        int[][] numbers = [.. group.Select(bracket => GetNumbers(score, bracket))];
        int[] allNumbers = [.. numbers.SelectMany(list => list)];
        bool areConsistent = numbers.All(list => list.Length > 0) &&
            allNumbers.SequenceEqual(Enumerable.Range(1, allNumbers.Length));
        return [.. numbers.Select(list => areConsistent ? list.Length : 1)];
    }

    // What is not a number becomes 0, which no consistent numbering has.
    private static int[] GetNumbers(Score score, ScoreEndingBracket bracket) =>
        [.. score.Measures[bracket.FirstMeasure].LeftBarline!.Ending!.Numbers
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(text => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : 0)];

    private static bool HasBackwardRepeat(Score score, int measure) =>
        score.Measures[measure].RightBarline?.Repeat == ScoreRepeatDirection.Backward;

    private static void AddMeasures(List<int> order, int first, int last)
    {
        for (int measure = first; measure <= last; measure++)
        {
            order.Add(measure);
        }
    }

    /// <summary>The measures of a repeated section, up to its last backward repeat.</summary>
    private sealed record Section(int First, int Last, IReadOnlyList<Ending> Endings, int PassCount);

    private sealed record Ending(int First, int Last, int PassCount);
}
