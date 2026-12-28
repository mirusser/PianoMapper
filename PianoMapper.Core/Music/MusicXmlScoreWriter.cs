using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace PianoMapper.Music;

/// <summary>
/// Writes a <see cref="Score"/> as compressed MusicXML (<c>.mxl</c>): one piano part on a grand staff, the treble staff as
/// staff 1 and the bass staff as staff 2. What it writes reads back through <see cref="MusicXmlScoreReader"/> as the same
/// score. Voices and the stop ends of ties, which the reader does not need, are written for other notation programs.
/// </summary>
public sealed partial class MusicXmlScoreWriter
{
    private const string CompressedMusicXmlMimeType = "application/vnd.recordare.musicxml";
    private const string MusicXmlMediaType = "application/vnd.recordare.musicxml+xml";
    private const string MimeTypeEntryName = "mimetype";
    private const string ContainerEntryName = "META-INF/container.xml";
    private const string ScoreEntryName = "score.musicxml";
    private const string MusicXmlVersion = "4.0";
    private const string PartId = "P1";
    private const string PartName = "Piano";
    private const string DurationElementName = "duration";
    private const string StaffElementName = "staff";
    private const string VoiceElementName = "voice";
    private const string TypeAttributeName = "type";
    private const string NumberAttributeName = "number";
    private const int TrebleStaffNumber = 1;
    private const int BassStaffNumber = 2;
    private const int MaximumDivisions = 1_000_000;

    // Onsets are stored as beats in a double; one closer than this to a fraction is taken to be that fraction.
    private const double QuarterNoteTolerance = 1e-6;

    private static readonly XmlWriterSettings XmlSettings = new()
    {
        Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        Indent = true,
        CloseOutput = false,
    };

    public byte[] Write(Score score)
    {
        ArgumentNullException.ThrowIfNull(score);

        var state = new PartState(score, GetDivisions(score));
        var part = new XElement("part", new XAttribute("id", PartId));
        for (int index = 0; index < score.Measures.Count; index++)
        {
            part.Add(WriteMeasure(index, state));
        }

        var document = new XDocument(
            new XElement(
                "score-partwise",
                new XAttribute("version", MusicXmlVersion),
                new XElement(
                    "work",
                    score.WorkNumber is null ? null : new XElement("work-number", score.WorkNumber),
                    new XElement("work-title", score.Title)),
                new XElement(
                    "part-list",
                    new XElement("score-part", new XAttribute("id", PartId), new XElement("part-name", PartName))),
                part));
        return Compress(document);
    }

    private static XElement WriteMeasure(int index, PartState state)
    {
        ScoreMeasure measure = state.Score.Measures[index];
        var element = new XElement("measure", new XAttribute(NumberAttributeName, index + 1));
        state.WrittenTimeSignature = measure.TimeSignature ?? state.WrittenTimeSignature;
        double writtenLength = state.WrittenTimeSignature.Numerator * MusicalTime.GetBeats(
            state.WrittenTimeSignature.BeatNoteValue, state.Score.TimeSignature);
        if (measure.LengthInBeats is { } length && length != writtenLength)
        {
            element.Add(new XAttribute("implicit", "yes"));
        }

        if (measure.LeftBarline is { } leftBarline)
        {
            element.Add(WriteBarline(leftBarline, "left"));
        }

        if (WriteAttributes(index, measure, state) is { } attributes)
        {
            element.Add(attributes);
        }

        if (index == 0)
        {
            element.Add(new XElement("sound", new XAttribute("tempo", Format(state.QuarterNotesPerMinute))));
        }

        // Every direction is written here, at the measure's start, and placed by its offset.
        foreach (var direction in measure.Directions ?? [])
        {
            element.Add(WriteDirection(direction, state));
        }

        WriteEvents(element, measure, state, isLastMeasure: index == state.Score.Measures.Count - 1);

        if (measure.RightBarline is { } rightBarline)
        {
            element.Add(WriteBarline(rightBarline, "right"));
        }

        return element;
    }

    private static XElement? WriteAttributes(int index, ScoreMeasure measure, PartState state)
    {
        if (index == 0)
        {
            TimeSignature meter = state.Score.TimeSignature;
            if (meter.BeatNoteValue is not { Dots: 0, TupletActualNotes: 1, TupletNormalNotes: 1 })
            {
                throw new NotSupportedException("A time signature whose beat is dotted or a tuplet cannot be written as MusicXML.");
            }

            return new XElement(
                "attributes",
                new XElement("divisions", state.Divisions),
                WriteKey(state.KeyFifths),
                WriteTime(meter, state.Score.TimeSymbol),
                new XElement("staves", BassStaffNumber),
                WriteClef(TrebleStaffNumber, "G", 2),
                WriteClef(BassStaffNumber, "F", 4));
        }

        var attributes = new XElement("attributes");
        if (measure.KeyFifths is { } keyFifths && keyFifths != state.KeyFifths)
        {
            state.KeyFifths = keyFifths;
            attributes.Add(WriteKey(keyFifths));
        }

        if (measure.TimeSignature is { } signature)
        {
            attributes.Add(WriteTime(signature, measure.TimeSymbol));
        }

        return attributes.HasElements ? attributes : null;
    }

