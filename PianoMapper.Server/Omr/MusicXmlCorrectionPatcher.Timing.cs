using System.Globalization;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>
/// Timing of measures with a timing edit: a rhythm change, a removed tuplet, an insertion or an event deletion.
/// </summary>
internal sealed partial class MusicXmlCorrectionPatcher
{
    private static void ValidateMeterChanges(XElement[] parts, HashSet<XElement> changedMeasures)
    {
        if (changedMeasures.Count == 0)
        {
            return;
        }

        foreach (var part in parts)
        {
            var meter = new Meter(DefaultDivisions, DefaultBeats, DefaultBeatType);
            bool affected = false;
            foreach (var measure in Children(part, "measure"))
            {
                bool changed = changedMeasures.Contains(measure);
                if (changed || Children(measure, "attributes").Any(attributes => Children(attributes, "time").Length != 0))
                {
                    affected = changed;
                }

                meter = ReadMeter(measure, meter);
                if (!affected)
                {
                    continue;
                }

                if (meter is not { Divisions: int divisions, Beats: int beats, BeatType: int beatType })
                {
                    throw Reject(ScoreCorrectionRejection.UnsupportedMeasure, "The corrected meter cannot be read.");
                }

                TimingSnapshot snapshot = Snapshot(measure);
                long end = snapshot.Onsets.Select(item => (long)item.Value + PositiveDuration(item.Key))
                    .Concat(snapshot.Marks.Values.Select(mark => (long)mark.After)).DefaultIfEmpty(0).Max();
                long barLength = (long)beats * 4 * divisions;
                if (end * beatType > barLength || (changed && measure.Attribute("implicit")?.Value == "yes" &&
                    (end == 0 || end * beatType >= barLength)))
                {
                    throw Reject(ScoreCorrectionRejection.InvalidTiming, "The corrected meter or pickup does not fit the timed events.");
                }
            }
        }
    }
    /// <summary>
    /// Checks every measure with a timing edit: its meter must be readable and come before its notes, each re-timed voice
    /// must fill the bar without overlapping itself, chords must stay together, and no other voice, direction or forward
    /// may move. Each backup is resized to return where it returned in the baseline. Measures without a timing edit are
    /// only read for the divisions and time signature they pass on.
    /// </summary>
    private static void ValidateTimelines(XElement[] parts, Dictionary<XElement, MeasureEdit> timingEdits)
    {
        if (timingEdits.Count == 0)
        {
            return;
        }

        foreach (var part in parts)
        {
            var meter = new Meter(DefaultDivisions, DefaultBeats, DefaultBeatType);
            foreach (var measure in Children(part, "measure"))
            {
                bool isEdited = timingEdits.TryGetValue(measure, out var edit);
                if (isEdited && HasAttributesAfterTimedContent(measure))
                {
                    throw Reject(ScoreCorrectionRejection.UnsupportedMeasure,
                        "Timing changes in a measure with mid-measure attributes are unsupported.");
                }

                meter = ReadMeter(measure, meter);
                if (!isEdited)
                {
                    continue;
                }

                if (meter is not { Divisions: int divisions, Beats: int beats, BeatType: int beatType })
                {
                    throw Reject(ScoreCorrectionRejection.UnsupportedMeasure,
                        "The edited measure's divisions or time signature is unsupported.");
                }

                ValidateEditedMeasure(measure, edit!, (long)beats * 4 * divisions, beatType);
            }
        }
    }

    /// <summary>
    /// Where every timed note of the unmodified measure starts, and where each backup, forward and direction-like element
    /// is, so the edited measure can be compared element by element.
    /// </summary>
    private static TimingSnapshot Snapshot(XElement measure)
    {
        var snapshot = new TimingSnapshot([], []);
        int cursor = 0;
        int? chordOnset = null;
        foreach (var element in measure.Elements())
        {
            switch (element.Name.LocalName)
            {
                case "note" when IsGrace(element):
                    break;
                case "note" when IsChordMember(element):
                    snapshot.Onsets.Add(element, chordOnset ??
                        throw Reject(ScoreCorrectionRejection.InvalidTiming, "A chord member has no chord to join."));
                    break;
                case "note":
                    chordOnset = cursor;
                    snapshot.Onsets.Add(element, cursor);
                    cursor = checked(cursor + PositiveDuration(element));
                    break;
                case "backup":
                    int start = cursor;
                    cursor -= PositiveDuration(element);
                    if (cursor < 0)
                    {
                        throw Reject(ScoreCorrectionRejection.InvalidTiming, "The measure moves before its start.");
                    }

                    snapshot.Marks.Add(element, new CursorMark(start, cursor));
                    chordOnset = null;
                    break;
                case "forward":
                    start = cursor;
                    cursor = checked(cursor + PositiveDuration(element));
                    snapshot.Marks.Add(element, new CursorMark(start, cursor));
                    chordOnset = null;
                    break;
                case "direction" or "harmony" or "figured-bass" or "sound":
                    snapshot.Marks.Add(element, new CursorMark(cursor, cursor));
                    break;
            }
        }

        return snapshot;
    }

