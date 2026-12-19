using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;

namespace PianoMapper.Server.Omr;

internal sealed partial class MusicXmlCorrectionPatcher
{
    private static void ApplyMeasureTiming(Correction correction)
    {
        XElement measure = correction.Measure;
        XElement[] attributes = Children(measure, "attributes");
        XElement[] times = attributes.SelectMany(element => Children(element, "time")).ToArray();
        if (times.Length > 1 || HasAttributesAfterTimedContent(measure) ||
            times.Any(time => time.Attribute("number") is not null ||
                Children(time, "beats").Length != 1 || Children(time, "beat-type").Length != 1 ||
                time.Elements().Count() != 2))
        {
            throw Reject(ScoreCorrectionRejection.UnsupportedMeasure, "Only a single ordinary meter at the measure's start can be corrected.");
        }

        var old = correction.Old;
        var updated = correction.New;
        int? oldBeats = ReadOptionalMeterNumber(old, "beats");
        int? oldBeatType = ReadOptionalMeterNumber(old, "beatType");
        int? newBeats = ReadOptionalMeterNumber(updated, "beats");
        int? newBeatType = ReadOptionalMeterNumber(updated, "beatType");
        bool wasImplicit = old.GetProperty("implicit").GetBoolean();
        bool isImplicit = updated.GetProperty("implicit").GetBoolean();
        XElement? existingTime = times.SingleOrDefault();
        if ((existingTime is null) != (oldBeats is null) ||
            (existingTime is null ? null : TryParsePositive(Single(existingTime, "beats"))) != oldBeats ||
            (existingTime is null ? null : TryParsePositive(Single(existingTime, "beat-type"))) != oldBeatType ||
            (measure.Attribute("implicit")?.Value == "yes") != wasImplicit)
        {
            throw Reject(ScoreCorrectionRejection.StaleValue, "The old meter or pickup flag does not match the measure.");
        }

        if (oldBeats == newBeats && oldBeatType == newBeatType && wasImplicit == isImplicit)
        {
            throw Reject(ScoreCorrectionRejection.NoChange, "The measure timing is unchanged.");
        }

        measure.SetAttributeValue("implicit", isImplicit ? "yes" : null);
        if (oldBeats == newBeats && oldBeatType == newBeatType)
        {
            return;
        }

        if (newBeats is null)
        {
            existingTime?.Remove();
            return;
        }

        XNamespace ns = measure.Name.Namespace;
        var timeElement = new XElement(ns + "time", new XElement(ns + "beats", newBeats), new XElement(ns + "beat-type", newBeatType));
        if (existingTime is not null)
        {
            existingTime.ReplaceWith(timeElement);
            return;
        }

        XElement? openingAttributes = attributes.FirstOrDefault();
        if (openingAttributes is null)
        {
            openingAttributes = new XElement(ns + "attributes");
            XElement? anchor = measure.Elements().FirstOrDefault(element => element.Name.LocalName != "print" &&
                !(element.Name.LocalName == "barline" && element.Attribute("location")?.Value == "left"));
            anchor!.AddBeforeSelf(openingAttributes);
        }

        XElement? followingAttribute = openingAttributes.Elements().FirstOrDefault(element =>
            element.Name.LocalName is not ("divisions" or "key" or "footnote" or "level"));
        if (followingAttribute is null)
        {
            openingAttributes.Add(timeElement);
        }
        else
        {
            followingAttribute.AddBeforeSelf(timeElement);
        }
    }

    private static int? ReadOptionalMeterNumber(JsonElement value, string name) =>
        value.GetProperty(name).ValueKind == JsonValueKind.Null ? null : value.GetProperty(name).GetInt32();

    // Insert point marks after the timeline check, so they do not appear as moved baseline directions.
    private static void ExecuteDirectionsAndEndings(CorrectionPlan plan)
    {
        foreach (Correction correction in plan.Of(ScoreCorrectionKinds.OpeningTempo))
        {
            AddOpeningTempo(correction.Measure, correction.New.GetInt32());
        }

        foreach (Correction correction in plan.Of(ScoreCorrectionKinds.OpeningPedal))
        {
            AddOpeningPedal(correction.Measure, correction.New.GetInt32());
        }

        foreach (Correction correction in plan.Of(ScoreCorrectionKinds.Ending))
        {
            ChangeEnding(correction);
        }
    }

