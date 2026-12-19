using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using PianoMapper.Music;
using PianoMapper.Scores;

namespace PianoMapper.Server.Omr;

/// <summary>
/// Applies a version 2 review's operations to a copy of the baseline, all or nothing, and refuses with a
/// <see cref="ScoreCorrectionException"/> naming the reason. Every target is resolved on the unmodified baseline before
/// anything changes; operations then run in a fixed order (removed marks, rhythms and removed tuplets, swaps, pitches,
/// fingerings, regroups, insertions, deletions), whatever their order in the review. The review's unsupported changes are only checked to
/// point at the score: they are left to the learner. Timing is checked only in measures with a timing edit.
/// </summary>
internal sealed partial class MusicXmlCorrectionPatcher
{
    private const int DefaultDivisions = 1;
    private const int DefaultBeats = 4;
    private const int DefaultBeatType = 4;

    internal byte[] Apply(byte[] baseline, string title, string response)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        try
        {
            using var review = JsonDocument.Parse(response);
            var root = review.RootElement;
            if (!ScoreReviewResponseValidator.IsValid(root))
            {
                throw Reject(ScoreCorrectionRejection.MalformedReview, "The review does not follow the version 2 contract.");
            }

            if (root.GetProperty("coverage").GetString() != "complete" || root.GetProperty("uncertain").GetBoolean())
            {
                throw Reject(ScoreCorrectionRejection.IncompleteReview, "The review is incomplete or uncertain.");
            }

            var archive = MusicXmlArchive.Open(baseline);
            XElement scoreRoot = archive.Score.Root ?? throw Reject(ScoreCorrectionRejection.AmbiguousScore, "The score has no root.");
            var parts = Children(scoreRoot, "part");
            var ids = parts.Select(part => part.Attribute("id")?.Value).ToArray();
            if (ids.Any(string.IsNullOrWhiteSpace) || ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
            {
                throw Reject(ScoreCorrectionRejection.AmbiguousScore, "The score has ambiguous part identifiers.");
            }

            foreach (var change in root.GetProperty("unsupportedChanges").EnumerateArray())
            {
                var target = change.GetProperty("target");
                XElement measure = FindMeasure(parts, target);
                if (target.GetProperty("noteIndex").ValueKind != JsonValueKind.Null)
                {
                    _ = FindNote(measure, target);
                }
            }

            var plan = new CorrectionPlan();
            foreach (var operation in root.GetProperty("operations").EnumerateArray())
            {
                plan.Add(Resolve(operation, parts, plan));
            }

            plan.TakeTimingSnapshots();
            var meterChanges = plan.Of(ScoreCorrectionKinds.MeasureTiming).Select(correction => correction.Measure).ToHashSet();
            foreach (var correction in plan.Of(ScoreCorrectionKinds.MeasureTiming))
            {
                ApplyMeasureTiming(correction);
            }

            Execute(plan);
            ValidateTimelines(parts, plan.TimingEdits);
            ValidateMeterChanges(parts, meterChanges);
            ExecuteDirectionsAndEndings(plan);
            SetTitle(scoreRoot, title + ScoreImageApi.ImprovedTitleSuffix);
            return SaveReadable(archive);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            throw Reject(ScoreCorrectionRejection.MalformedReview, "The review could not be read.", exception);
        }
        catch (OverflowException exception)
        {
            throw Reject(ScoreCorrectionRejection.InvalidTiming, "A corrected duration is out of range.", exception);
        }
    }

