using System.Globalization;
using PianoMapper.Music;

namespace PianoMapper.Tests.IntegrationTests;

/// <summary>
/// Counts recognition errors of a baseline and of its AI-improved version against a reference score, for the live
/// evaluation. Events are grouped by measure, staff and onset. Within a group each reference event is matched to an
/// event of the same identity first (both rests, or the same pitch) and only then, in order (rests first, then notes
/// from low to high), to what is left, so an inserted, deleted or swapped event does not shift the others; the events
/// left over are extra. Each matched event is compared field by field: whether it exists, rest or note, pitch, rhythm,
/// fingering and marks (its articulations and slur ends). A field that is wrong in the baseline and right after review is corrected, right before and wrong after
/// is introduced, wrong both times with the same value is untouched, and wrong both times with another value is
/// changed but still wrong. A missing or extra event counts once, not once per field: a field it hides (every field of
/// a missing event, pitch, fingering and marks of a rest standing for a note) is not counted. When the review makes a hidden
/// field visible and it is wrong (an inserted or swapped note without its fingering), or hides a wrong field (a deleted
/// note of the wrong pitch), that field was wrong in the baseline too and is changed but still wrong, never introduced.
/// </summary>
internal static class AiScoreErrorComparison
{
    private static readonly string[] Fields = ["event", "kind", "pitch", "rhythm", "fingering", "marks"];

    internal static AiScoreErrorReport Compare(Score reference, Score baseline, Score? improved)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(baseline);

        var expected = Events(reference);
        var before = Events(baseline);
        var after = improved is null ? before : Events(improved);
        var tally = new Tally();
        foreach (var group in expected.Keys.Union(before.Keys).Union(after.Keys).Order())
        {
            var want = expected.GetValueOrDefault(group, []);
            var was = Align(want, before.GetValueOrDefault(group, []));
            var now = Align(want, after.GetValueOrDefault(group, []));
            for (int index = 0; index < want.Count; index++)
            {
                Classify(tally, new ScoreEventKey(group, index), want[index], was.Matched[index], now.Matched[index]);
            }

            // Extra events are matched with each other the same way, so an extra event the review kept is untouched.
            var extras = Align(was.Extra, now.Extra);
            int slot = want.Count;
            for (int index = 0; index < was.Extra.Count; index++)
            {
                Classify(tally, new ScoreEventKey(group, slot++), null, was.Extra[index], extras.Matched[index]);
            }

            foreach (var extra in extras.Extra)
            {
                Classify(tally, new ScoreEventKey(group, slot++), null, null, extra);
            }
        }

