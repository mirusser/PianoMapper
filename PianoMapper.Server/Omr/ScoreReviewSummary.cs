using System.Globalization;
using System.Text;
using System.Text.Json;
using PianoMapper.Server.Persistence;

namespace PianoMapper.Server.Omr;

/// <summary>
/// The learner-facing list of applied changes, built from validated operations (never the model's own summary) and
/// bounded to what the import record stores, and the changes the review left to the learner.
/// </summary>
internal static class ScoreReviewSummary
{
    internal const int MaximumManualFixLength = ScoreArtifactRepository.MaximumManualFixLength;

    private const int MaximumLength = ScoreArtifactRepository.MaximumSummaryLength;
    private const int OmittedCountReserve = 32;

    internal static string Create(JsonElement operations)
    {
        if (operations.GetArrayLength() == 0)
        {
            return "No changes proposed.";
        }

        var summary = new StringBuilder();
        int included = 0;
        foreach (var operation in operations.EnumerateArray())
        {
            string change = Describe(operation);
            if (summary.Length + change.Length + 1 > MaximumLength - OmittedCountReserve)
            {
                break;
            }

            if (summary.Length > 0)
            {
                summary.Append(' ');
            }

            summary.Append(change);
            included++;
        }

        int omitted = operations.GetArrayLength() - included;
        if (omitted > 0)
        {
            if (summary.Length > 0)
            {
                summary.Append(' ');
            }

            summary.Append(CultureInfo.InvariantCulture, $"{omitted} more change(s).");
        }

        return summary.ToString();
    }

    /// <summary>
    /// The review's unsupported changes, each named by its place and the model's description: the changes the learner is
    /// told to make by hand. They are model text, not validated edits.
    /// </summary>
    internal static IReadOnlyList<string> ManualFixes(JsonElement unsupportedChanges) =>
        [.. unsupportedChanges.EnumerateArray().Select(change =>
            $"{Place(change.GetProperty("target"), string.Empty)}: {change.GetProperty("description").GetString()!.Trim()}")];

    private static string Describe(JsonElement operation)
    {
        var target = operation.GetProperty("target");
        var oldValue = operation.GetProperty("old");
        var newValue = operation.GetProperty("new");
        string kind = operation.GetProperty("kind").GetString()!;
        return kind switch
        {
            ScoreCorrectionKinds.RemoveTuplet => string.Create(CultureInfo.InvariantCulture,
                $"{Place(target, string.Empty)}: removed a tuplet of {oldValue.GetArrayLength()} notes."),
            ScoreCorrectionKinds.Insert => $"{Place(target, newValue.GetProperty("position").GetString() + " ")}: inserted " +
                $"{FormatEvent(newValue)}{FormatInsertedFingering(newValue.GetProperty("fingering"))}.",
            ScoreCorrectionKinds.Delete => $"{Place(target, string.Empty)}: deleted {FormatEvent(oldValue)}.",
            ScoreCorrectionKinds.Swap => $"{Place(target, string.Empty)}: {FormatPitchOrRest(oldValue)} → {FormatPitchOrRest(newValue)}.",
            ScoreCorrectionKinds.RemoveMark => $"{Place(target, string.Empty)}: removed {FormatMark(oldValue)}.",
            ScoreCorrectionKinds.Ornament => $"{Place(target, string.Empty)}: ornaments " +
                $"{FormatOrnaments(oldValue)} → {FormatOrnaments(newValue)}.",
            ScoreCorrectionKinds.MeasureTiming => $"{Place(target, string.Empty)}: " +
                $"{FormatMeasureTiming(oldValue)} → {FormatMeasureTiming(newValue)}.",
            ScoreCorrectionKinds.OpeningTempo => $"{Place(target, string.Empty)}: added quarter-note tempo {newValue.GetInt32()}.",
            ScoreCorrectionKinds.OpeningPedal => $"{Place(target, string.Empty)}: added an opening pedal mark on staff {newValue.GetInt32()}.",
            ScoreCorrectionKinds.Ending => $"{Place(target, string.Empty)}: changed ending {oldValue.GetProperty("number").GetInt32()} to {newValue.GetInt32()}.",
            ScoreCorrectionKinds.Regroup => $"{Place(target, string.Empty)}: regrouped " +
                string.Join(", ", oldValue.EnumerateArray().Zip(newValue.EnumerateArray(),
                    (item, rhythm) => FormatPitchOrRest(item.GetProperty("pitch")) + " " + FormatRhythm(rhythm))) + " into one voice.",
            _ => $"{Place(target, string.Empty)}: {kind} {FormatValue(oldValue, kind)} → {FormatValue(newValue, kind)}.",
        };
    }