    /// <summary>Finds the operation's target on the unmodified baseline and claims what the operation changes.</summary>
    private static Correction Resolve(JsonElement operation, XElement[] parts, CorrectionPlan plan)
    {
        var target = operation.GetProperty("target");
        XElement measure = FindMeasure(parts, target);
        XElement note = FindNote(measure, target);
        string kind = operation.GetProperty("kind").GetString()!;
        var correction = new Correction(kind, operation.GetProperty("old"), operation.GetProperty("new"), note);
        switch (kind)
        {
            case ScoreCorrectionKinds.Pitch:
                plan.Claim(note, NoteAspect.Pitch);
                break;
            case ScoreCorrectionKinds.Fingering:
                plan.Claim(note, NoteAspect.Fingering);
                break;
            case ScoreCorrectionKinds.Rhythm:
                plan.Claim(note, NoteAspect.Rhythm);
                plan.AddTimingEdit(measure, note);
                break;
            case ScoreCorrectionKinds.Swap:
                plan.Claim(note, NoteAspect.Pitch);
                plan.Claim(note, NoteAspect.Kind);
                plan.Claim(note, NoteAspect.Ornament);
                break;
            case ScoreCorrectionKinds.Ornament:
                plan.Claim(note, NoteAspect.Ornament);
                break;
            case ScoreCorrectionKinds.RemoveTuplet:
                correction.Members = FindTupletGroup(note);
                foreach (var member in correction.Members)
                {
                    plan.Claim(member, NoteAspect.Rhythm);
                }

                plan.AddTimingEdit(measure, note);
                break;
            case ScoreCorrectionKinds.Insert:
                // An insertion claims nothing: its anchor may take other operations, and other insertions.
                plan.AddTimingEdit(measure, note);
                break;
            case ScoreCorrectionKinds.RemoveMark:
                // A mark removal claims nothing: removing a spurious slur is what lets the same review edit the note.
                correction.EndNote = ResolveSlurEnd(operation.GetProperty("old"), parts, target);
                break;
            case ScoreCorrectionKinds.Regroup:
                correction.Members = ResolveRegroup(measure, operation.GetProperty("old"), plan);
                break;
            case ScoreCorrectionKinds.OpeningTempo:
            case ScoreCorrectionKinds.OpeningPedal:
            case ScoreCorrectionKinds.Ending:
            case ScoreCorrectionKinds.MeasureTiming:
                // Measure-level operations are anchored to its first baseline note, but do not alter note timing.
                break;
            case ScoreCorrectionKinds.Delete:
                foreach (var aspect in Enum.GetValues<NoteAspect>())
                {
                    plan.Claim(note, aspect);
                }

                plan.Deleted.Add(note);
                if (!IsChordMember(note))
                {
                    // Deleting a chord member removes no time; deleting an event does.
                    plan.AddTimingEdit(measure, note);
                }

                break;
            default:
                throw Reject(ScoreCorrectionRejection.MalformedReview, "The review contains an unsupported operation.");
        }

        return correction;
    }

    private static void Execute(CorrectionPlan plan)
    {
        foreach (var correction in plan.Of(ScoreCorrectionKinds.RemoveMark))
        {
            ApplyMarkRemoval(correction.Note, correction.Old, correction.EndNote);
        }

        foreach (var correction in plan.Of(ScoreCorrectionKinds.Ornament))
        {
            ApplyOrnaments(correction.Note, correction.Old, correction.New);
        }

        foreach (var correction in plan.Of(ScoreCorrectionKinds.Rhythm))
        {
            ApplyRhythm(correction.Note, correction.Old, correction.New);
        }

        foreach (var correction in plan.Of(ScoreCorrectionKinds.RemoveTuplet))
        {
            ApplyTupletRemoval(correction.Members, correction.Old, correction.New);
        }

        foreach (var correction in plan.Of(ScoreCorrectionKinds.Swap))
        {
            ApplySwap(correction.Note, correction.Old, correction.New);
        }

        foreach (var correction in plan.Of(ScoreCorrectionKinds.Pitch))
        {
            ApplyPitch(correction.Note, correction.Old, correction.New);
        }

        foreach (var correction in plan.Of(ScoreCorrectionKinds.Fingering))
        {
            ApplyFingering(correction.Note, correction.Old, correction.New);
        }

        foreach (var correction in plan.Of(ScoreCorrectionKinds.Regroup))
        {
            ApplyRegroup(correction.Members, correction.New, plan.Deleted);
        }

        var lastInserted = new Dictionary<XElement, XElement>();
        foreach (var correction in plan.Of(ScoreCorrectionKinds.Insert))
        {
            if (plan.Regrouped.Contains(correction.Note))
            {
                throw Reject(ScoreCorrectionRejection.ConflictingOperations, "An insertion cannot be anchored to a regrouped event.");
            }

            ApplyInsertion(correction.Note, correction.New, lastInserted);
        }

        foreach (var correction in plan.Of(ScoreCorrectionKinds.Delete))
        {
            ApplyDeletion(correction.Note, correction.Old, plan.Deleted);
        }
    }

