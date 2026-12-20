using System.Globalization;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

/// <summary>
/// Removes the key changes Audiveris makes up when it misses an accidental of the key signature at the start of a line.
/// A real change is printed on both staves, so one on a single staff that the other staff does not follow is false.
/// </summary>
internal static class AudiverisKeyRepair
{
    /// <summary>The steps in the order sharp keys add them; flat keys add them from the end.</summary>
    private const string StepsBySharps = "FCGDAEB";

    private static readonly int[] Staves = [1, 2];

    internal static void RemoveFalseChanges(XDocument score)
    {
        foreach (var part in score.Descendants().Where(element => element.Name.LocalName == "part"))
        {
            RemoveFalseChanges([.. Children(part, "measure")]);
        }
    }

    private static void RemoveFalseChanges(XElement[] measures)
    {
        KeyMark[] marks = [.. measures.SelectMany(ReadMarks)];
        var opening = new Dictionary<int, int>();
        var current = new Dictionary<int, int>();
        for (int index = 0; index < marks.Length; index++)
        {
            KeyMark mark = marks[index];
            if (mark.Measure > 0 && IsFalseChange(mark, marks.AsSpan(index + 1), opening, current))
            {
                int staff = mark.Staff!.Value;
                int end = marks.Skip(index + 1).FirstOrDefault(next => next.AppliesTo(staff))?.Measure ?? measures.Length;
                foreach (var measure in measures[mark.Measure..end])
                {
                    RestorePitches(measure, staff, mark.Fifths, current.GetValueOrDefault(staff));
                }

                mark.Element.Remove();
                continue;
            }

            foreach (int staff in Staves.Where(mark.AppliesTo))
            {
                current[staff] = mark.Fifths;
                if (mark.Measure == 0)
                {
                    opening[staff] = mark.Fifths;
                }
            }
        }
    }

    private static bool IsFalseChange(
        KeyMark mark, ReadOnlySpan<KeyMark> later, Dictionary<int, int> opening, Dictionary<int, int> current)
    {
        if (mark.Staff is not (1 or 2) || !mark.IsAtLineStart)
        {
            return false;
        }

        int staff = mark.Staff.Value;
        int otherStaff = 3 - staff;
        int established = current.GetValueOrDefault(staff);
        // A return to the opening key rather means that the key before it was the misread one.
        if (mark.Fifths == established || mark.Fifths == opening.GetValueOrDefault(staff) ||
            current.GetValueOrDefault(otherStaff) != established)
        {
            return false;
        }

        foreach (KeyMark next in later)
        {
            if (next.AppliesTo(otherStaff))
            {
                return next.Fifths != mark.Fifths;
            }
        }

        return true;
    }

    private static IEnumerable<KeyMark> ReadMarks(XElement measure, int index)
    {
        bool startsLine = Children(measure, "print").Any(print =>
            print.Attribute("new-system")?.Value == "yes" || print.Attribute("new-page")?.Value == "yes");
        bool hasNotes = false;
        foreach (var element in measure.Elements())
        {
            hasNotes |= element.Name.LocalName == "note";
            foreach (var key in element.Name.LocalName == "attributes" ? Children(element, "key") : [])
            {
                if (ReadNumber(Children(key, "fifths").FirstOrDefault()?.Value) is { } fifths)
                {
                    yield return new KeyMark(key, index, ReadNumber(key.Attribute("number")?.Value), fifths, startsLine && !hasNotes);
                }
            }
        }
    }

    private static void RestorePitches(XElement measure, int staff, int falseFifths, int fifths)
    {
        var pitches = Children(measure, "note")
            .Where(note => (ReadNumber(Children(note, "staff").FirstOrDefault()?.Value) ?? 1) == staff)
            .SelectMany(note => Children(note, "pitch").Select(pitch => (
                Element: pitch,
                Step: Children(pitch, "step").First().Value.Trim(),
                Octave: Children(pitch, "octave").First().Value.Trim(),
                HasAccidental: Children(note, "accidental").Any())))
            .ToArray();
        // A printed accidental governs its line or space for the rest of the bar, whatever the key. Notes before it stay as
        // read too, because the order in the file is not the order in time.
        var governed = pitches.Where(pitch => pitch.HasAccidental).Select(pitch => (pitch.Step, pitch.Octave)).ToHashSet();
        foreach (var pitch in pitches.Where(pitch => !governed.Contains((pitch.Step, pitch.Octave))))
        {
            int alter = GetAlter(pitch.Step, fifths);
            var element = Children(pitch.Element, "alter").FirstOrDefault();
            if ((ReadNumber(element?.Value) ?? 0) != GetAlter(pitch.Step, falseFifths))
            {
                continue;
            }

            element?.Remove();
            if (alter != 0)
            {
                Children(pitch.Element, "step").First().AddAfterSelf(new XElement(pitch.Element.Name.Namespace + "alter", alter));
            }
        }
    }

    private static int GetAlter(string step, int fifths)
    {
        int order = StepsBySharps.IndexOf(step, StringComparison.Ordinal);
        return order < fifths ? 1 : order >= StepsBySharps.Length + fifths ? -1 : 0;
    }

    private static IEnumerable<XElement> Children(XElement parent, string name) =>
        parent.Elements().Where(element => element.Name.LocalName == name);

    private static int? ReadNumber(string? value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) ? number : null;

    /// <param name="Measure">The 0-based position of the measure the key stands in.</param>
    /// <param name="Staff">The staff it is for, or null for both.</param>
    private sealed record KeyMark(XElement Element, int Measure, int? Staff, int Fifths, bool IsAtLineStart)
    {
        internal bool AppliesTo(int staff) => Staff is null || Staff == staff;
    }
}
