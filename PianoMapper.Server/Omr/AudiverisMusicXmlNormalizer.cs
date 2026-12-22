using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PianoMapper.Music;

namespace PianoMapper.Server.Omr;

internal sealed class AudiverisMusicXmlNormalizer
{
    private const string ContainerEntryName = "META-INF/container.xml";
    private const string ScoreEntryName = "score.xml";

    internal byte[] Normalize(byte[] compressedMusicXml)
    {
        ArgumentNullException.ThrowIfNull(compressedMusicXml);

        var score = LoadScore(compressedMusicXml);
        AudiverisKeyRepair.RemoveFalseChanges(score);
        int divisions = 1;
        int beats = 4;
        int beatType = 4;
        foreach (var measure in score.Descendants().Where(element => element.Name.LocalName == "measure"))
        {
            var attributes = Child(measure, "attributes");
            var divisionsElement = Child(attributes, "divisions");
            if (divisionsElement is not null)
            {
                divisions = ParsePositiveInt(divisionsElement, "divisions");
            }

            if (Child(attributes, "time") is { } time)
            {
                // Only use the fingering heuristic in an ordinary meter with one beat type.
                _ = int.TryParse(Child(time, "beats")?.Value, out beats);
                _ = int.TryParse(Child(time, "beat-type")?.Value, out beatType);
                if (time.Elements().Count(element => element.Name.LocalName == "beats") != 1)
                {
                    beats = 0;
                }
            }

            RemovePresentationOnlyElements(measure);
            RemoveStrayWords(measure);
            RemoveTimingElementsFromNotelessMeasure(measure);
            RemoveZeroFingerings(measure);
            if (beats > 0 && beatType > 0 && CanRebuildTimelines(measure) &&
                NormalizeFingeringTuplets(measure, divisions, (double)beats * 4 * divisions / beatType))
            {
                RebuildMonophonicStaffTimelines(measure);
            }
        }

        byte[] normalized = SaveScore(score);
        using var validationStream = new MemoryStream(normalized);
        _ = new MusicXmlScoreReader().Read(validationStream, "recognized.mxl");
        return normalized;
    }

    // Text recognition can read a line or a speck as "_" or ".".
    private static void RemoveStrayWords(XElement measure)
    {
        foreach (var words in measure.Descendants()
                     .Where(element => element.Name.LocalName == "words" && !element.Value.Any(char.IsLetterOrDigit))
                     .ToArray())
        {
            var directionType = words.Parent!;
            var direction = directionType.Parent!;
            words.Remove();
            if (!directionType.HasElements)
            {
                directionType.Remove();
            }

            if (Child(direction, "direction-type") is null)
            {
                direction.Remove();
            }
        }
    }

    // Zero is not a piano finger number; Audiveris can mistake other printed marks for a fingering.
    private static void RemoveZeroFingerings(XElement measure)
    {
        foreach (var fingering in measure.Descendants()
                     .Where(element => element.Name.LocalName == "fingering" &&
                         element.Parent?.Name.LocalName == "technical" && element.Value.Trim() == "0")
                     .ToArray())
        {
            fingering.Remove();
        }
    }

    private static XDocument LoadScore(byte[] compressedMusicXml)
    {
        using var source = new MemoryStream(compressedMusicXml);
        using var archive = new ZipArchive(source, ZipArchiveMode.Read);
        var containerEntry = archive.GetEntry(ContainerEntryName) ??
            throw new InvalidDataException($"Audiveris output does not contain {ContainerEntryName}.");
        XDocument container;
        using (var containerStream = containerEntry.Open())
        {
            container = MusicXmlArchive.LoadRecognizedXml(containerStream, "Audiveris");
        }

        string? scorePath = container
            .Descendants()
            .FirstOrDefault(element => element.Name.LocalName == "rootfile")?
            .Attribute("full-path")?
            .Value;
        if (string.IsNullOrWhiteSpace(scorePath))
        {
            throw new InvalidDataException("Audiveris output does not declare a MusicXML score.");
        }

        var scoreEntry = archive.GetEntry(scorePath) ??
            throw new InvalidDataException($"Audiveris output does not contain '{scorePath}'.");
        using var scoreStream = scoreEntry.Open();
        return MusicXmlArchive.LoadRecognizedXml(scoreStream, "Audiveris");
    }

    private static void RemovePresentationOnlyElements(XElement measure)
    {
        foreach (var staffDetails in measure
                     .Descendants()
                     .Where(element => element.Name.LocalName == "staff-details")
                     .ToArray())
        {
            staffDetails.Remove();
        }

    }

    private static bool IsTimedElement(XElement element) => element.Name.LocalName is "note" or "backup" or "forward";

