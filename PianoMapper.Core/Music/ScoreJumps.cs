using System.Collections.Frozen;

namespace PianoMapper.Music;

/// <summary>
/// Where a score's playing order jumps: its D.C. and D.S., and the Fine, To Coda and coda they lead to. Read from the printed
/// words and signs and from what the file says for playback, which goes first where both speak. A jump is taken at the end of
/// the measure it stands in, and a segno or coda stands for the start of its measure.
/// </summary>
public sealed class ScoreJumps
{
    private const double BeatComparisonTolerance = 1e-9;

    private static readonly FrozenDictionary<ScoreDirectionKind, ScoreJumpKind> PlaybackKinds =
        new Dictionary<ScoreDirectionKind, ScoreJumpKind>
        {
            [ScoreDirectionKind.PlaybackDaCapo] = ScoreJumpKind.DaCapo,
            [ScoreDirectionKind.PlaybackDalSegno] = ScoreJumpKind.DalSegno,
            [ScoreDirectionKind.PlaybackToCoda] = ScoreJumpKind.ToCoda,
            [ScoreDirectionKind.PlaybackFine] = ScoreJumpKind.Fine,
            [ScoreDirectionKind.PlaybackSegno] = ScoreJumpKind.Segno,
            [ScoreDirectionKind.PlaybackCoda] = ScoreJumpKind.Coda,
        }.ToFrozenDictionary();

    private ScoreJumps(
        IReadOnlyList<ScoreJump> returns,
        IReadOnlyDictionary<int, int> codasByToCoda,
        IReadOnlySet<int> fines,
        IReadOnlyList<ScoreJumpMark> marks,
        int incompleteCount)
    {
        Returns = returns;
        CodasByToCoda = codasByToCoda;
        Fines = fines;
        Marks = marks;
        IncompleteCount = incompleteCount;
    }

    /// <summary>The jumps back, in written order. Without one no other mark means anything, and all of this is empty.</summary>
    public IReadOnlyList<ScoreJump> Returns { get; }

    /// <summary>For each measure that ends with a To Coda, the measure its coda starts at.</summary>
    public IReadOnlyDictionary<int, int> CodasByToCoda { get; }

    /// <summary>The measures that end with a Fine.</summary>
    public IReadOnlySet<int> Fines { get; }

    /// <summary>Every mark these jumps are made of, for moving them to other barlines.</summary>
    internal IReadOnlyList<ScoreJumpMark> Marks { get; }

    /// <summary>How many D.C. and D.S. name a mark that the score does not have: a segno, a Fine or a coda.</summary>
    public int IncompleteCount { get; }

    public static ScoreJumps Find(Score score)
    {
        ArgumentNullException.ThrowIfNull(score);

        List<Mark> marks = ReadMarks(score);
        var fines = marks.Where(mark => mark.Kind == ScoreJumpKind.Fine).Select(mark => mark.Measure).ToFrozenSet();
        (FrozenDictionary<int, int> codasByToCoda, HashSet<Mark> signsToLeaveAt) = PairCodas(marks, score.Measures.Count);

        var found = new List<(int Measure, int Target, ScoreJumpInstruction Words)>();
        int incompleteCount = 0;
        foreach (IGrouping<int, Mark> group in marks.Where(mark => mark.IsReturn).GroupBy(mark => mark.Measure))
        {
            Mark source = group.FirstOrDefault(mark => mark.Name is not null) ?? group.First();
            ScoreJumpInstruction words = (group.FirstOrDefault(mark => mark.Name is null) ?? source).Instruction;
            int? target = source.Kind == ScoreJumpKind.DaCapo ? 0 : FindSegno(marks, source);
            if (target is null ||
                (words.Destination == ScoreJumpKind.Fine && fines.Count == 0) ||
                (words.Destination == ScoreJumpKind.ToCoda && codasByToCoda.Count == 0))
            {
                incompleteCount++;
            }

            if (target is { } first)
            {
                found.Add((group.Key, first, words));
            }
        }

        if (found.Count == 0)
        {
            return new ScoreJumps([], FrozenDictionary<int, int>.Empty, FrozenSet<int>.Empty, [], incompleteCount);
        }

        // One that names no end stops at whatever it meets first, unless that belongs to another one that names it.
        bool GoesTo(ScoreJumpInstruction words, ScoreJumpKind end) =>
            words.Destination == end || (words.Destination is null && !found.Exists(jump => jump.Words.Destination == end));
        ScoreJump[] returns =
        [
            .. found.Select(jump => new ScoreJump(
                jump.Measure,
                jump.Target,
                GoesTo(jump.Words, ScoreJumpKind.Fine),
                GoesTo(jump.Words, ScoreJumpKind.ToCoda),
                jump.Words.TakesRepeats)),
        ];
        ScoreJumpMark[] jumpMarks =
        [
            .. marks.Select(mark => mark.IsSign
                ? new ScoreJumpMark(mark.Directions, signsToLeaveAt.Contains(mark) ? mark.End + 1 : mark.Start, EndsMeasure: false)
                : new ScoreJumpMark(mark.Directions, mark.Measure + 1, EndsMeasure: true)),
        ];
        return new ScoreJumps(returns, codasByToCoda, fines, jumpMarks, incompleteCount);
    }

