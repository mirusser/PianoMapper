using System.Collections.Frozen;
using System.Xml.Linq;

namespace PianoMapper.Music;

// Directions (dynamics, words, hairpins, pedal and tempo marks, rehearsal, segno and coda), chord symbols and barlines.
public sealed partial class MusicXmlScoreWriter
{
    private const string DirectionTypeElementName = "direction-type";
    private const string PlacementAttributeName = "placement";
    private const string AbovePlacement = "above";
    private const string BelowPlacement = "below";
    private const string MetronomeSeparator = " = ";
    private const int DefaultRepeatTimes = 2;

    // The dynamics MusicXML has an element for; any other text is written as <other-dynamics>.
    private static readonly FrozenSet<string> DynamicsElements = new[]
    {
        "p", "pp", "ppp", "pppp", "ppppp", "pppppp", "f", "ff", "fff", "ffff", "fffff", "ffffff", "mp", "mf", "sf",
        "sfp", "sfpp", "fp", "rf", "rfz", "sfz", "sffz", "fz", "n", "pf", "sfzp",
    }.ToFrozenSet(StringComparer.Ordinal);

    // The beat units the reader prints as a note glyph, by that glyph.
    private static readonly FrozenDictionary<string, string> BeatUnitsByGlyph = new[]
    {
        "whole", "half", "quarter", "eighth", "16th", "32nd",
    }.ToFrozenDictionary(MusicXmlScoreReader.GetBeatUnitGlyph, StringComparer.Ordinal);

    private static readonly int[] Alters = [-2, -1, 1, 2];

    private static XElement WriteDirection(ScoreDirection direction, PartState state)
    {
        if (direction.Kind == ScoreDirectionKind.ChordSymbol)
        {
            return WriteHarmony(direction, state);
        }

        if (direction.QuarterNotesPerMinute is { } tempo)
        {
            state.CurrentQuarterNotesPerMinute = tempo;
        }

        XAttribute? playback = direction.Kind switch
        {
            ScoreDirectionKind.PlaybackTempo => new XAttribute("tempo", Format(state.CurrentQuarterNotesPerMinute)),
            ScoreDirectionKind.PlaybackDaCapo => new XAttribute("dacapo", "yes"),
            ScoreDirectionKind.PlaybackDalSegno => new XAttribute("dalsegno", direction.Text),
            ScoreDirectionKind.PlaybackToCoda => new XAttribute("tocoda", direction.Text),
            ScoreDirectionKind.PlaybackFine => new XAttribute("fine", "yes"),
            ScoreDirectionKind.PlaybackSegno => new XAttribute("segno", direction.Text),
            ScoreDirectionKind.PlaybackCoda => new XAttribute("coda", direction.Text),
            _ => null,
        };
        if (playback is not null)
        {
            var sound = new XElement("sound", playback);
            AddOffset(sound, direction.BeatOffset, state);
            return sound;
        }

        var element = new XElement(
            "direction",
            new XAttribute(PlacementAttributeName, direction.IsBelow ? BelowPlacement : AbovePlacement),
            new XElement(DirectionTypeElementName, WriteDirectionType(direction)));
        AddOffset(element, direction.BeatOffset, state);
        element.Add(new XElement(StaffElementName, GetStaffNumber(direction.Staff)));
        if (direction.Kind == ScoreDirectionKind.Metronome)
        {
            // A printed mark without an explicit tempo change uses the current playback tempo.
            element.Add(new XElement("sound", new XAttribute("tempo", Format(state.CurrentQuarterNotesPerMinute))));
        }

        return element;
    }

    private static XElement WriteDirectionType(ScoreDirection direction) => direction.Kind switch
    {
        ScoreDirectionKind.Dynamics => new XElement(
            "dynamics",
            DynamicsElements.Contains(direction.Text)
                ? new XElement(direction.Text)
                : new XElement("other-dynamics", direction.Text)),
        ScoreDirectionKind.Words => new XElement("words", direction.Text),
        ScoreDirectionKind.Metronome => WriteMetronome(direction.Text),
        ScoreDirectionKind.Rehearsal => new XElement("rehearsal", direction.Text),
        ScoreDirectionKind.Segno => new XElement("segno"),
        ScoreDirectionKind.Coda => new XElement("coda"),
        ScoreDirectionKind.CrescendoStart => WriteWedge("crescendo", direction.Number),
        ScoreDirectionKind.DiminuendoStart => WriteWedge("diminuendo", direction.Number),
        ScoreDirectionKind.WedgeStop => WriteWedge("stop", direction.Number),
        ScoreDirectionKind.PedalStart => WritePedal("start"),
        ScoreDirectionKind.PedalStop => WritePedal("stop"),
        ScoreDirectionKind.PedalChange => WritePedal("change"),
        _ => throw new ArgumentOutOfRangeException(nameof(direction), direction.Kind, "Unknown direction kind."),
    };

    private static XElement WriteWedge(string type, int number) =>
        new("wedge", new XAttribute(TypeAttributeName, type), new XAttribute(NumberAttributeName, number));

    private static XElement WritePedal(string type) => new("pedal", new XAttribute(TypeAttributeName, type));

    // Directions are written at the start of the measure, where the cursor is at 0, so the offset is the onset.
    private static void AddOffset(XElement element, double beatOffset, PartState state)
    {
        int offset = state.ToDivisions(beatOffset);
        if (offset != 0)
        {
            element.Add(new XElement("offset", offset));
        }
    }

