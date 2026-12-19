using System.Globalization;
using System.Text.Json;

namespace PianoMapper.Server.Omr;

/// <summary>
/// Checks a model's review against the version 2 contract (docs/ai-score-import-contract.md). Its limits and value
/// sets are the ones the request schema states, so a response that follows the schema is never rejected here.
/// </summary>
internal static class ScoreReviewResponseValidator
{
    internal const int ContractVersion = 2;
    internal const int MaximumOperations = 128;
    internal const int MaximumUnsupportedChanges = 32;
    internal const int MaximumTupletNotes = 32;
    internal const int MinimumRegroupEvents = 2;
    internal const int MaximumRegroupEvents = 32;
    internal const int MaximumSummaryLength = 512;
    internal const int MaximumExplanationLength = 256;
    internal const int MaximumDescriptionLength = 256;
    internal const int MaximumPartIdLength = 256;
    internal const int MaximumDots = 3;
    internal const int MinimumAlter = -2;
    internal const int MaximumAlter = 2;
    internal const int MaximumOctave = 9;
    internal const int MinimumFinger = 1;
    internal const int MaximumFinger = 5;

    /// <summary>The note types a rhythm value may name: those the score reader accepts, whole through 128th.</summary>
    internal static IReadOnlyList<string> RhythmTypes { get; } = ["whole", "half", "quarter", "eighth", "16th", "32nd", "64th", "128th"];

    internal static IReadOnlyList<string> Steps { get; } = ["A", "B", "C", "D", "E", "F", "G"];