    private static XElement FindMeasure(XElement[] parts, JsonElement target) =>
        FindMeasure(parts, target.GetProperty("partId").GetString()!, target.GetProperty("measureIndex").GetInt32());

    private static XElement FindMeasure(XElement[] parts, string partId, int measureIndex)
    {
        var part = parts.SingleOrDefault(candidate => candidate.Attribute("id")?.Value == partId)
            ?? throw Reject(ScoreCorrectionRejection.MissingTarget, "The review references a missing part.");
        var measures = Children(part, "measure");
        return measureIndex < measures.Length
            ? measures[measureIndex]
            : throw Reject(ScoreCorrectionRejection.MissingTarget, "The review references a missing measure.");
    }

    private static XElement FindNote(XElement measure, JsonElement target) =>
        FindNote(measure, target.GetProperty("noteIndex").GetInt32());

    private static XElement FindNote(XElement measure, int noteIndex)
    {
        var notes = Children(measure, "note");
        return noteIndex < notes.Length
            ? notes[noteIndex]
            : throw Reject(ScoreCorrectionRejection.MissingTarget, "The review references a missing note.");
    }

    private static void ApplyPitch(XElement note, JsonElement oldValue, JsonElement newValue)
    {
        if (Children(note, "rest").Length != 0 || Children(note, "unpitched").Length != 0)
        {
            throw Reject(ScoreCorrectionRejection.ProtectedPitch, "Only a pitched note can take a pitch change.");
        }

        var pitch = Single(note, "pitch");
        if (Children(note, "tie").Length != 0 || Children(note, "accidental").Length != 0 ||
            note.Descendants().Any(element => element.Name.LocalName is "tied" or "glissando" or "slide"))
        {
            throw Reject(ScoreCorrectionRejection.ProtectedPitch, "This pitch cannot be changed safely.");
        }

        var step = Single(pitch, "step");
        var octave = Single(pitch, "octave");
        int alter = ReadAlter(pitch);
        string oldStep = oldValue.GetProperty("step").GetString()!;
        int oldOctave = oldValue.GetProperty("octave").GetInt32();
        int oldAlter = oldValue.GetProperty("alter").GetInt32();
        string newStep = newValue.GetProperty("step").GetString()!;
        int newOctave = newValue.GetProperty("octave").GetInt32();
        int newAlter = newValue.GetProperty("alter").GetInt32();
        if (step.Value != oldStep || ParseInt(octave) != oldOctave || alter != oldAlter)
        {
            throw Reject(ScoreCorrectionRejection.StaleValue, "The old pitch does not match the score.");
        }

        if (newAlter != oldAlter)
        {
            throw Reject(ScoreCorrectionRejection.AlterationChange, "A pitch change keeps the alteration.");
        }

        if (newStep == oldStep && newOctave == oldOctave)
        {
            throw Reject(ScoreCorrectionRejection.NoChange, "The pitch change does not change the pitch.");
        }

        step.Value = newStep;
        octave.Value = newOctave.ToString(CultureInfo.InvariantCulture);
    }