    private static XElement WriteTime(TimeSignature meter, ScoreTimeSymbol? symbol)
    {
        if (meter.BeatNoteValue is not { Dots: 0, TupletActualNotes: 1, TupletNormalNotes: 1 })
        {
            throw new NotSupportedException("A time signature whose beat is dotted or a tuplet cannot be written as MusicXML.");
        }

        return new XElement(
            "time",
            symbol switch
            {
                null => null,
                ScoreTimeSymbol.Common => new XAttribute("symbol", "common"),
                ScoreTimeSymbol.Cut => new XAttribute("symbol", "cut"),
                _ => throw new ArgumentOutOfRangeException(nameof(symbol), symbol, "Unknown time symbol."),
            },
            new XElement("beats", meter.Numerator),
            new XElement("beat-type", meter.BeatNoteValue.Denominator));
    }

    private static XElement WriteKey(int fifths) => new("key", new XElement("fifths", fifths));

    private static XElement WriteClef(int staffNumber, string sign, int line) =>
        new(
            "clef",
            new XAttribute(NumberAttributeName, staffNumber),
            new XElement("sign", sign),
            new XElement("line", line));

    private static int GetStaffNumber(Staff staff) => staff == Staff.Bass ? BassStaffNumber : TrebleStaffNumber;

    private static string Format(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static byte[] Compress(XDocument score)
    {
        var container = new XDocument(
            new XElement(
                "container",
                new XElement(
                    "rootfiles",
                    new XElement(
                        "rootfile",
                        new XAttribute("full-path", ScoreEntryName),
                        new XAttribute("media-type", MusicXmlMediaType)))));

        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            // The mimetype entry comes first and uncompressed, as the MusicXML container format asks.
            using (var mimeType = archive.CreateEntry(MimeTypeEntryName, CompressionLevel.NoCompression).Open())
            {
                mimeType.Write(Encoding.ASCII.GetBytes(CompressedMusicXmlMimeType));
            }

            SaveEntry(archive, ContainerEntryName, container);
            SaveEntry(archive, ScoreEntryName, score);
        }

        return output.ToArray();
    }

    private static void SaveEntry(ZipArchive archive, string name, XDocument document)
    {
        using var stream = archive.CreateEntry(name, CompressionLevel.Optimal).Open();
        using var writer = XmlWriter.Create(stream, XmlSettings);
        document.Save(writer);
    }

    // The divisions per quarter note: the smallest count in which every duration, onset and measure length is whole.
    private static int GetDivisions(Score score)
    {
        long divisions = 1;
        void Include(long denominator)
        {
            divisions = divisions / GreatestCommonDivisor(divisions, denominator) * denominator;
            if (divisions > MaximumDivisions)
            {
                throw new NotSupportedException("The score's rhythms are too fine to be written as MusicXML.");
            }
        }

        foreach (var measure in score.Measures)
        {
            Include(GetDenominator(BeatsToQuarterNotes(GetMeasureLengthInBeats(score, measure), score.TimeSignature)));
            foreach (var note in measure.Notes)
            {
                Include(GetQuarterNotes(note.NoteValue).Denominator);
                Include(GetDenominator(BeatsToQuarterNotes(note.BeatOffset, score.TimeSignature)));
            }

            foreach (var rest in measure.Rests)
            {
                Include(GetQuarterNotes(rest.NoteValue).Denominator);
                Include(GetDenominator(BeatsToQuarterNotes(rest.BeatOffset, score.TimeSignature)));
            }

            foreach (var graceNote in measure.GraceNotes)
            {
                Include(GetDenominator(BeatsToQuarterNotes(graceNote.BeatOffset, score.TimeSignature)));
            }

            foreach (var direction in measure.Directions ?? [])
            {
                Include(GetDenominator(BeatsToQuarterNotes(direction.BeatOffset, score.TimeSignature)));
            }
        }

        return (int)divisions;
    }

    private static double GetMeasureLengthInBeats(Score score, ScoreMeasure measure) =>
        measure.LengthInBeats ?? score.TimeSignature.Numerator;

    // The same conversion the reader makes, the other way: a beat is a 1/denominator note.
    private static double BeatsToQuarterNotes(double beats, TimeSignature meter) =>
        beats * 4 / meter.BeatNoteValue.Denominator;

    private static (long Numerator, long Denominator) GetQuarterNotes(NoteValue value)
    {
        long numerator = 4 * ((2L << value.Dots) - 1) * value.TupletNormalNotes;
        long denominator = (1L << value.Dots) * value.Denominator * value.TupletActualNotes;
        long divisor = GreatestCommonDivisor(numerator, denominator);
        return (numerator / divisor, denominator / divisor);
    }