    internal static bool IsValid(JsonElement root)
    {
        if (!HasFields(root, "version", "coverage", "uncertain", "operations", "unsupportedChanges", "summary") ||
            !root.GetProperty("version").TryGetInt32(out int version) || version != ContractVersion ||
            root.GetProperty("coverage").ValueKind != JsonValueKind.String ||
            root.GetProperty("coverage").GetString() is not ("complete" or "incomplete") ||
            root.GetProperty("uncertain").ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
            !IsText(root.GetProperty("summary"), MaximumSummaryLength))
        {
            return false;
        }

        var operations = root.GetProperty("operations");
        var changes = root.GetProperty("unsupportedChanges");
        if (operations.ValueKind != JsonValueKind.Array || operations.GetArrayLength() > MaximumOperations ||
            changes.ValueKind != JsonValueKind.Array || changes.GetArrayLength() > MaximumUnsupportedChanges)
        {
            return false;
        }

        foreach (var change in changes.EnumerateArray())
        {
            if (!HasFields(change, "target", "description") ||
                !IsText(change.GetProperty("description"), MaximumDescriptionLength) ||
                !IsTarget(change.GetProperty("target"), isNoteOptional: true, out _))
            {
                return false;
            }
        }

        var targets = new HashSet<(string, int, int, string)>();
        foreach (var operation in operations.EnumerateArray())
        {
            if (!HasFields(operation, "kind", "target", "old", "new", "explanation") ||
                !IsText(operation.GetProperty("explanation"), MaximumExplanationLength) ||
                operation.GetProperty("kind").ValueKind != JsonValueKind.String)
            {
                return false;
            }

            string? kind = operation.GetProperty("kind").GetString();
            if (kind is null || !ScoreCorrectionKinds.All.Contains(kind, StringComparer.Ordinal) ||
                !IsTarget(operation.GetProperty("target"), isNoteOptional: false, out var target) ||
                (kind is ScoreCorrectionKinds.OpeningTempo or ScoreCorrectionKinds.OpeningPedal && target.Measure != 0) ||
                !AreValues(kind, target.Note, operation.GetProperty("old"), operation.GetProperty("new")) ||
                (kind != ScoreCorrectionKinds.Insert &&
                    !targets.Add((target.PartId, target.Measure, target.Note, DuplicateKind(kind, operation.GetProperty("old"))))))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsTarget(JsonElement target, bool isNoteOptional, out (string PartId, int Measure, int Note) address)
    {
        address = default;
        if (!HasFields(target, "partId", "measureIndex", "noteIndex") ||
            !IsText(target.GetProperty("partId"), MaximumPartIdLength) ||
            !TryInteger(target.GetProperty("measureIndex"), 0, int.MaxValue, out int measure))
        {
            return false;
        }

        var noteIndex = target.GetProperty("noteIndex");
        int note = -1;
        if (!(isNoteOptional && noteIndex.ValueKind == JsonValueKind.Null) && !TryInteger(noteIndex, 0, int.MaxValue, out note))
        {
            return false;
        }

        address = (target.GetProperty("partId").GetString()!, measure, note);
        return true;
    }

    /// <summary>
    /// What two operations on one target may not both be: the kind, except that one note may lose several different marks
    /// (or slurs to different ends).
    /// </summary>
    private static string DuplicateKind(string kind, JsonElement oldValue)
    {
        if (kind != ScoreCorrectionKinds.RemoveMark)
        {
            return kind;
        }

        var end = oldValue.GetProperty("end");
        return end.ValueKind == JsonValueKind.Null
            ? $"{kind}:{oldValue.GetProperty("mark").GetString()}"
            : string.Create(CultureInfo.InvariantCulture,
                $"{kind}:{oldValue.GetProperty("mark").GetString()}:{end.GetProperty("measureIndex").GetInt32()}:{end.GetProperty("noteIndex").GetInt32()}");
    }

    private static bool AreValues(string kind, int targetNote, JsonElement oldValue, JsonElement newValue) => kind switch
    {
        ScoreCorrectionKinds.Pitch => IsPitch(oldValue) && IsPitch(newValue),
        ScoreCorrectionKinds.Rhythm => IsRhythm(oldValue) && IsRhythm(newValue),
        ScoreCorrectionKinds.Fingering => IsFinger(oldValue) && IsFinger(newValue),
        ScoreCorrectionKinds.RemoveTuplet => IsRhythmList(oldValue) && IsRhythmList(newValue),
        ScoreCorrectionKinds.Insert => oldValue.ValueKind == JsonValueKind.Null && IsInsertion(newValue),
        ScoreCorrectionKinds.Delete => IsEvent(oldValue) && newValue.ValueKind == JsonValueKind.Null,
        ScoreCorrectionKinds.Swap => (IsPitch(oldValue) && newValue.ValueKind == JsonValueKind.Null) ||
            (oldValue.ValueKind == JsonValueKind.Null && IsPitch(newValue)),
        ScoreCorrectionKinds.RemoveMark => IsRemovedMark(oldValue) && newValue.ValueKind == JsonValueKind.Null,
        ScoreCorrectionKinds.Ornament => IsOrnamentSet(oldValue) && IsOrnamentSet(newValue),
        ScoreCorrectionKinds.MeasureTiming => targetNote == 0 && IsMeasureTiming(oldValue) && IsMeasureTiming(newValue),
        ScoreCorrectionKinds.Regroup => IsRegroup(targetNote, oldValue, newValue),
        ScoreCorrectionKinds.OpeningTempo => targetNote == 0 && oldValue.ValueKind == JsonValueKind.Null &&
            TryInteger(newValue, 1, 400, out _),
        ScoreCorrectionKinds.OpeningPedal => targetNote == 0 && oldValue.ValueKind == JsonValueKind.Null &&
            TryInteger(newValue, 1, 2, out _),
        ScoreCorrectionKinds.Ending => targetNote == 0 && HasFields(oldValue, "number", "endMeasureIndex") &&
            TryInteger(oldValue.GetProperty("number"), 1, 99, out _) &&
            TryInteger(oldValue.GetProperty("endMeasureIndex"), 0, int.MaxValue, out _) &&
            TryInteger(newValue, 1, 99, out _),
        _ => false,
    };

    private static bool IsOrnamentSet(JsonElement value) => value.ValueKind == JsonValueKind.Array &&
        value.GetArrayLength() <= ScoreCorrectionKinds.OrnamentMarks.Count &&
        value.EnumerateArray().All(item => IsOneOf(item, ScoreCorrectionKinds.OrnamentMarks)) &&
        value.EnumerateArray().Select(item => item.GetString()).Distinct(StringComparer.Ordinal).Count() == value.GetArrayLength();

    private static bool IsMeasureTiming(JsonElement value)
    {
        if (!HasFields(value, "beats", "beatType", "implicit") ||
            value.GetProperty("implicit").ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return false;
        }

        var beats = value.GetProperty("beats");
        var beatType = value.GetProperty("beatType");
        return (beats.ValueKind == JsonValueKind.Null && beatType.ValueKind == JsonValueKind.Null) ||
            (TryInteger(beats, 1, 32, out _) && TryInteger(beatType, 1, 128, out int denominator) &&
             denominator is 1 or 2 or 4 or 8 or 16 or 32 or 64 or 128);
    }

    /// <summary>A slur with the place of its stop, or an articulation with a null end.</summary>
    private static bool IsRemovedMark(JsonElement value)
    {
        if (!HasFields(value, "mark", "end") || value.GetProperty("mark").ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var end = value.GetProperty("end");
        return value.GetProperty("mark").GetString() == ScoreCorrectionKinds.Slur
            ? HasFields(end, "measureIndex", "noteIndex") &&
              TryInteger(end.GetProperty("measureIndex"), 0, int.MaxValue, out _) &&
              TryInteger(end.GetProperty("noteIndex"), 0, int.MaxValue, out _)
            : IsOneOf(value.GetProperty("mark"), ScoreCorrectionKinds.ArticulationMarks) && end.ValueKind == JsonValueKind.Null;
    }

    /// <summary>
    /// Distinct events of one measure, the first being the target, each with its baseline value, and one new rhythm per
    /// event.
    /// </summary>
    private static bool IsRegroup(int targetNote, JsonElement oldValue, JsonElement newValue)
    {
        if (oldValue.ValueKind != JsonValueKind.Array || newValue.ValueKind != JsonValueKind.Array ||
            oldValue.GetArrayLength() is < MinimumRegroupEvents or > MaximumRegroupEvents ||
            newValue.GetArrayLength() != oldValue.GetArrayLength() || !newValue.EnumerateArray().All(IsRhythm))
        {
            return false;
        }

        var indexes = new List<int>();
        foreach (var item in oldValue.EnumerateArray())
        {
            if (!HasFields(item, "noteIndex", "pitch", "duration", "type", "dots") || !HasRhythm(item) ||
                (item.GetProperty("pitch").ValueKind != JsonValueKind.Null && !IsPitch(item.GetProperty("pitch"))) ||
                !TryInteger(item.GetProperty("noteIndex"), 0, int.MaxValue, out int index))
            {
                return false;
            }

            indexes.Add(index);
        }

        return indexes[0] == targetNote && indexes.Distinct().Count() == indexes.Count;
    }

    private static bool IsPitch(JsonElement value) =>
        HasFields(value, "step", "alter", "octave") &&
        IsOneOf(value.GetProperty("step"), Steps) &&
        TryInteger(value.GetProperty("alter"), MinimumAlter, MaximumAlter, out _) &&
        TryInteger(value.GetProperty("octave"), 0, MaximumOctave, out _);

    private static bool IsRhythm(JsonElement value) =>
        HasFields(value, "duration", "type", "dots") && HasRhythm(value);

    private static bool HasRhythm(JsonElement value) =>
        TryInteger(value.GetProperty("duration"), 1, int.MaxValue, out _) &&
        IsOneOf(value.GetProperty("type"), RhythmTypes) &&
        TryInteger(value.GetProperty("dots"), 0, MaximumDots, out _);

    private static bool IsRhythmList(JsonElement value) =>
        value.ValueKind == JsonValueKind.Array && value.GetArrayLength() is >= 1 and <= MaximumTupletNotes &&
        value.EnumerateArray().All(IsRhythm);

    private static bool IsFinger(JsonElement value) =>
        value.ValueKind == JsonValueKind.Null || TryInteger(value, MinimumFinger, MaximumFinger, out _);

    private static bool IsEvent(JsonElement value) =>
        HasFields(value, "pitch", "duration", "type", "dots") && HasRhythm(value) &&
        (value.GetProperty("pitch").ValueKind == JsonValueKind.Null || IsPitch(value.GetProperty("pitch")));

    /// <summary>An inserted note, or a rest (null pitch), which has no fingering.</summary>
    private static bool IsInsertion(JsonElement value)
    {
        if (!HasFields(value, "position", "pitch", "duration", "type", "dots", "fingering") ||
            !IsOneOf(value.GetProperty("position"), ScoreCorrectionKinds.Positions) || !HasRhythm(value))
        {
            return false;
        }

        var pitch = value.GetProperty("pitch");
        var fingering = value.GetProperty("fingering");
        return pitch.ValueKind == JsonValueKind.Null
            ? fingering.ValueKind == JsonValueKind.Null
            : IsPitch(pitch) && IsFinger(fingering);
    }

    private static bool HasFields(JsonElement element, params string[] fields)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var remaining = new HashSet<string>(fields, StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!remaining.Remove(property.Name))
            {
                return false;
            }
        }

        return remaining.Count == 0;
    }

    private static bool IsOneOf(JsonElement element, IReadOnlyList<string> values) =>
        element.ValueKind == JsonValueKind.String && values.Contains(element.GetString(), StringComparer.Ordinal);

    private static bool IsText(JsonElement element, int maximumLength) =>
        element.ValueKind == JsonValueKind.String && element.GetString() is { } value &&
        value.Length <= maximumLength && !string.IsNullOrWhiteSpace(value);

    private static bool TryInteger(JsonElement element, int minimum, int maximum, out int value)
    {
        value = 0;
        return element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out value) && value >= minimum && value <= maximum;
    }
}
