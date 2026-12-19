using System.Text.Json;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>Removing a spurious slur, with every element of it, or a spurious articulation from one note.</summary>
internal sealed partial class MusicXmlCorrectionPatcher
{
    private const string DefaultSlurNumber = "1";

    private static void ApplyOrnaments(XElement note, JsonElement oldValue, JsonElement newValue)
    {
        XElement[] notations = Children(note, "notations");
        XElement[] containers = notations.SelectMany(notation => Children(notation, "ornaments")).ToArray();
        XElement[] marks = containers.SelectMany(container => container.Elements()).ToArray();
        if (IsGrace(note) || Children(note, "pitch").Length != 1 || notations.Length > 1 || containers.Length > 1 ||
            marks.Any(mark => !ScoreCorrectionKinds.OrnamentMarks.Contains(mark.Name.LocalName, StringComparer.Ordinal)) ||
            note.Descendants().Any(mark => mark.Name.LocalName == "accidental-mark"))
        {
            throw Reject(ScoreCorrectionRejection.ProtectedMark, "Only standalone ornaments on pitched notes can be corrected.");
        }

        var oldMarks = oldValue.EnumerateArray().Select(mark => mark.GetString()!).ToHashSet(StringComparer.Ordinal);
        var newMarks = newValue.EnumerateArray().Select(mark => mark.GetString()!).ToHashSet(StringComparer.Ordinal);
        if (marks.Length != oldMarks.Count || !oldMarks.SetEquals(marks.Select(mark => mark.Name.LocalName)))
        {
            throw Reject(ScoreCorrectionRejection.StaleValue, "The old ornaments do not match the note.");
        }

        if (oldMarks.SetEquals(newMarks))
        {
            throw Reject(ScoreCorrectionRejection.NoChange, "The ornaments are unchanged.");
        }

        XNamespace ns = note.Name.Namespace;
        XElement notation = notations.SingleOrDefault() ?? new XElement(ns + "notations");
        XElement container = containers.SingleOrDefault() ?? new XElement(ns + "ornaments");
        foreach (var mark in marks.Where(mark => !newMarks.Contains(mark.Name.LocalName)))
        {
            mark.Remove();
        }

        foreach (string mark in newMarks.Except(oldMarks))
        {
            container.Add(new XElement(ns + mark));
        }

        if (container.Parent is null && container.HasElements)
        {
            notation.Add(container);
        }

        if (notation.Parent is null)
        {
            note.Add(notation);
        }

        if (container.Parent is not null)
        {
            RemoveIfEmpty(container);
        }

        RemoveEmptyNotations(note);
    }

    /// <summary>For a slur removal, the note where the review says the slur stops, found on the unmodified baseline.</summary>
    private static XElement? ResolveSlurEnd(JsonElement oldValue, XElement[] parts, JsonElement target)
    {
        if (oldValue.GetProperty("mark").GetString() != ScoreCorrectionKinds.Slur)
        {
            return null;
        }

        var end = oldValue.GetProperty("end");
        XElement measure = FindMeasure(parts, target.GetProperty("partId").GetString()!, end.GetProperty("measureIndex").GetInt32());
        return FindNote(measure, end.GetProperty("noteIndex").GetInt32());
    }

    private static void ApplyMarkRemoval(XElement note, JsonElement oldValue, XElement? end)
    {
        string mark = oldValue.GetProperty("mark").GetString()!;
        if (end is not null)
        {
            RemoveSlur(note, end);
            return;
        }

        var marks = Children(note, "notations").SelectMany(notation => Children(notation, "articulations"))
            .SelectMany(articulations => Children(articulations, mark)).ToArray();
        switch (marks.Length)
        {
            case 0:
                throw Reject(ScoreCorrectionRejection.StaleValue, "The note does not carry the mark.");
            case > 1:
                throw Reject(ScoreCorrectionRejection.ProtectedMark, "The note carries the mark more than once.");
        }

        XElement articulations = marks[0].Parent!;
        marks[0].Remove();
        RemoveIfEmpty(articulations);
        RemoveEmptyNotations(note);
    }

    /// <summary>Removes the one slur that starts at <paramref name="start"/> and stops at <paramref name="end"/>.</summary>
    private static void RemoveSlur(XElement start, XElement end)
    {
        var traces = SlurElements(start, "start").Select(slur => FollowSlur(start, slur)).ToArray();
        var matches = traces.Where(trace => trace.Stop == end).ToArray();
        if (matches.Length > 1)
        {
            throw Reject(ScoreCorrectionRejection.ProtectedMark, "Two slurs run from the target to the same note.");
        }

        if (matches.Length == 0)
        {
            throw traces.Any(trace => trace.IsAmbiguous)
                ? Reject(ScoreCorrectionRejection.ProtectedMark, "The slur's number starts again before it stops.")
                : Reject(ScoreCorrectionRejection.StaleValue, "No slur runs from the target to the given note.");
        }

        var notes = matches[0].Elements.Select(slur => slur.Ancestors().First(ancestor => ancestor.Name.LocalName == "note")).ToArray();
        foreach (var slur in matches[0].Elements)
        {
            slur.Remove();
        }

        foreach (var note in notes.Distinct())
        {
            RemoveEmptyNotations(note);
        }
    }

    /// <summary>
    /// Follows a slur from its start element through the part, by number, to the next stop of that number; the trace is
    /// ambiguous when the number starts again first, and has no stop when the part ends first.
    /// </summary>
    private static SlurTrace FollowSlur(XElement startNote, XElement startSlur)
    {
        string number = SlurNumber(startSlur);
        XElement part = startNote.Ancestors().First(ancestor => ancestor.Name.LocalName == "part");
        var elements = new List<XElement> { startSlur };
        bool isAfterStart = false;
        foreach (var note in part.Descendants().Where(element => element.Name.LocalName == "note"))
        {
            if (!isAfterStart)
            {
                isAfterStart = note == startNote;
                continue;
            }

            foreach (var slur in SlurElements(note, null).Where(slur => SlurNumber(slur) == number))
            {
                switch (slur.Attribute("type")?.Value)
                {
                    case "continue":
                        elements.Add(slur);
                        break;
                    case "stop":
                        elements.Add(slur);
                        return new SlurTrace(elements, note, IsAmbiguous: false);
                    default:
                        return new SlurTrace([], null, IsAmbiguous: true);
                }
            }
        }

        return new SlurTrace([], null, IsAmbiguous: false);
    }

    /// <summary>The note's slur notations, optionally only those of one type.</summary>
    private static IEnumerable<XElement> SlurElements(XElement note, string? type) =>
        Children(note, "notations").SelectMany(notation => Children(notation, "slur"))
            .Where(slur => type is null || slur.Attribute("type")?.Value == type);

    private static string SlurNumber(XElement slur) => slur.Attribute("number")?.Value ?? DefaultSlurNumber;

    private static void RemoveEmptyNotations(XElement note)
    {
        foreach (var notation in Children(note, "notations"))
        {
            RemoveIfEmpty(notation);
        }
    }

    /// <param name="Elements">The slur's start, continue and stop elements, in order; empty without a stop.</param>
    /// <param name="Stop">The note carrying the stop, or null.</param>
    private sealed record SlurTrace(IReadOnlyList<XElement> Elements, XElement? Stop, bool IsAmbiguous);
}