        return new AiScoreErrorReport(tally.BaselineErrors, tally.Corrected, tally.Introduced, tally.Untouched,
            tally.ChangedButStillWrong, tally.Errors);
    }

    private static void Classify(Tally tally, ScoreEventKey key, ScoreEventFacts? want, ScoreEventFacts? was, ScoreEventFacts? now)
    {
        foreach (string field in Fields)
        {
            FieldState before = State(want, was, field);
            FieldState after = State(want, now, field);
            string baselineValue = Value(was, field) ?? "absent";
            string improvedValue = Value(now, field) ?? "absent";
            string? outcome = (before, after) switch
            {
                (FieldState.Wrong, FieldState.Right) => "corrected",
                (FieldState.Right, FieldState.Wrong) => "introduced",
                (FieldState.Wrong, FieldState.Wrong) when baselineValue == improvedValue => "untouched",
                (FieldState.Wrong, FieldState.Wrong) or (FieldState.Hidden, FieldState.Wrong) or
                    (FieldState.Wrong, FieldState.Hidden) => "changed but still wrong",
                _ => null,
            };
            if (outcome is null)
            {
                continue;
            }

            tally.Add(outcome, string.Create(CultureInfo.InvariantCulture,
                $"{outcome}: {key} {field}: baseline {baselineValue}, improved {improvedValue}, reference {Value(want, field) ?? "absent"}"));
        }
    }

    /// <summary>
    /// Whether one field of an actual event is right or wrong against the reference event, hidden behind a wrong event or
    /// kind, or not applicable (a field of an extra event, or a note field where the reference has a rest).
    /// </summary>
    private static FieldState State(ScoreEventFacts? expected, ScoreEventFacts? actual, string field)
    {
        if (field == "event")
        {
            return (expected is null) == (actual is null) ? FieldState.Right : FieldState.Wrong;
        }

        if (expected is null || (field is "pitch" or "fingering" or "marks" && expected.IsRest))
        {
            return FieldState.NotApplicable;
        }

        if (actual is null || (field is "pitch" or "fingering" or "marks" && actual.IsRest))
        {
            return FieldState.Hidden;
        }

        return Value(expected, field) == Value(actual, field) ? FieldState.Right : FieldState.Wrong;
    }

    private static string? Value(ScoreEventFacts? facts, string field) => facts is null ? null : field switch
    {
        "event" => "present",
        "kind" => facts.IsRest ? "rest" : "note",
        "pitch" => facts.Pitch,
        "rhythm" => facts.Rhythm,
        "fingering" => facts.IsRest ? null : facts.Fingering ?? "none",
        "marks" => facts.IsRest ? null : facts.Marks,
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
    };

    /// <summary>
    /// Matches each target with a candidate of the same identity first, then in order with what is left; candidates
    /// without a target are extra.
    /// </summary>
    private static Alignment Align(IReadOnlyList<ScoreEventFacts> targets, IReadOnlyList<ScoreEventFacts> candidates)
    {
        var matched = new ScoreEventFacts?[targets.Count];
        var used = new bool[candidates.Count];
        for (int target = 0; target < targets.Count; target++)
        {
            int candidate = Enumerable.Range(0, candidates.Count)
                .FirstOrDefault(index => !used[index] && targets[target].Identity == candidates[index].Identity, -1);
            if (candidate >= 0)
            {
                matched[target] = candidates[candidate];
                used[candidate] = true;
            }
        }

        var remaining = new Queue<int>(Enumerable.Range(0, candidates.Count).Where(index => !used[index]));
        for (int target = 0; target < targets.Count && remaining.Count > 0; target++)
        {
            if (matched[target] is null)
            {
                matched[target] = candidates[remaining.Dequeue()];
            }
        }

        return new Alignment(matched, [.. remaining.Select(index => candidates[index])]);
    }

    private static Dictionary<EventGroup, IReadOnlyList<ScoreEventFacts>> Events(Score score)
    {
        var events = score.Measures.SelectMany(measure =>
            measure.Rests.Select(rest => (rest.MeasureIndex, rest.Staff, rest.BeatOffset, Order: -1,
                Facts: new ScoreEventFacts(true, null, Rhythm(rest.NoteValue), null, null)))
            .Concat(measure.Notes.Select(note => (note.MeasureIndex, note.Staff, note.BeatOffset, Order: note.Pitch.MidiNumber,
                Facts: new ScoreEventFacts(false, note.Pitch.ToString(), Rhythm(note.NoteValue),
                    note.Fingering?.Number.ToString(CultureInfo.InvariantCulture), Marks(note))))));
        return events
            .GroupBy(item => new EventGroup(item.MeasureIndex, item.Staff, Math.Round(item.BeatOffset, 6)))
            .ToDictionary(group => group.Key, group => (IReadOnlyList<ScoreEventFacts>)[.. group.OrderBy(item => item.Order).Select(item => item.Facts)]);
    }

    /// <summary>"Staccato, slur start 1", or "none": a note's articulations, then each slur end it carries.</summary>
    private static string Marks(ScoreNote note)
    {
        var marks = new List<string>();
        if (note.Articulation is { } articulation)
        {
            marks.Add(articulation.ToString());
        }

        if (note.Ornament is { } ornament)
        {
            marks.Add(ornament.ToString());
        }

        if (note.Slur is { } slur)
        {
            marks.AddRange(slur.Chain().Select(end =>
                string.Create(CultureInfo.InvariantCulture, $"slur {(end.IsStart ? "start" : "stop")} {end.Number}")));
        }

        return marks.Count == 0 ? "none" : string.Join(", ", marks);
    }

    private static string Rhythm(NoteValue value) =>
        string.Create(CultureInfo.InvariantCulture, $"1/{value.Denominator}{new string('.', value.Dots)}") +
        (value.TupletActualNotes == 1 && value.TupletNormalNotes == 1
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $" ({value.TupletActualNotes}:{value.TupletNormalNotes})"));

    private enum FieldState
    {
        Right,
        Wrong,
        Hidden,
        NotApplicable,
    }

    private sealed record ScoreEventFacts(bool IsRest, string? Pitch, string Rhythm, string? Fingering, string? Marks)
    {
        /// <summary>What makes two events the same event for matching: both rests, or the same pitch.</summary>
        internal string Identity => IsRest ? "rest" : Pitch!;
    }

    /// <param name="Matched">For each target, its candidate, or null when it has none.</param>
    private sealed record Alignment(ScoreEventFacts?[] Matched, IReadOnlyList<ScoreEventFacts> Extra);

    private readonly record struct EventGroup(int MeasureIndex, Staff Staff, double Beat) : IComparable<EventGroup>
    {
        public int CompareTo(EventGroup other) => (MeasureIndex, Staff, Beat).CompareTo((other.MeasureIndex, other.Staff, other.Beat));
    }

    private readonly record struct ScoreEventKey(EventGroup Group, int Ordinal)
    {
        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"measure {Group.MeasureIndex + 1}, {Group.Staff.ToString().ToLowerInvariant()}, beat {Group.Beat}, event {Ordinal + 1}");
    }

    private sealed class Tally
    {
        internal int BaselineErrors { get; private set; }

        internal int Corrected { get; private set; }

        internal int Introduced { get; private set; }

        internal int Untouched { get; private set; }

        internal int ChangedButStillWrong { get; private set; }

        internal List<string> Errors { get; } = [];

        internal void Add(string outcome, string error)
        {
            switch (outcome)
            {
                case "corrected":
                    Corrected++;
                    break;
                case "introduced":
                    Introduced++;
                    break;
                case "untouched":
                    Untouched++;
                    break;
                default:
                    ChangedButStillWrong++;
                    break;
            }

            BaselineErrors += outcome == "introduced" ? 0 : 1;
            Errors.Add(error);
        }
    }
}