    /// <summary>The measure of the nearest segno at or before a D.S., of the one it names if it names one.</summary>
    private static int? FindSegno(List<Mark> marks, Mark dalSegno) =>
        marks.LastOrDefault(mark =>
            mark.Kind == ScoreJumpKind.Segno &&
            mark.Start <= dalSegno.Measure &&
            (string.IsNullOrEmpty(dalSegno.Name) || mark.Name == dalSegno.Name))?.Start;

    /// <summary>
    /// Pairs each To Coda with its coda: by their names, else the first with the first and so on. Without the words "To Coda"
    /// the sign itself says where to leave: then the signs before the ones called "Coda" do, or half of them.
    /// </summary>
    private static (FrozenDictionary<int, int> CodasByToCoda, HashSet<Mark> SignsToLeaveAt) PairCodas(
        List<Mark> marks,
        int measureCount)
    {
        (int Measure, string? Name)[] toCodas =
        [
            .. marks.Where(mark => mark.Kind == ScoreJumpKind.ToCoda)
                .GroupBy(mark => mark.Measure)
                .Select(group => (group.Key, group.Select(mark => mark.Name).FirstOrDefault(name => !string.IsNullOrEmpty(name)))),
        ];
        // The printed sign beside the words "To Coda" is part of them.
        Mark[] signs =
        [
            .. marks.Where(mark => mark.Kind == ScoreJumpKind.Coda &&
                (mark.Name is not null || !toCodas.Any(toCoda => toCoda.Measure == mark.Measure))),
        ];
        int[] places = [.. signs.Select(mark => mark.Start).Distinct().Order()];
        var signsToLeaveAt = new HashSet<Mark>(ReferenceEqualityComparer.Instance);
        if (toCodas.Length == 0)
        {
            int[] calledCoda = [.. signs.Where(mark => mark.IsCalledCoda).Select(mark => mark.Start).Distinct()];
            int leavingCount = calledCoda.Length == 0 ? places.Length / 2 : places.Length - calledCoda.Length;
            int[] leaving = [.. places.Except(calledCoda).Take(leavingCount)];
            signsToLeaveAt.UnionWith(signs.Where(mark => leaving.Contains(mark.Start)));
            toCodas = [.. leaving.Select(place => (signsToLeaveAt.Where(mark => mark.Start == place).Max(mark => mark.End), (string?)null))];
            places = [.. places.Except(leaving)];
        }

        var codasByToCoda = new Dictionary<int, int>();
        // A coda that directly follows skips nothing: that is the To Coda's own sign, read behind its barline.
        int[] codas = toCodas.Length == 0
            ? []
            : [.. places.Where(place => place > toCodas[0].Measure + 1 && place < measureCount)];
        for (int index = 0; index < toCodas.Length; index++)
        {
            (int measure, string? name) = toCodas[index];
            int? coda = name is null
                ? codas.Length == 0 ? null : codas[Math.Min(index, codas.Length - 1)]
                : signs.FirstOrDefault(mark => mark.Name == name)?.Start;
            if (coda > measure && measure >= 0)
            {
                codasByToCoda[measure] = coda.Value;
            }
        }

        return (codasByToCoda.ToFrozenDictionary(), signsToLeaveAt);
    }

