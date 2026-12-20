using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

/// <summary>
/// What the complex PDF fixtures print: the notes, rests and their values, bar by bar. Bach comes from the edition's
/// LilyPond source, Mozart's theme from its MusicXML, and the rest from the facts files transcribed from the PDFs.
/// </summary>
internal static partial class PrintedScore
{
    private static readonly TimeSignature ThreeFour = new(3, new NoteValue(4));

    internal static string GetFixturePath(string file) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "complex-score-import", file);

    internal static Score Read(string name) => name switch
    {
        "bach-minuet-bwv-anh120" => ReadLilyPondMinuet(name + ".ly"),
        "Mozart_K331_1st-mov" => ReadMozart(name),
        _ => ReadFacts(name + ".facts.txt"),
    };

    /// <summary>
    /// The MusicXML writes out both repeats of the theme, so its 36 bars are the 18 printed ones played twice in two
    /// halves: 1-8 twice, then 9-18 twice. It stops there; the page goes on with Variation I, which is in the facts file.
    /// </summary>
    private static Score ReadMozart(string name)
    {
        XDocument xml = XDocument.Load(GetFixturePath(name + ".musicxml"));
        // The reader rejects grace notes, which take no time of their own.
        xml.Descendants("note").Where(note => note.Element("grace") is not null).Remove();
        using var stream = new MemoryStream();
        xml.Save(stream);
        stream.Position = 0;
        Score played = new MusicXmlScoreReader().Read(stream, name + ".musicxml");
        Score variation = ReadFacts(name + ".variation-1.facts.txt");
        ScoreMeasure[] printed = [.. played.Measures.Take(8), .. played.Measures.Skip(16).Take(10), .. variation.Measures];
        return played with
        {
            Measures = [.. printed.Select((measure, index) => measure with
            {
                Notes = [.. measure.Notes.Select(note => note with { MeasureIndex = index })],
                Rests = [.. measure.Rests.Select(rest => rest with { MeasureIndex = index })],
            })],
        };
    }

    private static Score ReadFacts(string file)
    {
        string[][] lines = [.. File.ReadLines(GetFixturePath(file))
            .Where(line => line.Length > 0 && line[0] != '#').Select(line => line.Split(' '))];
        int[] meter = [.. lines[0][1].Split('/').Select(number => int.Parse(number, CultureInfo.InvariantCulture))];
        var timeSignature = new TimeSignature(meter[0], new NoteValue(meter[1]));
        var measures = lines.Skip(1)
            .GroupBy(line => line[0])
            .Select((bar, index) => BuildMeasure(index, timeSignature, bar.Select(line =>
                (line[1] == "upper" ? Staff.Treble : Staff.Bass, line.Skip(2).Select(ParseFact)))));
        return CreateScore(file, timeSignature, measures);
    }

    /// <summary>"G#3+E3=8(3:2)", "r=4." or "s=2": pitches, a rest or silence, and the printed value.</summary>
    private static PrintedEvent ParseFact(string fact)
    {
        Match match = FactPattern().Match(fact);
        if (!match.Success)
        {
            throw new FormatException($"'{fact}' is not a note, a rest or silence.");
        }

        string what = match.Groups["what"].Value;
        var value = new NoteValue(
            ParseNumber(match.Groups["value"], 1),
            match.Groups["dots"].Length,
            ParseNumber(match.Groups["actual"], 1),
            ParseNumber(match.Groups["normal"], 1));
        return new PrintedEvent(
            what is "r" or "s" ? [] : [.. what.Split('+').Select(ParsePitch)], value, IsSilence: what == "s");
    }

    /// <summary>The two voices of the Bach source, which uses English note names in relative octaves and no chords.</summary>
    private static Score ReadLilyPondMinuet(string file)
    {
        string source = CommentPattern().Replace(File.ReadAllText(GetFixturePath(file)), string.Empty);
        const string upperStart = @"upper = \relative a'";
        const string lowerStart = @"lower = \relative a";
        int upper = source.IndexOf(upperStart, StringComparison.Ordinal) + upperStart.Length;
        int lower = source.IndexOf(lowerStart, StringComparison.Ordinal);
        var upperBars = ReadLilyPondVoice(source[upper..lower], ParsePitch("A4"));
        var lowerBars = ReadLilyPondVoice(source[(lower + lowerStart.Length)..], ParsePitch("A3"));
        return CreateScore(file, ThreeFour, upperBars.Zip(lowerBars, (treble, bass) => (treble, bass))
            .Select((bar, index) => BuildMeasure(index, ThreeFour, [(Staff.Treble, bar.treble), (Staff.Bass, bar.bass)])));
    }

    private static List<List<PrintedEvent>> ReadLilyPondVoice(string voice, Pitch previous)
    {
        var bars = new List<List<PrintedEvent>>();
        double remaining = 0;
        double nextLength = ThreeFour.Numerator;
        var value = new NoteValue(4);
        foreach (Match token in LilyPondPattern().Matches(voice))
        {
            if (token.Groups["partial"].Success)
            {
                nextLength = MusicalTime.GetBeats(new NoteValue(ParseNumber(token.Groups["partial"], 1)), ThreeFour);
                continue;
            }

            if (remaining <= 0)
            {
                bars.Add([]);
                remaining = nextLength;
                nextLength = ThreeFour.Numerator;
            }

            if (token.Groups["value"].Success)
            {
                value = new NoteValue(ParseNumber(token.Groups["value"], 1), token.Groups["dots"].Length);
            }

            string what = token.Groups["what"].Value;
            if (what is not ("r" or "s"))
            {
                previous = GetNearestPitch(previous, what, token.Groups["octave"].Value);
            }

            bars[^1].Add(new PrintedEvent(what is "r" or "s" ? [] : [previous], value, IsSilence: what == "s"));
            remaining -= MusicalTime.GetBeats(value, ThreeFour);
        }

        return bars;
    }

    /// <summary>LilyPond's relative octave: at most a fourth from the previous note, then moved by each ' or ,.</summary>
    private static Pitch GetNearestPitch(Pitch previous, string name, string octaveMarks)
    {
        var letter = Enum.Parse<NoteLetter>(name[..1], ignoreCase: true);
        int alter = name.Length == 1 ? 0 : name[1] == 's' ? 1 : -1;
        int octave = (previous.DiatonicIndex - (int)letter + 3) / 7;
        return new Pitch(letter, alter, octave + octaveMarks.Count(mark => mark == '\'') - octaveMarks.Count(mark => mark == ','));
    }

    private static Score CreateScore(string title, TimeSignature timeSignature, IEnumerable<ScoreMeasure> measures) =>
        new(title, timeSignature, new Tempo(120), 0, [.. measures]);

    private static ScoreMeasure BuildMeasure(
        int index, TimeSignature timeSignature, IEnumerable<(Staff Staff, IEnumerable<PrintedEvent> Events)> voices)
    {
        var notes = new List<ScoreNote>();
        var rests = new List<ScoreRest>();
        foreach (var (staff, events) in voices)
        {
            double beat = 0;
            foreach (var printed in events)
            {
                notes.AddRange(printed.Pitches.Select(pitch => new ScoreNote(pitch, printed.Value, index, beat, staff)));
                if (printed.Pitches.Count == 0 && !printed.IsSilence)
                {
                    rests.Add(new ScoreRest(printed.Value, index, beat, staff));
                }

                beat += MusicalTime.GetBeats(printed.Value, timeSignature);
            }
        }

        return new ScoreMeasure(notes, rests);
    }

    private static Pitch ParsePitch(string text) =>
        Pitch.TryParse(text, out Pitch pitch) ? pitch : throw new FormatException($"'{text}' is not a pitch.");

    private static int ParseNumber(Group group, int absent) =>
        group.Success ? int.Parse(group.Value, CultureInfo.InvariantCulture) : absent;

    [GeneratedRegex(@"^(?<what>[^=]+)=(?<value>\d+)(?<dots>\.*)(\((?<actual>\d+):(?<normal>\d+)\))?$")]
    private static partial Regex FactPattern();

    [GeneratedRegex("%.*")]
    private static partial Regex CommentPattern();

    [GeneratedRegex(@"\\partial (?<partial>\d+)|(?<=\s)(?<what>[a-g][sf]?|r|s)(?<octave>[',]*)[!?]?((?<value>\d+)(?<dots>\.*))?(\\trill)?(?=\s)")]
    private static partial Regex LilyPondPattern();

    /// <param name="Pitches">The notes struck together, or none for a rest or silence.</param>
    private sealed record PrintedEvent(IReadOnlyList<Pitch> Pitches, NoteValue Value, bool IsSilence);
}