    // The tempo mark as the reader prints it, taken apart again: "𝅘𝅥 = 120", "𝅘𝅥𝅮. = 66" or "𝅗𝅥 = 𝅘𝅥".
    private static XElement WriteMetronome(string text)
    {
        var metronome = new XElement("metronome");
        int separator = text.IndexOf(MetronomeSeparator, StringComparison.Ordinal);
        string unit = separator < 0 ? text : text[..separator];
        if (unit.Length > 0)
        {
            AddBeatUnit(metronome, unit);
        }

        if (separator < 0)
        {
            return metronome;
        }

        string other = text[(separator + MetronomeSeparator.Length)..];
        if (BeatUnitsByGlyph.ContainsKey(other.TrimEnd('.')))
        {
            AddBeatUnit(metronome, other);
        }
        else
        {
            metronome.Add(new XElement("per-minute", other));
        }

        return metronome;
    }

    private static void AddBeatUnit(XElement metronome, string printed)
    {
        string unit = printed.TrimEnd('.');
        metronome.Add(new XElement("beat-unit", BeatUnitsByGlyph.GetValueOrDefault(unit, unit)));
        for (int dot = unit.Length; dot < printed.Length; dot++)
        {
            metronome.Add(new XElement("beat-unit-dot"));
        }
    }

    // A chord name is written as its root, the rest of its name as the kind's text, and a bass note after the last slash,
    // which the reader prints back as the same name. A name without a root ("N.C.") is the text of a "no chord".
    private static XElement WriteHarmony(ScoreDirection direction, PartState state)
    {
        string text = direction.Text;
        var harmony = new XElement("harmony");
        if (TryReadNote(text, out string rootStep, out int rootAlter, out int rootLength))
        {
            string kind = text[rootLength..];
            XElement? bass = null;
            int slash = kind.LastIndexOf('/');
            if (slash >= 0 && TryReadNote(kind[(slash + 1)..], out string bassStep, out int bassAlter, out int bassLength) &&
                bassLength == kind.Length - slash - 1)
            {
                bass = WriteHarmonyNote("bass", bassStep, bassAlter);
                kind = kind[..slash];
            }

            harmony.Add(WriteHarmonyNote("root", rootStep, rootAlter), new XElement("kind", new XAttribute("text", kind), "other"));
            harmony.Add(bass);
        }
        else
        {
            harmony.Add(
                WriteHarmonyNote("root", "C", 0),
                new XElement("kind", new XAttribute("text", text), "none"));
        }

        AddOffset(harmony, direction.BeatOffset, state);
        harmony.Add(new XElement(StaffElementName, GetStaffNumber(direction.Staff)));
        return harmony;
    }

    private static XElement WriteHarmonyNote(string name, string step, int alter)
    {
        var element = new XElement(name, new XElement($"{name}-step", step));
        if (alter != 0)
        {
            element.Add(new XElement($"{name}-alter", alter));
        }

        return element;
    }

    // A note name at the start of the text: a letter from A to G and the alter sign after it, if any.
    private static bool TryReadNote(string text, out string step, out int alter, out int length)
    {
        step = string.Empty;
        alter = 0;
        length = 0;
        if (text.Length == 0 || text[0] is < 'A' or > 'G')
        {
            return false;
        }

        step = text[..1];
        length = 1;
        foreach (int candidate in Alters)
        {
            string symbol = MusicXmlScoreReader.GetAlterSymbol(candidate);
            if (text.AsSpan(1).StartsWith(symbol, StringComparison.Ordinal))
            {
                alter = candidate;
                length += symbol.Length;
                break;
            }
        }

        return true;
    }

    private static XElement WriteBarline(ScoreBarline barline, string location)
    {
        var element = new XElement("barline", new XAttribute("location", location));
        string? style = barline.Style switch
        {
            ScoreBarlineStyle.Double => "light-light",
            ScoreBarlineStyle.Final => "light-heavy",
            _ when barline.Repeat == ScoreRepeatDirection.Forward => "heavy-light",
            _ => null,
        };
        if (style is not null)
        {
            element.Add(new XElement("bar-style", style));
        }

        if (barline.Mark is { } mark)
        {
            for (int count = 0; count < barline.MarkCount; count++)
            {
                element.Add(new XElement(mark == ScoreBarlineMark.Segno ? "segno" : "coda"));
            }
        }

        if (barline.Fermata is { } fermata)
        {
            element.Add(WriteFermata(fermata));
        }

        if (barline.Ending is { } ending)
        {
            element.Add(new XElement(
                "ending",
                new XAttribute(NumberAttributeName, ending.Numbers),
                new XAttribute(TypeAttributeName, ending.Type switch
                {
                    ScoreEndingType.Start => "start",
                    ScoreEndingType.Stop => "stop",
                    ScoreEndingType.Discontinue => "discontinue",
                    _ => throw new ArgumentOutOfRangeException(nameof(barline), ending.Type, "Unknown ending type."),
                })));
        }

        if (barline.Repeat is { } repeat)
        {
            var repeatElement = new XElement(
                "repeat",
                new XAttribute("direction", repeat == ScoreRepeatDirection.Forward ? "forward" : "backward"));
            if (barline.RepeatTimes != DefaultRepeatTimes)
            {
                repeatElement.Add(new XAttribute("times", barline.RepeatTimes));
            }

            element.Add(repeatElement);
        }

        return element;
    }
}