    private static void ApplyFingering(XElement note, JsonElement oldValue, JsonElement newValue)
    {
        if (Children(note, "pitch").Length != 1)
        {
            throw Reject(ScoreCorrectionRejection.ProtectedFingering, "Only a pitched note can take a fingering change.");
        }

        var notations = Children(note, "notations");
        var technical = notations.Length == 1 ? Children(notations[0], "technical") : [];
        var fingerings = technical.Length == 1 ? Children(technical[0], "fingering") : [];
        if (notations.Length > 1 || technical.Length > 1 || fingerings.Length > 1 || fingerings.Any(finger =>
            finger.HasElements || finger.Attributes().Any(attribute => attribute.Name.LocalName is "substitution" or "alternate")))
        {
            throw Reject(ScoreCorrectionRejection.ProtectedFingering, "This fingering cannot be changed safely.");
        }

        int? existing = fingerings.Length == 0 ? null : ParseFingering(fingerings[0]);
        int? expected = oldValue.ValueKind == JsonValueKind.Null ? null : oldValue.GetInt32();
        int? replacement = newValue.ValueKind == JsonValueKind.Null ? null : newValue.GetInt32();
        if (existing != expected)
        {
            throw Reject(ScoreCorrectionRejection.StaleValue, "The old fingering does not match the score.");
        }

        if (expected == replacement)
        {
            throw Reject(ScoreCorrectionRejection.NoChange, "The fingering change does not change the fingering.");
        }

        if (replacement is null)
        {
            fingerings[0].Remove();
            if (IsEmptyContainer(technical[0]))
            {
                technical[0].Remove();
                RemoveIfEmpty(notations[0]);
            }

            return;
        }

        if (fingerings.Length != 0)
        {
            fingerings[0].Value = replacement.Value.ToString(CultureInfo.InvariantCulture);
            return;
        }

        AddFingering(note, notations.Length == 0 ? null : notations[0], technical.Length == 0 ? null : technical[0], replacement.Value);
    }

    /// <summary>Adds a fingering to a note without one, creating its <c>notations</c> and <c>technical</c> where needed.</summary>
    private static void AddFingering(XElement note, XElement? notations, XElement? technical, int finger)
    {
        XNamespace ns = note.Name.Namespace;
        if (notations is null)
        {
            notations = new XElement(ns + "notations");
            var successor = note.Elements().FirstOrDefault(element => element.Name.LocalName is "lyric" or "play" or "listen");
            if (successor is null)
            {
                note.Add(notations);
            }
            else
            {
                successor.AddBeforeSelf(notations);
            }
        }

        if (technical is null)
        {
            technical = new XElement(ns + "technical");
            notations.Add(technical);
        }

        technical.Add(new XElement(ns + "fingering", finger));
    }

    private static void ApplyRhythm(XElement note, JsonElement oldValue, JsonElement newValue)
    {
        if (note.Elements().Any(element => element.Name.LocalName is "time-modification" or "tie" or "grace") ||
            (Children(note, "beam").Length > 0 &&
                oldValue.GetProperty("type").GetString() != newValue.GetProperty("type").GetString()) ||
            note.Descendants().Any(element => element.Name.LocalName is "tied" or "tuplet" or "slur") ||
            IsMeasureRest(note))
        {
            throw Reject(ScoreCorrectionRejection.ProtectedRhythm, "This rhythm cannot be changed safely.");
        }

        if (!HasRhythm(note, oldValue))
        {
            throw Reject(ScoreCorrectionRejection.StaleValue, "The old rhythm does not match the score.");
        }

        if (IsSameRhythm(oldValue, newValue))
        {
            throw Reject(ScoreCorrectionRejection.NoChange, "The rhythm change does not change the rhythm.");
        }

        SetRhythm(note, newValue);
    }

    /// <summary>Whether the note's duration, type and dots are the rhythm value's.</summary>
    private static bool HasRhythm(XElement note, JsonElement value) =>
        ParseInt(Single(note, "duration")) == value.GetProperty("duration").GetInt32() &&
        Single(note, "type").Value == value.GetProperty("type").GetString() &&
        Children(note, "dot").Length == value.GetProperty("dots").GetInt32();

    private static bool IsSameRhythm(JsonElement first, JsonElement second) =>
        first.GetProperty("duration").GetInt32() == second.GetProperty("duration").GetInt32() &&
        first.GetProperty("type").GetString() == second.GetProperty("type").GetString() &&
        first.GetProperty("dots").GetInt32() == second.GetProperty("dots").GetInt32();