    // Rebuilding a timeline would displace a direction, harmony or clef interleaved with notes. Leave those bars
    // to the visual review, as well as grace-note bars and bars with no candidate tuplet.
    private static bool CanRebuildTimelines(XElement measure)
    {
        if (!measure.Descendants().Any(element => element.Name.LocalName == "tuplet") ||
            measure.Descendants().Any(element => element.Name.LocalName == "grace"))
        {
            return false;
        }

        return measure.Elements().SkipWhile(element => !IsTimedElement(element))
            .Reverse().SkipWhile(element => !IsTimedElement(element))
            .All(IsTimedElement);
    }

    // Audiveris occasionally emits a phantom measure containing nothing but a stray <backup> (a
    // segmentation artifact, not real notated content). A <backup>/<forward> repositions the
    // cursor relative to notes in the same measure, so with no <note> present its declared
    // duration is meaningless — dropping it here turns a hard rejection (a negative or
    // out-of-range cursor) into a correctly empty measure, without loosening the reader's strict
    // validation for measures that do contain notes.
    private static void RemoveTimingElementsFromNotelessMeasure(XElement measure)
    {
        if (measure.Elements().Any(element => element.Name.LocalName == "note"))
        {
            return;
        }

        foreach (var element in measure
                     .Elements()
                     .Where(element => element.Name.LocalName is "backup" or "forward")
                     .ToArray())
        {
            element.Remove();
        }
    }

    private static bool NormalizeFingeringTuplets(XElement measure, int divisions, double barDuration)
    {
        bool normalized = false;
        foreach (var staffNotes in GetNotesByStaff(measure))
        {
            XElement[] orderedNotes = staffNotes.ToArray();
            // Three genuine quarter-note triplets occupy two quarters. Only the old fingering workaround is justified
            // when the notated staff is short by precisely the additional quarter it would introduce.
            double staffDuration = orderedNotes.GroupBy(GetHorizontalPosition)
                .Sum(group => ParsePositiveInt(Child(group.First(), "duration")!, "duration"));
            if (staffDuration + divisions != barDuration)
            {
                continue;
            }

            for (int index = 0; index <= orderedNotes.Length - 3; index++)
            {
                XElement[] sequence = orderedNotes.Skip(index).Take(3).ToArray();
                if (!IsFingeringTupletSequence(sequence))
                {
                    continue;
                }

                foreach (var note in sequence)
                {
                    SetCanonicalDuration(note, divisions);
                    RemoveChild(note, "time-modification");
                    RemoveTupletNotation(note);
                }

                AddFingering(sequence[1], staffNotes.Key == 1 ? "above" : "below");
                normalized = true;
                break;
            }
        }

        return normalized;
    }

    private static bool IsFingeringTupletSequence(IReadOnlyList<XElement> notes) =>
        HasTupletType(notes[0], "start") &&
        HasTupletType(notes[2], "stop") &&
        notes[1].Elements().Any(element => element.Name.LocalName == "pitch") &&
        notes.All(IsUnbeamedQuarterTriplet);

    private static bool IsUnbeamedQuarterTriplet(XElement note)
    {
        bool isQuarter = Child(note, "type")?.Value.Trim() == "quarter";
        var timeModification = Child(note, "time-modification");
        return isQuarter &&
            !note.Elements().Any(element => element.Name.LocalName == "beam") &&
            Child(timeModification, "actual-notes")?.Value.Trim() == "3" &&
            Child(timeModification, "normal-notes")?.Value.Trim() == "2";
    }

    private static bool HasTupletType(XElement note, string type) =>
        Child(note, "notations")?
            .Elements()
            .Any(element =>
                element.Name.LocalName == "tuplet" &&
                element.Attribute("type")?.Value == type) == true;

    private static void SetCanonicalDuration(XElement note, int divisions)
    {
        var duration = Child(note, "duration") ??
            throw new InvalidDataException("Audiveris MusicXML note has no duration.");
        int baseDuration = Child(note, "type")?.Value.Trim() switch
        {
            "whole" => divisions * 4,
            "half" => divisions * 2,
            "quarter" => divisions,
            "eighth" when divisions % 2 == 0 => divisions / 2,
            "16th" when divisions % 4 == 0 => divisions / 4,
            var type => throw new NotSupportedException($"Unsupported Audiveris note type '{type}'."),
        };
        int canonicalDuration = baseDuration;
        int dotValue = baseDuration;
        foreach (var _ in note.Elements().Where(element => element.Name.LocalName == "dot"))
        {
            dotValue /= 2;
            canonicalDuration += dotValue;
        }

        duration.Value = canonicalDuration.ToString(CultureInfo.InvariantCulture);
    }

    private static void RemoveTupletNotation(XElement note)
    {
        var notations = Child(note, "notations");
        foreach (var tuplet in notations?
                     .Elements()
                     .Where(element => element.Name.LocalName == "tuplet")
                     .ToArray() ?? [])
        {
            tuplet.Remove();
        }

        if (notations is not null && !notations.Elements().Any())
        {
            notations.Remove();
        }
    }