    private static void AddOpeningTempo(XElement measure, int quarterNotesPerMinute)
    {
        XElement root = measure.Parent!.Parent!;
        if (root.Descendants().Any(element => element.Name.LocalName == "metronome" ||
            (element.Name.LocalName == "sound" && element.Attribute("tempo") is not null)))
        {
            throw Reject(ScoreCorrectionRejection.StaleValue, "The score already contains a tempo indication.");
        }

        XElement anchor = OpeningAnchor(measure);
        XNamespace ns = measure.Name.Namespace;
        string tempo = quarterNotesPerMinute.ToString(CultureInfo.InvariantCulture);
        anchor.AddBeforeSelf(new XElement(ns + "direction",
            new XElement(ns + "direction-type", new XElement(ns + "metronome",
                new XElement(ns + "beat-unit", "quarter"), new XElement(ns + "per-minute", tempo))),
            new XElement(ns + "sound", new XAttribute("tempo", tempo))));
    }

    private static void AddOpeningPedal(XElement measure, int staff)
    {
        XElement anchor = OpeningAnchor(measure);
        if (anchor.ElementsBeforeSelf().SelectMany(element => element.DescendantsAndSelf())
            .Any(element => element.Name.LocalName == "pedal"))
        {
            throw Reject(ScoreCorrectionRejection.StaleValue, "The opening already contains a pedal mark.");
        }

        if (staff == 2 && !measure.Parent!.Descendants().Any(element =>
            (element.Name.LocalName == "staves" || element.Name.LocalName == "staff") && element.Value.Trim() == "2"))
        {
            throw Reject(ScoreCorrectionRejection.MissingTarget, "The pedal's staff is not present in the part.");
        }

        XNamespace ns = measure.Name.Namespace;
        anchor.AddBeforeSelf(new XElement(ns + "direction", new XAttribute("placement", "below"),
            new XElement(ns + "direction-type", new XElement(ns + "pedal", new XAttribute("type", "start"), new XAttribute("line", "no"))),
            new XElement(ns + "staff", staff)));
    }

    private static XElement OpeningAnchor(XElement measure)
    {
        XElement? anchor = Children(measure, "note").FirstOrDefault();
        if (anchor is null || anchor.ElementsBeforeSelf().Any(element => element.Name.LocalName is "forward" or "backup"))
        {
            throw Reject(ScoreCorrectionRejection.MissingTarget, "The opening is not at the first note's position.");
        }

        return anchor;
    }

    private static void ChangeEnding(Correction correction)
    {
        XElement measure = correction.Measure;
        XElement part = measure.Parent!;
        XElement[] measures = Children(part, "measure");
        int oldNumber = correction.Old.GetProperty("number").GetInt32();
        int endMeasureIndex = correction.Old.GetProperty("endMeasureIndex").GetInt32();
        int newNumber = correction.New.GetInt32();
        if (oldNumber == newNumber)
        {
            throw Reject(ScoreCorrectionRejection.NoChange, "The ending label is unchanged.");
        }

        if (endMeasureIndex >= measures.Length || endMeasureIndex < Array.IndexOf(measures, measure))
        {
            throw Reject(ScoreCorrectionRejection.MissingTarget, "The ending's last measure does not exist.");
        }

        string oldLabel = oldNumber.ToString(CultureInfo.InvariantCulture);
        XElement[] starts = Children(measure, "barline").SelectMany(barline => Children(barline, "ending"))
            .Where(ending => ending.Attribute("type")?.Value == "start" && ending.Attribute("number")?.Value == oldLabel)
            .ToArray();
        if (starts.Length != 1)
        {
            throw Reject(ScoreCorrectionRejection.StaleValue, "The ending start is missing or ambiguous.");
        }

        XElement[] following = part.Descendants().Where(element => element.Name.LocalName == "ending" &&
                element.Parent?.Name.LocalName == "barline")
            .SkipWhile(element => element != starts[0]).Skip(1).ToArray();
        XElement? end = following.FirstOrDefault();
        if (end is null || end.Parent?.Parent != measures[endMeasureIndex] ||
            end.Attribute("number")?.Value != oldLabel || end.Attribute("type")?.Value is not ("stop" or "discontinue"))
        {
            throw Reject(ScoreCorrectionRejection.StaleValue, "The ending stop is missing, ambiguous or changed.");
        }

        if (following.Skip(1).TakeWhile(element => element.Attribute("type")?.Value != "start")
            .Any(element => element.Attribute("type")?.Value is "stop" or "discontinue"))
        {
            throw Reject(ScoreCorrectionRejection.StaleValue, "The ending has multiple stops.");
        }

        string newLabel = newNumber.ToString(CultureInfo.InvariantCulture);
        starts[0].SetAttributeValue("number", newLabel);
        end.SetAttributeValue("number", newLabel);
    }
}