    /// <summary>Writes a rhythm value into an existing note, keeping the positioning of the dots it keeps.</summary>
    private static void SetRhythm(XElement note, JsonElement value)
    {
        var type = Single(note, "type");
        var dots = Children(note, "dot");
        int newDots = value.GetProperty("dots").GetInt32();
        Single(note, "duration").Value = value.GetProperty("duration").GetInt32().ToString(CultureInfo.InvariantCulture);
        type.Value = value.GetProperty("type").GetString()!;
        foreach (var dot in dots.Skip(newDots))
        {
            dot.Remove();
        }

        if (newDots > dots.Length)
        {
            XElement insertAfter = dots.Length == 0 ? type : dots[^1];
            for (int index = dots.Length; index < newDots; index++)
            {
                var added = new XElement(note.Name.Namespace + "dot");
                insertAfter.AddAfterSelf(added);
                insertAfter = added;
            }
        }
    }

    private static byte[] SaveReadable(MusicXmlArchive archive)
    {
        try
        {
            byte[] result = archive.Save();
            using var stream = new MemoryStream(result, writable: false);
            _ = new MusicXmlScoreReader().Read(stream, "improved.mxl");
            return result;
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException or ArgumentException)
        {
            throw Reject(ScoreCorrectionRejection.UnreadableResult, "The corrected score could not be read.", exception);
        }
    }

    private static void SetTitle(XElement root, string title)
    {
        XNamespace ns = root.Name.Namespace;
        var works = Children(root, "work");
        var movements = Children(root, "movement-title");
        if (works.Length > 1 || movements.Length > 1)
        {
            throw Reject(ScoreCorrectionRejection.AmbiguousScore, "Ambiguous score titles.");
        }

        XElement work;
        if (works.Length == 0)
        {
            work = new XElement(ns + "work");
            root.AddFirst(work);
        }
        else
        {
            work = works[0];
        }

        var workTitles = Children(work, "work-title");
        if (workTitles.Length > 1)
        {
            throw Reject(ScoreCorrectionRejection.AmbiguousScore, "Ambiguous score titles.");
        }

        if (workTitles.Length == 0)
        {
            XElement newTitle = new(ns + "work-title", title);
            var opus = Children(work, "opus").FirstOrDefault();
            if (opus is null)
            {
                work.Add(newTitle);
            }
            else
            {
                opus.AddBeforeSelf(newTitle);
            }
        }
        else
        {
            workTitles[0].Value = title;
        }

        if (movements.Length == 0)
        {
            var number = Children(root, "movement-number");
            if (number.Length > 1)
            {
                throw Reject(ScoreCorrectionRejection.AmbiguousScore, "Ambiguous movement numbers.");
            }

            (number.Length == 0 ? work : number[0]).AddAfterSelf(new XElement(ns + "movement-title", title));
        }
        else
        {
            movements[0].Value = title;
        }
    }

    private static ScoreCorrectionException Reject(
        ScoreCorrectionRejection reason, string message, Exception? innerException = null) =>
        new(reason, message, innerException);

    private static XElement[] Children(XElement element, string name) =>
        element.Elements().Where(child => child.Name.LocalName == name).ToArray();

    private static bool IsEmptyContainer(XElement element) =>
        !element.HasAttributes && element.Nodes().All(node => node is XText text && string.IsNullOrWhiteSpace(text.Value));

    private static void RemoveIfEmpty(XElement element)
    {
        if (IsEmptyContainer(element))
        {
            element.Remove();
        }
    }

    private static bool IsMeasureRest(XElement note) =>
        Children(note, "rest").Any(rest => rest.Attribute("measure")?.Value == "yes");

    private static bool IsChordMember(XElement note) => Children(note, "chord").Length != 0;

    private static bool IsGrace(XElement note) => Children(note, "grace").Length != 0;

    private static XElement Single(XElement element, string name)
    {
        var children = Children(element, name);
        return children.Length == 1
            ? children[0]
            : throw Reject(ScoreCorrectionRejection.AmbiguousScore, $"Missing or ambiguous {name}.");
    }

