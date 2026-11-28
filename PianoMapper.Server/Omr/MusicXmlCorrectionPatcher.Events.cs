using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>Operations that change what an event is: swapping a rest and a note, inserting and deleting events.</summary>
internal sealed partial class MusicXmlCorrectionPatcher
{
    /// <summary>The notations a note loses when it becomes a rest. Any other notation but a tuplet refuses the swap.</summary>
    private static readonly FrozenSet<string> PitchedNotations = new[] { "technical", "articulations" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Note children that only a pitched note has; a note that becomes a rest loses them.</summary>
    private static readonly FrozenSet<string> PitchedNoteChildren =
        new[] { "stem", "notehead", "notehead-text", "accidental" }.ToFrozenSet(StringComparer.Ordinal);

    private static void ApplySwap(XElement note, JsonElement oldValue, JsonElement newValue)
    {
        if (IsGrace(note) || IsChordMember(note) || HasChordMembers(note) || IsMeasureRest(note) ||
            Children(note, "unpitched").Length != 0 ||
            note.Elements().Any(element => element.Name.LocalName is "beam" or "tie") ||
            note.Descendants().Any(element => element.Name.LocalName is "tied" or "slur"))
        {
            throw Reject(ScoreCorrectionRejection.ProtectedSwap, "This event cannot change between rest and note.");
        }

        XNamespace ns = note.Name.Namespace;
        if (newValue.ValueKind == JsonValueKind.Null)
        {
            if (Children(note, "pitch").Length == 0 || !HasPitch(Single(note, "pitch"), oldValue))
            {
                throw Reject(ScoreCorrectionRejection.StaleValue, "The old pitch does not match the score.");
            }

            var notations = Children(note, "notations");
            if (Children(note, "lyric").Length != 0 || notations.SelectMany(notation => notation.Elements())
                .Any(mark => !PitchedNotations.Contains(mark.Name.LocalName) && mark.Name.LocalName != "tuplet"))
            {
                throw Reject(ScoreCorrectionRejection.ProtectedSwap, "This note carries marks a rest cannot keep.");
            }

            Single(note, "pitch").ReplaceWith(new XElement(ns + "rest"));
            note.Elements().Where(element => PitchedNoteChildren.Contains(element.Name.LocalName)).Remove();
            foreach (var notation in notations)
            {
                notation.Elements().Where(mark => PitchedNotations.Contains(mark.Name.LocalName)).Remove();
                RemoveIfEmpty(notation);
            }

            return;
        }

        if (Children(note, "rest").Length == 0 || oldValue.ValueKind != JsonValueKind.Null)
        {
            throw Reject(ScoreCorrectionRejection.StaleValue, "The target is not a rest.");
        }

        Single(note, "rest").ReplaceWith(CreatePitch(ns, newValue));
    }

    /// <param name="lastInserted">Per anchor, the event last inserted after it, so the next one follows that event.</param>
    private static void ApplyInsertion(XElement anchor, JsonElement value, Dictionary<XElement, XElement> lastInserted)
    {
        if (IsChordMember(anchor) || IsGrace(anchor))
        {
            throw Reject(ScoreCorrectionRejection.ProtectedInsertion, "A new event cannot be anchored to a chord member or grace note.");
        }

        XElement[] chord = [anchor, .. FollowingChordMembers(anchor)];
        bool isAfter = value.GetProperty("position").GetString() == ScoreCorrectionKinds.After;
        if (isAfter ? IsFollowingGapSpanned(chord) : IsPrecedingGapSpanned(chord))
        {
            throw Reject(ScoreCorrectionRejection.ProtectedInsertion, "A beam, tie, tuplet or grace note spans the insertion point.");
        }

        XElement inserted = CreateEvent(anchor, value);
        if (isAfter)
        {
            (lastInserted.GetValueOrDefault(anchor) ?? chord[^1]).AddAfterSelf(inserted);
            lastInserted[anchor] = inserted;
        }
        else
        {
            anchor.AddBeforeSelf(inserted);
        }
    }

    /// <summary>Whether a beam, tie or tuplet continues from this chord to the next event.</summary>
    private static bool IsFollowingGapSpanned(XElement[] chord) =>
        chord.Any(note => HasBeam(note, "begin", "continue") || HasTie(note, "start")) || IsInsideTuplet(chord[0], "stop");

    /// <summary>Whether a beam, tie or tuplet reaches this chord from the previous event, or a grace note leads into it.</summary>
    private static bool IsPrecedingGapSpanned(XElement[] chord) =>
        chord.Any(note => HasBeam(note, "continue", "end") || HasTie(note, "stop")) || IsInsideTuplet(chord[0], "start") ||
        IsAfterGraceNote(chord[0]);

    private static bool HasBeam(XElement note, params string[] values) =>
        Children(note, "beam").Any(beam => values.Contains(beam.Value.Trim(), StringComparer.Ordinal));

    /// <summary>A tie or tied notation of the given type; <c>continue</c> both ends one tie and starts the next.</summary>
    private static bool HasTie(XElement note, string type) => Children(note, "tie")
        .Concat(note.Descendants().Where(element => element.Name.LocalName == "tied"))
        .Any(tie => tie.Attribute("type")?.Value is { } value && (value == type || value == "continue"));

    /// <summary>Whether the note is a tuplet member whose group does not start (or stop) at it.</summary>
    private static bool IsInsideTuplet(XElement note, string edge) =>
        Children(note, "time-modification").Length != 0 &&
        !note.Descendants().Any(element => element.Name.LocalName == "tuplet" && element.Attribute("type")?.Value == edge);

    private static bool IsAfterGraceNote(XElement note)
    {
        foreach (var element in note.ElementsBeforeSelf().Reverse())
        {
            switch (element.Name.LocalName)
            {
                case "note":
                    return IsGrace(element);
                case "backup" or "forward":
                    return false;
            }
        }

        return false;
    }

    /// <summary>A new note or rest in the anchor's staff and voice, with only the values the operation gives.</summary>
    private static XElement CreateEvent(XElement anchor, JsonElement value)
    {
        XNamespace ns = anchor.Name.Namespace;
        var pitch = value.GetProperty("pitch");
        var note = new XElement(ns + "note",
            pitch.ValueKind == JsonValueKind.Null ? new XElement(ns + "rest") : CreatePitch(ns, pitch),
            new XElement(ns + "duration", value.GetProperty("duration").GetInt32().ToString(CultureInfo.InvariantCulture)),
            CopyOf(anchor, "voice"),
            new XElement(ns + "type", value.GetProperty("type").GetString()),
            Enumerable.Range(0, value.GetProperty("dots").GetInt32()).Select(_ => new XElement(ns + "dot")),
            CopyOf(anchor, "staff"));
        if (value.GetProperty("fingering").ValueKind != JsonValueKind.Null)
        {
            AddFingering(note, null, null, value.GetProperty("fingering").GetInt32());
        }

        return note;
    }

    private static XElement? CopyOf(XElement note, string name) =>
        Children(note, name).FirstOrDefault() is { } element ? new XElement(element.Name, element.Value) : null;

    /// <param name="deleted">Every note the review deletes, so a chord's first note can go only with all its members.</param>
    private static void ApplyDeletion(XElement note, JsonElement oldValue, IReadOnlySet<XElement> deleted)
    {
        if (IsGrace(note) || IsMeasureRest(note) ||
            note.Elements().Any(element => element.Name.LocalName is "tie" or "beam" or "time-modification") ||
            note.Descendants().Any(element => element.Name.LocalName is "tied" or "slur" or "tuplet" or "glissando" or "slide") ||
            (!IsChordMember(note) && FollowingChordMembers(note).Any(member => !deleted.Contains(member))))
        {
            throw Reject(ScoreCorrectionRejection.ProtectedDeletion, "This event cannot be deleted safely.");
        }

        if (!IsEvent(note, oldValue))
        {
            throw Reject(ScoreCorrectionRejection.StaleValue, "The old event does not match the score.");
        }

        note.Remove();
    }

    /// <summary>Whether the note is the event value: the same pitch (or a rest for a null pitch) and rhythm.</summary>
    private static bool IsEvent(XElement note, JsonElement value)
    {
        var pitch = value.GetProperty("pitch");
        var pitches = Children(note, "pitch");
        bool isSameKind = pitch.ValueKind == JsonValueKind.Null
            ? Children(note, "rest").Length == 1 && pitches.Length == 0
            : pitches.Length == 1 && HasPitch(pitches[0], pitch);
        return isSameKind && HasRhythm(note, value);
    }

    private static bool HasPitch(XElement pitch, JsonElement value) =>
        Single(pitch, "step").Value == value.GetProperty("step").GetString() &&
        ReadAlter(pitch) == value.GetProperty("alter").GetInt32() &&
        ParseInt(Single(pitch, "octave")) == value.GetProperty("octave").GetInt32();

    private static XElement CreatePitch(XNamespace ns, JsonElement value)
    {
        int alter = value.GetProperty("alter").GetInt32();
        return new XElement(ns + "pitch",
            new XElement(ns + "step", value.GetProperty("step").GetString()),
            alter == 0 ? null : new XElement(ns + "alter", alter.ToString(CultureInfo.InvariantCulture)),
            new XElement(ns + "octave", value.GetProperty("octave").GetInt32().ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>The chord members that follow a note, which share its onset.</summary>
    private static IEnumerable<XElement> FollowingChordMembers(XElement note)
    {
        foreach (var element in note.ElementsAfterSelf())
        {
            string name = element.Name.LocalName;
            if (name is "backup" or "forward" || (name == "note" && !IsChordMember(element)))
            {
                yield break;
            }

            if (name == "note")
            {
                yield return element;
            }
        }
    }

    private static bool HasChordMembers(XElement note) => !IsChordMember(note) && FollowingChordMembers(note).Any();
}