    private static string FormatOrnaments(JsonElement value) => value.GetArrayLength() == 0
        ? "none"
        : string.Join(", ", value.EnumerateArray().Select(mark => mark.GetString()));

    private static string FormatMeasureTiming(JsonElement value)
    {
        string meter = value.GetProperty("beats").ValueKind == JsonValueKind.Null
            ? "inherited meter" : string.Create(CultureInfo.InvariantCulture, $"{value.GetProperty("beats").GetInt32()}/{value.GetProperty("beatType").GetInt32()}");
        return value.GetProperty("implicit").GetBoolean() ? meter + " (partial measure)" : meter + " (regular measure)";
    }

    /// <summary>"Part P1, measure 2, event 3", one-based, with a position word before the event or without an event.</summary>
    private static string Place(JsonElement target, string position)
    {
        string place = string.Create(CultureInfo.InvariantCulture,
            $"Part {target.GetProperty("partId").GetString()}, measure {checked(target.GetProperty("measureIndex").GetInt32() + 1)}");
        var note = target.GetProperty("noteIndex");
        return note.ValueKind == JsonValueKind.Null
            ? place
            : string.Create(CultureInfo.InvariantCulture, $"{place}, {position}event {checked(note.GetInt32() + 1)}");
    }

    private static string FormatValue(JsonElement value, string kind) => kind switch
    {
        ScoreCorrectionKinds.Fingering => value.ValueKind == JsonValueKind.Null
            ? "none"
            : value.GetInt32().ToString(CultureInfo.InvariantCulture),
        ScoreCorrectionKinds.Pitch => FormatPitch(value),
        _ => FormatRhythm(value),
    };

    private static string FormatPitch(JsonElement value)
    {
        string accidental = value.GetProperty("alter").GetInt32() switch
        {
            -2 => "bb", -1 => "b", 1 => "#", 2 => "##", _ => string.Empty,
        };
        return value.GetProperty("step").GetString() + accidental + value.GetProperty("octave").GetInt32().ToString(CultureInfo.InvariantCulture);
    }

    private static string FormatPitchOrRest(JsonElement value) => value.ValueKind == JsonValueKind.Null ? "rest" : FormatPitch(value);

    /// <summary>"a strong-accent", or "a slur to measure 2, event 6" (one-based).</summary>
    private static string FormatMark(JsonElement value)
    {
        var end = value.GetProperty("end");
        return end.ValueKind == JsonValueKind.Null
            ? $"a {value.GetProperty("mark").GetString()}"
            : string.Create(CultureInfo.InvariantCulture,
                $"a slur to measure {checked(end.GetProperty("measureIndex").GetInt32() + 1)}, event {checked(end.GetProperty("noteIndex").GetInt32() + 1)}");
    }

    private static string FormatRhythm(JsonElement value) =>
        value.GetProperty("type").GetString() + new string('.', value.GetProperty("dots").GetInt32()) +
        " (duration " + value.GetProperty("duration").GetInt32().ToString(CultureInfo.InvariantCulture) + ")";

    private static string FormatEvent(JsonElement value) => FormatPitchOrRest(value.GetProperty("pitch")) + " " + FormatRhythm(value);

    private static string FormatInsertedFingering(JsonElement fingering) => fingering.ValueKind == JsonValueKind.Null
        ? string.Empty
        : ", fingering " + fingering.GetInt32().ToString(CultureInfo.InvariantCulture);
}
