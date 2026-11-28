using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>Removing a false tuplet: a group of notes that a <c>tuplet</c> start and stop enclose.</summary>
internal sealed partial class MusicXmlCorrectionPatcher
{
    /// <summary>
    /// The notes of the tuplet group the target starts, in XML order and with the last chord's members, from the
    /// unmodified baseline. Refuses a group that removing could not leave consistent.
    /// </summary>
    private static XElement[] FindTupletGroup(XElement first)
    {
        var marks = TupletMarks(first);
        var starts = marks.Where(mark => mark.Attribute("type")?.Value == "start").ToArray();
        if (IsGrace(first) || IsChordMember(first) || starts.Length != 1)
        {
            throw Reject(ScoreCorrectionRejection.ProtectedTuplet, "The target does not start one tuplet.");
        }

        string number = TupletNumber(starts[0]);
        bool IsOwnStop(XElement mark) => mark.Attribute("type")?.Value == "stop" && TupletNumber(mark) == number;
        if (marks.Except(starts).Any(mark => !IsOwnStop(mark)))
        {
            throw Reject(ScoreCorrectionRejection.ProtectedTuplet, "The tuplet is nested in or holds another tuplet.");
        }

        var members = new List<XElement> { first };
        bool isStopped = marks.Any(IsOwnStop);
        var voice = GetVoice(first);
        foreach (var element in isStopped ? Enumerable.Empty<XElement>() : first.ElementsAfterSelf())
        {
            string name = element.Name.LocalName;
            if (name is "backup" or "forward")
            {
                throw Reject(ScoreCorrectionRejection.ProtectedTuplet, "A backup or forward interrupts the tuplet.");
            }

            if (name != "note")
            {
                continue;
            }

            var memberMarks = TupletMarks(element);
            if (IsGrace(element) || GetVoice(element) != voice || memberMarks.Any(mark => !IsOwnStop(mark)))
            {
                throw Reject(ScoreCorrectionRejection.ProtectedTuplet, "The tuplet holds a grace note, another voice or tuplet.");
            }

            members.Add(element);
            if (memberMarks.Length != 0)
            {
                isStopped = true;
                break;
            }
        }

        if (!isStopped)
        {
            throw Reject(ScoreCorrectionRejection.ProtectedTuplet, "The tuplet does not stop in this measure.");
        }

        members.AddRange(FollowingChordMembers(members[^1]));
        var ratios = members.Select(TupletRatio).Distinct().ToArray();
        if (ratios.Length != 1 || ratios[0] is null)
        {
            throw Reject(ScoreCorrectionRejection.ProtectedTuplet, "The tuplet's members do not share one plain time modification.");
        }

        return [.. members];
    }

    /// <summary>Makes the group plain notes with the new rhythms: no time modification and no tuplet notation.</summary>
    private static void ApplyTupletRemoval(IReadOnlyList<XElement> members, JsonElement oldValues, JsonElement newValues)
    {
        if (oldValues.GetArrayLength() != members.Count || members.Where((member, index) => !HasRhythm(member, oldValues[index])).Any())
        {
            throw Reject(ScoreCorrectionRejection.StaleValue, "The old rhythms do not match the tuplet.");
        }

        if (newValues.GetArrayLength() != members.Count)
        {
            throw Reject(ScoreCorrectionRejection.ProtectedTuplet, "The new rhythms do not match the tuplet's notes.");
        }

        if (Enumerable.Range(0, members.Count).All(index => IsSameRhythm(oldValues[index], newValues[index])))
        {
            throw Reject(ScoreCorrectionRejection.NoChange, "The tuplet removal does not change the rhythms.");
        }

        JsonElement chordValue = newValues[0];
        for (int index = 0; index < members.Count; index++)
        {
            var value = newValues[index];
            if (!IsChordMember(members[index]))
            {
                chordValue = value;
            }
            else if (!IsSameRhythm(chordValue, value))
            {
                throw Reject(ScoreCorrectionRejection.ProtectedTuplet, "A chord member's new rhythm differs from its chord's.");
            }

            var oldValue = oldValues[index];
            if (Children(members[index], "beam").Length != 0 &&
                (oldValue.GetProperty("type").GetString() != value.GetProperty("type").GetString() ||
                    oldValue.GetProperty("dots").GetInt32() != value.GetProperty("dots").GetInt32()))
            {
                throw Reject(ScoreCorrectionRejection.ProtectedTuplet, "A beamed note of the tuplet would change its type.");
            }
        }

        for (int index = 0; index < members.Count; index++)
        {
            var member = members[index];
            Children(member, "time-modification").Remove();
            foreach (var notations in Children(member, "notations"))
            {
                Children(notations, "tuplet").Remove();
                RemoveIfEmpty(notations);
            }

            SetRhythm(member, newValues[index]);
        }
    }

    private static XElement[] TupletMarks(XElement note) =>
        [.. Children(note, "notations").SelectMany(notations => Children(notations, "tuplet"))];

    private static string TupletNumber(XElement tuplet) => tuplet.Attribute("number")?.Value ?? "1";

    /// <summary>
    /// The note's single <c>time-modification</c> as its ratio and the note it counts in (<c>normal-type</c>, which is the
    /// note's own type when absent, and normal dots), or null for none or several.
    /// </summary>
    private static string? TupletRatio(XElement note)
    {
        var modifications = Children(note, "time-modification");
        if (modifications.Length != 1 || modifications[0].Elements().Any(element =>
            element.Name.LocalName is not ("actual-notes" or "normal-notes" or "normal-type" or "normal-dot")))
        {
            return null;
        }

        var actual = Children(modifications[0], "actual-notes");
        var normal = Children(modifications[0], "normal-notes");
        var normalType = Children(modifications[0], "normal-type");
        var type = Children(note, "type");
        if (actual.Length != 1 || normal.Length != 1 || normalType.Length > 1 || (normalType.Length == 0 && type.Length != 1))
        {
            return null;
        }

        string unit = (normalType.Length == 1 ? normalType[0] : type[0]).Value.Trim();
        int normalDots = Children(modifications[0], "normal-dot").Length;
        return string.Create(CultureInfo.InvariantCulture,
            $"{actual[0].Value.Trim()}:{normal[0].Value.Trim()} {unit}{new string('.', normalDots)}");
    }
}
