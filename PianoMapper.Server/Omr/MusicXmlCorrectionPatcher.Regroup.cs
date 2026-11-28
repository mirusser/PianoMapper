using System.Text.Json;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>
/// Regrouping events that Audiveris split over several voices, each placed by a backup and a forward, back into one voice
/// in order: the events follow the target, take its staff and voice, and take their new rhythms.
/// </summary>
internal sealed partial class MusicXmlCorrectionPatcher
{
    /// <summary>
    /// Finds the regroup's events on the unmodified baseline, checks their old values, and claims the rhythm and placement
    /// of each event and chord member it moves.
    /// </summary>
    private static IReadOnlyList<XElement> ResolveRegroup(XElement measure, JsonElement oldValue, CorrectionPlan plan)
    {
        var events = new List<XElement>();
        foreach (var item in oldValue.EnumerateArray())
        {
            XElement head = FindNote(measure, item.GetProperty("noteIndex").GetInt32());
            if (IsChordMember(head) || IsGrace(head) || IsMeasureRest(head))
            {
                throw Reject(ScoreCorrectionRejection.ProtectedRegroup,
                    "A regroup cannot move a chord member, grace note or whole-measure rest on its own.");
            }

            if (!IsEvent(head, item))
            {
                throw Reject(ScoreCorrectionRejection.StaleValue, "A regrouped event does not match the score.");
            }

            events.Add(head);
        }

        foreach (var head in events)
        {
            foreach (var note in WithChordMembers(head))
            {
                plan.Claim(note, NoteAspect.Rhythm);
                plan.Claim(note, NoteAspect.Placement);
                plan.Regrouped.Add(note);
            }

            // The rebuilt voice is the target's; every voice an event leaves is re-timed too.
            plan.AddTimingEdit(measure, head);
        }

        return events;
    }

    /// <param name="events">The events in their new order; the first is the target.</param>
    /// <param name="rhythms">One new rhythm per event.</param>
    /// <param name="deleted">Every note the review deletes, which need not be listed although in the target's voice.</param>
    private static void ApplyRegroup(IReadOnlyList<XElement> events, JsonElement rhythms, IReadOnlySet<XElement> deleted)
    {
        XElement target = events[0];
        XElement measure = target.Parent!;
        var groups = events.Select(head => WithChordMembers(head).ToArray()).ToArray();
        CheckRegroupable(measure, target, groups, deleted);

        var emptiedRuns = events.Skip(1).Select(RunStart).ToHashSet();
        bool leavesFirstRun = emptiedRuns.Contains(null) && RunStart(target) is not null;
        XElement insertAfter = groups[0][^1];
        foreach (var group in groups.Skip(1))
        {
            foreach (var note in group)
            {
                note.Remove();
                SetPlacement(note, target);
                insertAfter.AddAfterSelf(note);
                insertAfter = note;
            }
        }

        if (leavesFirstRun && !RunElements(null, measure).Any(element => element.Name.LocalName == "note"))
        {
            throw Reject(ScoreCorrectionRejection.ProtectedRegroup, "A regroup cannot empty the measure's first segment.");
        }

        foreach (var backup in emptiedRuns.OfType<XElement>())
        {
            var run = RunElements(backup, measure).ToArray();
            if (run.All(element => element.Name.LocalName is "backup" or "forward"))
            {
                // Only the backup and forwards that placed the moved notes are left: the segment has no purpose any more.
                foreach (var element in run)
                {
                    element.Remove();
                }
            }
        }

        var newRhythms = rhythms.EnumerateArray().ToArray();
        for (int index = 0; index < groups.Length; index++)
        {
            foreach (var note in groups[index])
            {
                SetRhythm(note, newRhythms[index]);
            }
        }
    }

    /// <summary>Refuses what a regroup cannot carry: beams, ties, tuplets, slurs, grace notes, and unlisted voice events.</summary>
    private static void CheckRegroupable(XElement measure, XElement target, XElement[][] groups, IReadOnlySet<XElement> deleted)
    {
        var moved = groups.SelectMany(group => group).ToArray();
        if (moved.Any(note => note.Elements().Any(element => element.Name.LocalName is "beam" or "tie" or "time-modification") ||
            note.Descendants().Any(element => element.Name.LocalName is "tied" or "tuplet" or "slur" or "glissando" or "slide")))
        {
            throw Reject(ScoreCorrectionRejection.ProtectedRegroup, "A regrouped event is beamed, tied, slurred or a tuplet member.");
        }

        var voices = groups.Select(group => GetVoice(group[0])).ToHashSet();
        var listed = groups.Select(group => group[0]).ToHashSet();
        Voice targetVoice = GetVoice(target);
        foreach (var note in Children(measure, "note").Where(note => !IsChordMember(note)))
        {
            if (IsGrace(note) ? voices.Contains(GetVoice(note)) : GetVoice(note) == targetVoice && !listed.Contains(note) && !deleted.Contains(note))
            {
                throw Reject(ScoreCorrectionRejection.ProtectedRegroup,
                    "The target's voice has an unlisted event, or a grace note belongs to a regrouped voice.");
            }
        }

        foreach (string name in (string[])["staff", "voice"])
        {
            int expected = Children(target, name).Length;
            if (expected > 1 || moved.Any(note => Children(note, name).Length != expected))
            {
                throw Reject(ScoreCorrectionRejection.ProtectedRegroup, $"The regrouped notes' {name} elements differ from the target's.");
            }
        }
    }

    /// <summary>Gives a moved note the target's staff and voice.</summary>
    private static void SetPlacement(XElement note, XElement target)
    {
        foreach (string name in (string[])["staff", "voice"])
        {
            if (Children(target, name).FirstOrDefault() is { } value)
            {
                Single(note, name).Value = value.Value;
            }
        }
    }

    /// <summary>The backup that starts the element's segment of the measure, or null for the measure's first segment.</summary>
    private static XElement? RunStart(XElement element) =>
        element.ElementsBeforeSelf().LastOrDefault(sibling => sibling.Name.LocalName == "backup");

    /// <summary>The elements of the segment starting at <paramref name="start"/> (the first segment for null), through the next backup.</summary>
    private static IEnumerable<XElement> RunElements(XElement? start, XElement measure)
    {
        if (start is not null)
        {
            yield return start;
        }

        foreach (var element in start?.ElementsAfterSelf() ?? measure.Elements())
        {
            if (element.Name.LocalName == "backup")
            {
                yield break;
            }

            yield return element;
        }
    }

    /// <summary>The note and the chord members that follow it.</summary>
    private static IEnumerable<XElement> WithChordMembers(XElement head) => [head, .. FollowingChordMembers(head)];
}