    private static void AddFingering(XElement note, string placement)
    {
        XNamespace ns = note.Name.Namespace;
        var notations = Child(note, "notations");
        if (notations is null)
        {
            notations = new XElement(ns + "notations");
            note.Add(notations);
        }

        var technical = notations.Elements().FirstOrDefault(element => element.Name.LocalName == "technical");
        if (technical is null)
        {
            technical = new XElement(ns + "technical");
            notations.Add(technical);
        }

        technical.Add(new XElement(ns + "fingering", new XAttribute("placement", placement), "3"));
    }

    private static void RebuildMonophonicStaffTimelines(XElement measure)
    {
        var notesByStaff = GetNotesByStaff(measure).ToArray();
        var timingElements = measure.Elements().Where(IsTimedElement).ToArray();
        XElement? trailing = timingElements.Last().ElementsAfterSelf().FirstOrDefault();
        foreach (var element in timingElements)
        {
            element.Remove();
        }

        XNamespace ns = measure.Name.Namespace;
        var rebuilt = new List<XElement>();
        for (int staffIndex = 0; staffIndex < notesByStaff.Length; staffIndex++)
        {
            int staffDuration = 0;
            foreach (var onsetGroup in notesByStaff[staffIndex].GroupBy(GetHorizontalPosition))
            {
                XElement[] notes = onsetGroup.ToArray();
                RemoveChild(notes[0], "chord");
                for (int chordIndex = 1; chordIndex < notes.Length; chordIndex++)
                {
                    RemoveChild(notes[chordIndex], "chord");
                    notes[chordIndex].AddFirst(new XElement(ns + "chord"));
                }

                staffDuration += ParsePositiveInt(Child(notes[0], "duration")!, "duration");
                rebuilt.AddRange(notes);
            }

            if (staffIndex < notesByStaff.Length - 1)
            {
                rebuilt.Add(new XElement(
                    ns + "backup",
                    new XElement(ns + "duration", staffDuration)));
            }
        }

        if (trailing is null)
        {
            measure.Add(rebuilt);
        }
        else
        {
            trailing.AddBeforeSelf(rebuilt);
        }
    }

    private static IEnumerable<IGrouping<int, XElement>> GetNotesByStaff(XElement measure) =>
        measure.Elements()
            .Where(element => element.Name.LocalName == "note")
            .GroupBy(note => Child(note, "staff") is { } staff
                ? ParsePositiveInt(staff, "staff")
                : 1)
            .OrderBy(group => group.Key)
            .Select(group => new OrderedGrouping<int, XElement>(
                group.Key,
                group.OrderBy(GetHorizontalPosition)));

    // A whole-measure rest fills its measure, so Audiveris gives it no default-x; it begins at the
    // measure's start, ahead of any positioned note.
    private static double GetHorizontalPosition(XElement note)
    {
        if (IsWholeMeasureRest(note))
        {
            return double.NegativeInfinity;
        }

        string? value = note.Attributes()
            .FirstOrDefault(attribute => attribute.Name.LocalName == "default-x")?
            .Value;
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double position))
        {
            throw new InvalidDataException("Audiveris MusicXML note has no valid default-x position.");
        }

        return position;
    }

    private static bool IsWholeMeasureRest(XElement note) =>
        Child(note, "rest")?.Attribute("measure")?.Value == "yes";

    private static void RemoveChild(XElement parent, string name) => Child(parent, name)?.Remove();

    private static XElement? Child(XElement? parent, string name) =>
        parent?.Elements().FirstOrDefault(element => element.Name.LocalName == name);

    private static int ParsePositiveInt(XElement element, string name)
    {
        if (!int.TryParse(element.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) || value <= 0)
        {
            throw new InvalidDataException($"Invalid Audiveris MusicXML <{name}> value '{element.Value}'.");
        }

        return value;
    }

    private static byte[] SaveScore(XDocument score)
    {
        const string containerXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <container>
              <rootfiles>
                <rootfile full-path="score.xml" media-type="application/vnd.recordare.musicxml+xml" />
              </rootfiles>
            </container>
            """;
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(archive, ContainerEntryName, containerXml);
            var scoreEntry = archive.CreateEntry(ScoreEntryName);
            using var scoreStream = scoreEntry.Open();
            score.Save(scoreStream);
        }

        return output.ToArray();
    }

    private static void WriteEntry(ZipArchive archive, string name, string contents)
    {
        var entry = archive.CreateEntry(name);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(contents);
    }

    private sealed class OrderedGrouping<TKey, TElement>(
        TKey key,
        IEnumerable<TElement> elements) : List<TElement>(elements), IGrouping<TKey, TElement>
    {
        public TKey Key { get; } = key;
    }
}