    // The denominator of the simplest fraction within tolerance of the value, from its continued fraction.
    private static long GetDenominator(double quarterNotes)
    {
        double remainder = quarterNotes;
        (long previousNumerator, long numerator) = (0, 1);
        (long previousDenominator, long denominator) = (1, 0);
        while (true)
        {
            double whole = Math.Floor(remainder);
            (previousNumerator, numerator) = (numerator, ((long)whole * numerator) + previousNumerator);
            (previousDenominator, denominator) = (denominator, ((long)whole * denominator) + previousDenominator);
            double difference = remainder - whole;
            if (Math.Abs(quarterNotes - ((double)numerator / denominator)) <= QuarterNoteTolerance || difference == 0)
            {
                return denominator;
            }

            if (denominator > MaximumDivisions)
            {
                throw new NotSupportedException($"The position {quarterNotes} cannot be written as MusicXML.");
            }

            remainder = 1 / difference;
        }
    }

    private static long GreatestCommonDivisor(long first, long second)
    {
        while (second != 0)
        {
            (first, second) = (second, first % second);
        }

        return Math.Abs(first);
    }

    // What carries from one measure to the next while a score is written.
    private sealed class PartState
    {
        internal PartState(Score score, int divisions)
        {
            Score = score;
            Divisions = divisions;
            KeyFifths = score.KeyFifths;
            WrittenTimeSignature = score.TimeSignature;
            QuarterNotesPerMinute = score.Tempo.BeatsPerMinute / MusicalTime.GetBeats(new NoteValue(4), score.TimeSignature);
            CurrentQuarterNotesPerMinute = QuarterNotesPerMinute;
            TieStops = FindTieStops();
            OctaveShiftEnds = FindOctaveShiftEnds();
        }

        internal Score Score { get; }

        internal int Divisions { get; }

        internal double QuarterNotesPerMinute { get; }
        internal double CurrentQuarterNotesPerMinute { get; set; }

        /// <summary>The key signature in effect.</summary>
        internal int KeyFifths { get; set; }

        internal TimeSignature WrittenTimeSignature { get; set; }

        /// <summary>The active octave shift on each staff, independent of the other staff's notes.</summary>
        internal Dictionary<Staff, int> ActiveOctaveShifts { get; } = [];

        /// <summary>The notes a tie from an earlier note ends on.</summary>
        internal HashSet<ScoreNote> TieStops { get; }

        /// <summary>The last written note of each octave shift, so its stop stands before any following rest or backup.</summary>
        internal HashSet<ScoreNote> OctaveShiftEnds { get; }

        private HashSet<ScoreNote> FindOctaveShiftEnds()
        {
            var ends = new HashSet<ScoreNote>(ReferenceEqualityComparer.Instance);
            foreach (var staffNotes in Score.Measures.SelectMany(measure => measure.Notes).GroupBy(note => note.Staff))
            {
                ScoreNote? previous = null;
                foreach (ScoreNote note in staffNotes)
                {
                    if (previous is { SoundingOctavesAboveNotated: not 0 } &&
                        previous.SoundingOctavesAboveNotated != note.SoundingOctavesAboveNotated)
                    {
                        ends.Add(previous);
                    }

                    previous = note;
                }

                if (previous is { SoundingOctavesAboveNotated: not 0 })
                {
                    ends.Add(previous);
                }
            }

            return ends;
        }

        internal int ToDivisions(double beats) =>
            (int)Math.Round(BeatsToQuarterNotes(beats, Score.TimeSignature) * Divisions, MidpointRounding.AwayFromZero);

        internal int ToDivisions(NoteValue value)
        {
            (long numerator, long denominator) = GetQuarterNotes(value);
            return (int)(numerator * Divisions / denominator);
        }

        internal int GetLengthInDivisions(ScoreMeasure measure) => ToDivisions(GetMeasureLengthInBeats(Score, measure));

        // A tie ends on the note of the same pitch that starts where the tied note ends, in its measure or the next.
        private HashSet<ScoreNote> FindTieStops()
        {
            var stops = new HashSet<ScoreNote>(ReferenceEqualityComparer.Instance);
            for (int index = 0; index < Score.Measures.Count; index++)
            {
                ScoreMeasure measure = Score.Measures[index];
                int length = GetLengthInDivisions(measure);
                foreach (var note in measure.Notes.Where(note => note.TiesToNext))
                {
                    int end = ToDivisions(note.BeatOffset) + ToDivisions(note.NoteValue);
                    (int targetIndex, int onset) = end < length ? (index, end) : (index + 1, end - length);
                    if (targetIndex >= Score.Measures.Count)
                    {
                        continue;
                    }

                    ScoreNote? stop = Score.Measures[targetIndex].Notes
                        .Where(candidate => candidate.Pitch.MidiNumber == note.Pitch.MidiNumber &&
                            ToDivisions(candidate.BeatOffset) == onset)
                        .OrderBy(candidate => candidate.Staff == note.Staff ? 0 : 1)
                        .FirstOrDefault();
                    if (stop is not null)
                    {
                        stops.Add(stop);
                    }
                }
            }

            return stops;
        }
    }
}