    private static int ReadAlter(XElement pitch)
    {
        var alters = Children(pitch, "alter");
        return alters.Length switch
        {
            0 => 0,
            1 => ParseInt(alters[0]),
            _ => throw Reject(ScoreCorrectionRejection.AmbiguousScore, "The pitch has more than one alteration."),
        };
    }

    private static int ParseInt(XElement element) =>
        int.TryParse(element.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            ? value
            : throw Reject(ScoreCorrectionRejection.AmbiguousScore, $"The {element.Name.LocalName} value is not an integer.");

    private static int ParseFingering(XElement element) =>
        int.TryParse(element.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            ? value
            : throw Reject(ScoreCorrectionRejection.ProtectedFingering, "The fingering is not a single finger number.");

    private static int? TryParsePositive(XElement element) =>
        int.TryParse(element.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) && value > 0 ? value : null;

    private static Voice GetVoice(XElement note) =>
        new(Children(note, "staff").FirstOrDefault()?.Value ?? "1", Children(note, "voice").FirstOrDefault()?.Value ?? "1");

    private readonly record struct Voice(string Staff, string Number);

    /// <summary>The parts of one note an operation changes; two operations may not change the same part.</summary>
    private enum NoteAspect
    {
        Pitch,
        Rhythm,
        Fingering,
        Ornament,

        /// <summary>Whether the event is a rest or a note.</summary>
        Kind,

        /// <summary>Whether the event exists at all.</summary>
        Existence,

        /// <summary>Where the event stands: its voice, staff and position in the measure.</summary>
        Placement,
    }

    /// <summary>One operation resolved on the unmodified baseline.</summary>
    private sealed class Correction(string kind, JsonElement oldValue, JsonElement newValue, XElement note)
    {
        internal string Kind { get; } = kind;

        internal JsonElement Old { get; } = oldValue;

        internal JsonElement New { get; } = newValue;

        internal XElement Note { get; } = note;

        internal XElement Measure { get; } = note.Parent!;

        /// <summary>For a removed tuplet: every note of the group, in XML order; for a regroup: its events, in their new order.</summary>
        internal IReadOnlyList<XElement> Members { get; set; } = [];

        /// <summary>For a removed slur: the note where it stops.</summary>
        internal XElement? EndNote { get; set; }
    }

    /// <summary>The resolved operations of one review, what each claims, and the measures whose timing they change.</summary>
    private sealed class CorrectionPlan
    {
        private readonly List<Correction> corrections = [];
        private readonly HashSet<(XElement Note, NoteAspect Aspect)> claims = [];

        internal Dictionary<XElement, MeasureEdit> TimingEdits { get; } = [];

        internal HashSet<XElement> Deleted { get; } = [];

        /// <summary>Every note a regroup moves, chord members included.</summary>
        internal HashSet<XElement> Regrouped { get; } = [];

        internal void Add(Correction correction) => corrections.Add(correction);

        internal IEnumerable<Correction> Of(string kind) => corrections.Where(correction => correction.Kind == kind);

        internal void Claim(XElement note, NoteAspect aspect)
        {
            if (!claims.Add((note, aspect)))
            {
                throw Reject(ScoreCorrectionRejection.ConflictingOperations, "Two operations change the same part of one note.");
            }
        }

        /// <summary>Records that the note's voice is re-timed, in a measure that must allow it.</summary>
        internal void AddTimingEdit(XElement measure, XElement note)
        {
            if (measure.Attribute("implicit")?.Value == "yes")
            {
                throw Reject(ScoreCorrectionRejection.UnsupportedMeasure, "Timing changes in implicit measures are unsupported.");
            }

            if (!TimingEdits.TryGetValue(measure, out var edit))
            {
                edit = new MeasureEdit();
                TimingEdits.Add(measure, edit);
            }

            edit.Voices.Add(GetVoice(note));
        }

        /// <summary>Records the baseline timing of every measure with a timing edit, before anything changes.</summary>
        internal void TakeTimingSnapshots()
        {
            foreach (var (measure, edit) in TimingEdits)
            {
                edit.Baseline = Snapshot(measure);
            }
        }
    }
}