    private static List<Mark> ReadMarks(Score score)
    {
        var marks = new List<Mark>();
        for (int measure = 0; measure < score.Measures.Count; measure++)
        {
            ScoreMeasure written = score.Measures[measure];
            double length = written.LengthInBeats ?? score.TimeSignature.Numerator;
            AddBarlineSign(written.LeftBarline, beatOffset: 0);
            // Words and signs that stand together are one mark ("To Coda 𝄌", or "D.C. al" and "Fine" in two fonts).
            foreach (var together in (written.Directions ?? [])
                .Where(direction => GetPrintedText(direction) is not null)
                .GroupBy(direction => (direction.BeatOffset, direction.Staff, direction.IsBelow)))
            {
                ScoreDirection[] directions = [.. together];
                if (!TryAddPrinted(directions))
                {
                    foreach (ScoreDirection direction in directions)
                    {
                        TryAddPrinted([direction]);
                    }
                }
            }

            foreach (ScoreDirection direction in written.Directions ?? [])
            {
                if (PlaybackKinds.TryGetValue(direction.Kind, out ScoreJumpKind kind))
                {
                    Add(
                        new ScoreJumpInstruction(kind),
                        direction.BeatOffset,
                        [direction],
                        direction.Text,
                        isCalledCoda: kind == ScoreJumpKind.Coda);
                }
            }

            AddBarlineSign(written.RightBarline, length);

            bool TryAddPrinted(ScoreDirection[] directions)
            {
                string text = string.Join(' ', directions.Select(GetPrintedText));
                if (ScoreJumpInstruction.Read(text) is not { } instruction)
                {
                    return false;
                }

                bool isCalledCoda = instruction.Kind == ScoreJumpKind.Coda && text.Any(char.IsAsciiLetter);
                Add(instruction, directions[0].BeatOffset, directions, isCalledCoda: isCalledCoda);
                return true;
            }

            void AddBarlineSign(ScoreBarline? barline, double beatOffset)
            {
                if (barline?.Mark is { } mark)
                {
                    var kind = mark == ScoreBarlineMark.Segno ? ScoreJumpKind.Segno : ScoreJumpKind.Coda;
                    Add(new ScoreJumpInstruction(kind), beatOffset, []);
                }
            }

            void Add(
                ScoreJumpInstruction instruction,
                double beatOffset,
                IReadOnlyList<ScoreDirection> directions,
                string? name = null,
                bool isCalledCoda = false) =>
                marks.Add(new Mark(
                    instruction,
                    measure,
                    Start: beatOffset >= length - BeatComparisonTolerance ? measure + 1 : measure,
                    End: beatOffset <= BeatComparisonTolerance ? measure - 1 : measure,
                    name,
                    isCalledCoda,
                    directions));
        }

        return marks;
    }

    private static string? GetPrintedText(ScoreDirection direction) => direction.Kind switch
    {
        ScoreDirectionKind.Words or ScoreDirectionKind.Rehearsal => direction.Text,
        ScoreDirectionKind.Segno => ScoreJumpInstruction.SegnoSign,
        ScoreDirectionKind.Coda => ScoreJumpInstruction.CodaSign,
        _ => null,
    };

    /// <param name="Measure">The measure it is written in.</param>
    /// <param name="Start">The first measure from its place on, for a sign that a jump leads to.</param>
    /// <param name="End">The last measure up to its place, for a sign to leave at.</param>
    /// <param name="Name">The name of a playback jump or target; null for a printed mark.</param>
    /// <param name="IsCalledCoda">Whether it says that it is the coda, which the sign alone does not.</param>
    private sealed record Mark(
        ScoreJumpInstruction Instruction,
        int Measure,
        int Start,
        int End,
        string? Name,
        bool IsCalledCoda,
        IReadOnlyList<ScoreDirection> Directions)
    {
        internal ScoreJumpKind Kind => Instruction.Kind;

        internal bool IsReturn => Kind is ScoreJumpKind.DaCapo or ScoreJumpKind.DalSegno;

        internal bool IsSign => Kind is ScoreJumpKind.Segno or ScoreJumpKind.Coda;
    }
}
