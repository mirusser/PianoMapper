using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using PianoMapper.Music;
using PianoMapper.Server.Omr;
using PianoMapper.Tests.IntegrationTests;

namespace PianoMapper.Tests.UnitTests;

/// <summary>Counts the pitch, rhythm and bar errors of an Audiveris recognition against what the PDF prints.</summary>
internal static class PdfRecognitionAccuracy
{
    private const double BeatTolerance = 1e-6;

    internal static PdfRecognitionReport Measure(Score printed, AudiverisReading reading)
    {
        byte[] normalized = Import(reading);
        Score recognized;
        using (var stream = new MemoryStream(normalized, writable: false))
        {
            recognized = new MusicXmlScoreReader().Read(stream, "recognized.mxl");
        }

        ScoreMeasure?[] bars = PlaceByNumber(recognized, normalized, printed.TimeSignature);
        Score aligned = recognized with
        {
            Measures = [.. bars.Select(bar => bar ?? new ScoreMeasure([], []))],
        };
        // Fingering and marks are not in every reference, so only events, pitches and rhythms count.
        string[] details = [.. AiScoreErrorComparison.Compare(printed, aligned, null).Errors
            .Where(error => !HasField(error, "fingering") && !HasField(error, "marks"))];
        int[] wrongBars = [.. Enumerable.Range(0, Math.Max(printed.Measures.Count, bars.Length))
            .Where(index => IsWrongBar(printed, index, bars.ElementAtOrDefault(index)))
            .Select(index => index + 1)];
        return new PdfRecognitionReport(
            new PdfRecognitionErrors(
                details.Count(error => HasField(error, "pitch")),
                details.Count(error => HasField(error, "rhythm")),
                details.Count(error => HasField(error, "event") || HasField(error, "kind")),
                wrongBars.Length),
            wrongBars,
            details);
    }

    /// <returns>The score as the app imports it.</returns>
    internal static byte[] Import(AudiverisReading reading) =>
        new AudiverisRhythmRepair(new AudiverisMusicXmlNormalizer(), NullLogger<AudiverisRhythmRepair>.Instance)
            .NormalizeAndRepair(reading, CancellationToken.None);

    /// <summary>Where the last note or rest of a bar ends, in beats, whole-measure rests aside.</summary>
    internal static double GetContentLength(ScoreMeasure measure, TimeSignature meter) =>
        measure.Notes.Select(note => note.BeatOffset + MusicalTime.GetBeats(note.NoteValue, meter))
            .Concat(measure.Rests.Where(rest => !rest.IsMeasureRest)
                .Select(rest => rest.BeatOffset + MusicalTime.GetBeats(rest.NoteValue, meter)))
            .DefaultIfEmpty().Max();

    private static bool HasField(string error, string field) => error.Contains($" {field}: baseline ", StringComparison.Ordinal);

    /// <summary>
    /// The recognized bars at the place of their printed ones, with their beats counted in the printed meter's. Audiveris
    /// keeps its own bar numbers when its export loses a bar, so a gap in them is a lost bar and stays empty here.
    /// </summary>
    private static ScoreMeasure?[] PlaceByNumber(Score recognized, byte[] normalized, TimeSignature meter)
    {
        double beat = MusicalTime.GetBeats(recognized.TimeSignature.BeatNoteValue, meter);
        var bars = new List<ScoreMeasure?>();
        int? previous = null;
        foreach (var (measure, element) in recognized.Measures.Zip(MusicXmlArchive.Open(normalized).Score.Descendants("measure")))
        {
            // The bar that completes a pickup has a number of its own, such as X12.
            if (int.TryParse(element.Attribute("number")?.Value, CultureInfo.InvariantCulture, out int number))
            {
                bars.AddRange(Enumerable.Repeat<ScoreMeasure?>(null, number - (previous ?? number - 1) - 1));
                previous = number;
            }

            int place = bars.Count;
            bars.Add(measure with
            {
                Notes = [.. measure.Notes.Select(note => note with { MeasureIndex = place, BeatOffset = note.BeatOffset * beat })],
                Rests = [.. measure.Rests.Select(rest => rest with { MeasureIndex = place, BeatOffset = rest.BeatOffset * beat })],
                LengthInBeats = (measure.LengthInBeats ?? recognized.TimeSignature.Numerator) * beat,
            });
        }

        return [.. bars];
    }

    private static bool IsWrongBar(Score printed, int index, ScoreMeasure? bar)
    {
        if (bar is null || index >= printed.Measures.Count)
        {
            return true;
        }

        double length = GetContentLength(printed.Measures[index], printed.TimeSignature);
        double content = GetContentLength(bar, printed.TimeSignature);
        if (bar.Rests.Any(rest => rest.IsMeasureRest))
        {
            content = Math.Max(content, length);
        }

        return Math.Abs(bar.LengthInBeats!.Value - length) > BeatTolerance || Math.Abs(content - length) > BeatTolerance;
    }
}
