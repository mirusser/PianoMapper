using System.Globalization;
using System.Text.RegularExpressions;
using PianoMapper.Music;
using PianoMapper.Server.Omr;
using Xunit.Abstractions;

namespace PianoMapper.Tests.UnitTests;

public sealed partial class PdfRecognitionAccuracyTests(ITestOutputHelper output)
{
    private const string Bach = "bach-minuet-bwv-anh120";
    private const string Beethoven = "pathetique-page-1";
    private const string Chopin = "chopin-prelude-9";
    private const string Mozart = "Mozart_K331_1st-mov";

    [Theory]
    [InlineData(Bach, 30, 3)]
    [InlineData(Beethoven, 19, 4)]
    [InlineData(Chopin, 12, 4)]
    [InlineData(Mozart, 31, 6)]
    public void Read_PrintedScore_EveryStaffFillsEveryBar(string name, int bars, int beats)
    {
        Score printed = PrintedScore.Read(name);

        Assert.Equal(bars, printed.Measures.Count);
        Assert.Equal(beats, printed.TimeSignature.Numerator);
        // Bach's two pickups and the two short bars that complete them.
        Dictionary<int, double> partialBars = name == Bach ? new() { [0] = 1, [12] = 2, [13] = 1, [29] = 2 } : [];
        Assert.All(printed.Measures, (measure, index) =>
            Assert.Equal(partialBars.GetValueOrDefault(index, beats), PdfRecognitionAccuracy.GetContentLength(measure, printed.TimeSignature), 6));
    }

    // The errors of the stored recognitions as of 2026-12-20, also listed in the fixture README. Lower a number when the
    // import improves, and never raise one without a reason.
    [Theory]
    [InlineData(Bach, 0, 0, 0, 0)]
    [InlineData(Beethoven, 0, 0, 0, 0)]
    [InlineData(Chopin, 0, 6, 18, 0)]
    [InlineData(Mozart, 10, 14, 24, 1)]
    public void Measure_StoredRecognition_HasItsRecordedErrors(string name, int pitches, int rhythms, int missingOrExtra, int bars)
    {
        var report = PdfRecognitionAccuracy.Measure(PrintedScore.Read(name), RecognizedScore.ReadStored(name));

        output.WriteLine($"{name}: {report.Errors}; bars {string.Join(", ", report.WrongBars)}");
        foreach (string detail in report.Details)
        {
            output.WriteLine(detail);
        }

        Assert.Equal(new PdfRecognitionErrors(pitches, rhythms, missingOrExtra, bars), report.Errors);
    }

    // What the learner is told to check. Mozart's bar 10 is right but lacks two grace notes; the other right ones were repaired.
    // Its bar 14 is right too: there the reference has an eighth for a quarter.
    [Theory]
    [InlineData(Bach, new int[0], new int[0])]
    [InlineData(Beethoven, new[] { 4, 8, 10, 15 }, new int[0])]
    [InlineData(Chopin, new[] { 3, 4, 8, 9, 10, 11, 12 }, new int[0])]
    [InlineData(Mozart, new[] { 2, 3, 5, 6, 9, 10, 12, 13, 16, 17, 18, 19, 20, 23, 24, 25, 26, 27, 28, 29, 30, 31 }, new[] { 7, 14 })]
    public void Import_StoredRecognition_ListsItsMeasuresWorthChecking(string name, int[] listed, int[] wrongButNotListed)
    {
        AudiverisReading reading = RecognizedScore.ReadStored(name);

        AudiverisReadingProblems problems = AudiverisReadingCheck.Find(PdfRecognitionAccuracy.Import(reading), string.Empty);

        int[] suspects = [.. problems.OverfullMeasures.Concat(problems.ShortMeasures).Union(problems.SuspectMeasures).Order()];
        output.WriteLine($"{name}: suspect bars {string.Join(", ", suspects)}");
        Assert.Equal(listed, suspects);
        IEnumerable<int> wrong = PdfRecognitionAccuracy.Measure(PrintedScore.Read(name), reading).Details
            .Select(detail => int.Parse(MeasurePattern().Match(detail).Groups[1].ValueSpan, CultureInfo.InvariantCulture));
        Assert.Equal(wrongButNotListed, wrong.Distinct().Except(suspects).Order());
    }

    [GeneratedRegex(@"measure (\d+),")]
    private static partial Regex MeasurePattern();
}
