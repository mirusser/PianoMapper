using System.Text.Json;
using System.Xml.Linq;
using PianoMapper.Music;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class ComplexPdfScoreImportTests
{
    [Theory]
    [InlineData("bach-minuet-bwv-anh120", 30)]
    [InlineData("chopin-prelude-9", 12)]
    [InlineData("pathetique-page-1", 19)]
    [InlineData("Mozart_K331_1st-mov", 31)]
    public void Normalize_RealAudiverisPdfRecognitions_LoadsEveryRecognizedMeasure(string name, int measureCount)
    {
        Score score = Read(Normalize(name));

        Assert.Equal(measureCount, score.Measures.Count);
        Assert.Contains(score.Measures, measure => measure.Notes.Any(note => note.Staff == Staff.Bass));
        if (name == "chopin-prelude-9")
        {
            Assert.Contains(score.Measures.SelectMany(measure => measure.Notes), note => note.Voice is not null);
            Assert.Contains(score.Measures.SelectMany(measure => measure.Directions ?? []), direction => direction.Kind == ScoreDirectionKind.PedalStart);
        }

        if (name == "pathetique-page-1")
        {
            Assert.Contains(score.Measures, measure => measure.TimeSignature == new TimeSignature(2, new NoteValue(2)));
            Assert.Contains(score.Measures.SelectMany(measure => measure.Notes), note => note.NoteValue.Denominator == 128);
        }
    }

    [Fact]
    public void Normalize_BeethovenRecognition_KeepsBothPrintedTempoWords()
    {
        Score score = Read(Normalize("pathetique-page-1"));

        Assert.Contains("Grave", GetWords(score.Measures[0]));
        Assert.Contains("Allegro di molto e con brio", GetWords(score.Measures[10]));
    }

    [Fact]
    public void Apply_BachSourceVerifiedMeterPickupAndFiveTrills_RepairsRecognizedScore()
    {
        // At 300 DPI the 3/4 is not read.
        byte[] baseline = Normalize("bach-minuet-bwv-anh120-300dpi");
        var archive = MusicXmlArchive.Open(baseline);
        Assert.Empty(archive.Score.Descendants("trill-mark"));
        // The published LilyPond source has two quarter-note pickups and two complementary short endings.
        // All five printed trills correspond to these exact note addresses in the captured recognition.
        (int Measure, int Note, string Pitch)[] trills = [(22, 1, "F#5"), (23, 4, "B2"), (24, 1, "G#5"), (25, 4, "C#3"), (28, 1, "B4")];
        var operations = new List<object>
        {
            MeasureTiming(0, 3, 4), MeasureTiming(12), MeasureTiming(13), MeasureTiming(29),
        };
        operations.AddRange(trills.Select(trill => new
        {
            kind = ScoreCorrectionKinds.Ornament,
            target = new { partId = "P1", measureIndex = trill.Measure, noteIndex = trill.Note },
            old = Array.Empty<string>(),
            @new = new[] { "trill-mark" },
            explanation = "Confirmed in the published source",
        }));
        string review = JsonSerializer.Serialize(new
        {
            version = 2, coverage = "complete", uncertain = false, operations,
            unsupportedChanges = Array.Empty<object>(), summary = "Source-verified meter, pickups and trills",
        });

        byte[] corrected = new MusicXmlCorrectionPatcher().Apply(baseline, "Bach", review);
        Score score = Read(corrected);

        Assert.Equal(new TimeSignature(3, new NoteValue(4)), score.TimeSignature);
        Assert.Equal([1d, 2d, 1d, 2d], new[] { 0, 12, 13, 29 }.Select(index => score.Measures[index].LengthInBeats!.Value));
        Assert.Equal(trills.Select(trill => trill.Pitch), score.Measures.SelectMany(measure => measure.Notes)
            .Where(note => note.Ornament == ScoreOrnament.TrillMark).Select(note => note.Pitch.ToString()));
        Assert.Empty(MusicXmlArchive.Open(baseline).Score.Descendants("trill-mark"));
    }

    [Fact]
    public void Read_MozartReferenceWithGraceNotes_KeepsThemOutOfTheNotes()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "complex-score-import", "Mozart_K331_1st-mov.musicxml");
        XElement[] written = [.. XDocument.Load(path).Descendants("note").Where(note => note.Element("rest") is null)];

        Score score = new MusicXmlScoreReader().Read(path);

        Assert.Equal(written.Count(note => note.Element("grace") is null), score.Measures.Sum(measure => measure.Notes.Count));
        Assert.Equal(4, score.Measures.Sum(measure => measure.GraceNotes.Count));
    }

    private static IEnumerable<string?> GetWords(ScoreMeasure measure) => (measure.Directions ?? [])
        .Where(direction => direction.Kind == ScoreDirectionKind.Words)
        .Select(direction => direction.Text);

    private static object MeasureTiming(int measure, int? beats = null, int? beatType = null) => new
    {
        kind = ScoreCorrectionKinds.MeasureTiming,
        target = new { partId = "P1", measureIndex = measure, noteIndex = 0 },
        old = new { beats = (int?)null, beatType = (int?)null, @implicit = false },
        @new = new { beats, beatType, @implicit = true },
        explanation = "Confirmed in the published source",
    };

    private static byte[] Normalize(string name) => new AudiverisMusicXmlNormalizer().Normalize(File.ReadAllBytes(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "complex-score-import", name + "-audiveris.mxl")));

    private static Score Read(byte[] archive)
    {
        using var stream = new MemoryStream(archive, writable: false);
        return new MusicXmlScoreReader().Read(stream, "recognized.mxl");
    }
}