    /// <param name="barLength">The bar length times <paramref name="beatType"/>, in divisions.</param>
    private static void ValidateEditedMeasure(XElement measure, MeasureEdit edit, long barLength, int beatType)
    {
        TimingSnapshot baseline = edit.Baseline ?? throw new InvalidOperationException("The measure's timing was not recorded.");
        var voiceEnds = new Dictionary<Voice, int>();
        var overlapping = new HashSet<Voice>();
        var onsets = new List<(XElement Note, Voice Voice, int Onset)>();
        int cursor = 0;
        NoteTiming? chordStart = null;
        foreach (var element in measure.Elements())
        {
            switch (element.Name.LocalName)
            {
                case "note" when IsGrace(element):
                    // A grace note takes no time; it neither moves the cursor nor starts a chord.
                    break;
                case "note":
                    int duration = PositiveDuration(element);
                    var voice = GetVoice(element);
                    if (IsChordMember(element))
                    {
                        if (chordStart is not { } start || start.Duration != duration || start.Voice != voice)
                        {
                            throw Reject(ScoreCorrectionRejection.InvalidTiming, "A chord member's timing differs from its chord.");
                        }

                        onsets.Add((element, voice, start.Onset));
                        break;
                    }

                    if (voiceEnds.TryGetValue(voice, out int end) && cursor < end)
                    {
                        overlapping.Add(voice);
                    }

                    chordStart = new NoteTiming(voice, cursor, duration);
                    onsets.Add((element, voice, cursor));
                    cursor = checked(cursor + duration);
                    voiceEnds[voice] = cursor;
                    break;
                case "backup":
                    // A backup keeps the position it returns to, so what follows it keeps its onsets.
                    int target = baseline.Marks[element].After;
                    int resized = cursor - target;
                    if (resized <= 0)
                    {
                        throw Reject(ScoreCorrectionRejection.InvalidTiming, "A backup cannot return to its baseline position.");
                    }

                    var backupDuration = Single(element, "duration");
                    if (ParseInt(backupDuration) != resized)
                    {
                        backupDuration.Value = resized.ToString(CultureInfo.InvariantCulture);
                    }

                    cursor = target;
                    chordStart = null;
                    break;
                case "forward":
                    // A forward may be a hidden rest of its voice or a move to another voice, so it is never resized.
                    if (cursor != baseline.Marks[element].Before)
                    {
                        throw Reject(ScoreCorrectionRejection.InvalidTiming, "The correction moves a forward.");
                    }

                    cursor = checked(cursor + PositiveDuration(element));
                    chordStart = null;
                    break;
                case "direction" or "harmony" or "figured-bass" or "sound":
                    if (cursor != baseline.Marks[element].Before)
                    {
                        throw Reject(ScoreCorrectionRejection.InvalidTiming, "The correction moves a direction.");
                    }

                    break;
            }
        }

        foreach (var voice in edit.Voices)
        {
            if (overlapping.Contains(voice))
            {
                throw Reject(ScoreCorrectionRejection.InvalidTiming, "A corrected voice overlaps itself.");
            }

            // A voice left without timed notes (its events deleted or moved to another voice) has nothing to fill.
            if (voiceEnds.TryGetValue(voice, out int end) && (long)end * beatType != barLength)
            {
                throw Reject(ScoreCorrectionRejection.InvalidTiming, "A corrected voice does not fill its measure.");
            }
        }

        foreach (var (note, voice, onset) in onsets)
        {
            if (!edit.Voices.Contains(voice) && (!baseline.Onsets.TryGetValue(note, out int original) || original != onset))
            {
                throw Reject(ScoreCorrectionRejection.InvalidTiming, "The correction moves notes in another voice.");
            }
        }
    }

    private static int PositiveDuration(XElement element)
    {
        int duration = ParseInt(Single(element, "duration"));
        return duration > 0
            ? duration
            : throw Reject(ScoreCorrectionRejection.InvalidTiming, "A duration in the edited measure is not positive.");
    }

    private static bool HasAttributesAfterTimedContent(XElement measure) => measure.Elements()
        .SkipWhile(element => element.Name.LocalName is not ("note" or "backup" or "forward"))
        .Any(element => element.Name.LocalName == "attributes");

    /// <summary>
    /// The meter in force after this measure. Unreadable values (a composite or missing beat count, repeated elements)
    /// become unknown rather than failing, because they only matter if a later timing edit depends on them.
    /// </summary>
    private static Meter ReadMeter(XElement measure, Meter meter)
    {
        foreach (var attributes in Children(measure, "attributes"))
        {
            var divisions = Children(attributes, "divisions");
            if (divisions.Length != 0)
            {
                meter = meter with { Divisions = divisions.Length == 1 ? TryParsePositive(divisions[0]) : null };
            }

            var times = Children(attributes, "time");
            if (times.Length != 0)
            {
                XElement[] beats = times.Length == 1 ? Children(times[0], "beats") : [];
                XElement[] beatTypes = times.Length == 1 ? Children(times[0], "beat-type") : [];
                meter = meter with
                {
                    Beats = beats.Length == 1 ? TryParsePositive(beats[0]) : null,
                    BeatType = beatTypes.Length == 1 ? TryParsePositive(beatTypes[0]) : null,
                };
            }
        }

        return meter;
    }

    private readonly record struct NoteTiming(Voice Voice, int Onset, int Duration);

    private readonly record struct Meter(int? Divisions, int? Beats, int? BeatType);

    /// <summary>Where the cursor stands before and after one backup, forward or direction-like element.</summary>
    private readonly record struct CursorMark(int Before, int After);

    /// <param name="Onsets">The onset of every timed note of the unmodified measure, by element.</param>
    /// <param name="Marks">Each backup, forward and direction-like element of the unmodified measure.</param>
    private sealed record TimingSnapshot(Dictionary<XElement, int> Onsets, Dictionary<XElement, CursorMark> Marks);

    /// <summary>The voices a review re-times in one measure, and that measure's timing before any change.</summary>
    private sealed class MeasureEdit
    {
        internal HashSet<Voice> Voices { get; } = [];

        internal TimingSnapshot? Baseline { get; set; }
    }
}
