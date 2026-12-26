using System.Collections.Frozen;
using System.Xml.Linq;

namespace PianoMapper.Music;

// The note-level marks (articulations, ornaments, slurs). A note may carry several of each; the ones this app has no
// glyph for are reported as warnings instead of rejecting the file.
public sealed partial class MusicXmlScoreReader
{
    private static readonly FrozenDictionary<string, ScoreArticulation> ArticulationsByElement =
        new Dictionary<string, ScoreArticulation>(StringComparer.Ordinal)
        {
            ["staccato"] = ScoreArticulation.Staccato,
            ["tenuto"] = ScoreArticulation.Tenuto,
            ["accent"] = ScoreArticulation.Accent,
            ["staccatissimo"] = ScoreArticulation.Staccatissimo,
            ["spiccato"] = ScoreArticulation.Staccatissimo,
            ["detached-legato"] = ScoreArticulation.Staccato | ScoreArticulation.Tenuto,
            ["strong-accent"] = ScoreArticulation.StrongAccent,
            ["breath-mark"] = ScoreArticulation.BreathMark,
            ["caesura"] = ScoreArticulation.Caesura,
        }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, ScoreOrnament> OrnamentsByElement =
        new Dictionary<string, ScoreOrnament>(StringComparer.Ordinal)
        {
            ["trill-mark"] = ScoreOrnament.TrillMark,
            ["turn"] = ScoreOrnament.Turn,
            ["inverted-turn"] = ScoreOrnament.InvertedTurn,
            ["mordent"] = ScoreOrnament.Mordent,
            ["inverted-mordent"] = ScoreOrnament.InvertedMordent,
            ["shake"] = ScoreOrnament.Shake,
        }.ToFrozenDictionary(StringComparer.Ordinal);

    private const int DefaultTremoloMarks = 3;
    private const int MaximumTremoloMarks = 8;
    private const string TremoloElementName = "tremolo";

    private static ScoreArticulation? ParseArticulation(XElement noteElement, MusicXmlImportWarnings warnings)
    {
        ScoreArticulation? articulation = null;
        foreach (var child in GetNotationChildren(noteElement, ArticulationsElementName))
        {
            string name = child.Name.LocalName;
            if (ArticulationsByElement.TryGetValue(name, out var mapped))
            {
                articulation = (articulation ?? 0) | mapped;
            }
            else
            {
                warnings.Add(name);
            }
        }

        return articulation;
    }

    private static ScoreOrnament? ParseOrnament(XElement noteElement, MusicXmlImportWarnings warnings)
    {
        ScoreOrnament? ornament = null;
        foreach (var child in GetNotationChildren(noteElement, OrnamentsElementName))
        {
            string name = child.Name.LocalName;
            if (OrnamentsByElement.TryGetValue(name, out var mapped))
            {
                ornament = (ornament ?? 0) | mapped;
            }
            else if (name != TremoloElementName)
            {
                warnings.Add(name);
            }
        }

        return ornament;
    }

    // A tremolo without strokes (an unmeasured one) has a sign of its own, which this app does not draw.
    private static ScoreTremolo? ParseTremolo(XElement noteElement, MusicXmlImportWarnings warnings)
    {
        var tremolo = GetNotationChildren(noteElement, OrnamentsElementName)
            .FirstOrDefault(element => element.Name.LocalName == TremoloElementName);
        if (tremolo is null)
        {
            return null;
        }

        string type = tremolo.Attribute("type")?.Value ?? "single";
        ScoreTremoloKind? kind = type switch
        {
            "single" => ScoreTremoloKind.Single,
            "start" => ScoreTremoloKind.Start,
            "stop" => ScoreTremoloKind.Stop,
            "unmeasured" => null,
            _ => throw new InvalidDataException($"Invalid MusicXML <{TremoloElementName}> type '{type}'."),
        };
        int marks = tremolo.Value.Trim().Length == 0 ? DefaultTremoloMarks : ParseInt(tremolo, TremoloElementName);
        if (marks is < 0 or > MaximumTremoloMarks)
        {
            throw new InvalidDataException($"Invalid MusicXML <{TremoloElementName}> value '{marks}'.");
        }

        if (kind is null || marks == 0)
        {
            warnings.Add(TremoloElementName);
            return null;
        }

        return new ScoreTremolo(marks, kind.Value);
    }

    // Every child of every <articulations>/<ornaments> (a note may repeat the container) in document order.
    private static IEnumerable<XElement> GetNotationChildren(XElement noteElement, string containerName) =>
        (FindChild(noteElement, NotationsElementName)?.Elements() ?? [])
            .Where(element => element.Name.LocalName == containerName)
            .SelectMany(container => container.Elements());

    // Slur ends are chained in document order; "continue" only marks a slur running on across a system break, which the
    // start and stop already say, so it adds nothing.
    private static ScoreSlur? ParseSlur(XElement noteElement)
    {
        ScoreSlur? chain = null;
        var slurs = (FindChild(noteElement, NotationsElementName)?.Elements() ?? [])
            .Where(element => element.Name.LocalName == SlurElementName && element.Attribute("type")?.Value != "continue")
            .Reverse();
        foreach (var slur in slurs)
        {
            chain = new ScoreSlur(
                ParsePairingType(slur, SlurElementName),
                ParsePairingNumber(slur, SlurElementName),
                chain);
        }

        return chain;
    }
}
