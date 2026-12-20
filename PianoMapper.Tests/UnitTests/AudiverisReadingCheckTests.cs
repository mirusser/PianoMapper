using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class AudiverisReadingCheckTests
{
    // The bars are the ones the fixture README lists as wrong. Without its 3/4, every bar of Bach is too short.
    public static TheoryData<string, int[], int[]> StoredRecognitions => new()
    {
        { "bach-minuet-bwv-anh120", [], [] },
        { "bach-minuet-bwv-anh120-300dpi", [], [.. Enumerable.Range(1, 30)] },
        { "pathetique-page-1", [4, 10], [] },
        { "chopin-prelude-9", [4, 10], [] },
        { "Mozart_K331_1st-mov", [16, 17, 18, 25, 27, 28], [2, 9, 13] },
    };

    [Theory]
    [MemberData(nameof(StoredRecognitions))]
    public void Find_StoredRecognition_NamesTheBarsThatDoNotAddUp(string name, int[] overfull, int[] tooShort)
    {
        byte[] recognized = File.ReadAllBytes(PrintedScore.GetFixturePath(name + "-audiveris.mxl"));

        AudiverisReadingProblems problems = AudiverisReadingCheck.Find(recognized, string.Empty);

        Assert.Equal(overfull, problems.OverfullMeasures);
        Assert.Equal(tooShort, problems.ShortMeasures);
        Assert.Equal(overfull.Length + tooShort.Length, problems.Count);
    }

    // Copied from the logs Audiveris wrote while it read Beethoven and Chopin at 300 DPI. A fermata that could not be
    // exported is not a lost bar.
    [Fact]
    public void Find_LogWithMissingClefsAndALostBar_CountsThem()
    {
        const string log = """
            INFO  [pathetique-page-1]            StepMonitoring 98   | HEADERS
            WARN  [pathetique-page-1]               ClefBuilder 658  | Staff#2 no recognized header clef.
            WARN  [pathetique-page-1]               ClefBuilder 658  | Staff#4 no recognized header clef.
            INFO  [chopin-prelude-9]               StackRhythm 224  | S4 MeasureStack#8 no correct rhythm
            WARN  [chopin-prelude-9]           PartwiseBuilder 2228 | Error visiting Measure{#8} in {Page#1.1}
            java.lang.NullPointerException: Cannot invoke "org.audiveris.omr.math.Rational.compareTo(org.audiveris.omr.math.Rational)" because "w1.timeOffset" is null
            WARN  [bach-minuet-bwv-anh120]           PartwiseBuilder 1718 | Error visiting FermataInter#5140{(0.799/0.952) staff:5 FERMATA} in {Page#1.1}
            """;

        var problems = AudiverisReadingCheck.Find(RecognizedScore.CreateThreeFour(("1", 3)), log);

        Assert.Equal(2, problems.StavesWithoutClef);
        Assert.Equal([(1, 8)], problems.LostMeasures);
        Assert.Equal(3, problems.Count);
    }

    // Audiveris numbers the bars of every page from 1 and can report one more than once.
    [Fact]
    public void Find_BarsLostOnSeveralPages_NamesThePageOfEach()
    {
        const string log = """
            WARN  [score#1]           PartwiseBuilder 2228 | Error visiting Measure{#8} in {Page#1.1}
            WARN  [score#1]           PartwiseBuilder 2228 | Error visiting Measure{#8} in {Page#1.1}
            WARN  [score#12]          PartwiseBuilder 2228 | Error visiting Measure{#8} in {Page#12.1}
            """;

        var problems = AudiverisReadingCheck.Find(RecognizedScore.CreateThreeFour(("1", 3)), log);

        Assert.Equal([(1, 8), (12, 8)], problems.LostMeasures);
    }

    // The bars of the Bach minuet as Audiveris writes them at 350 DPI: two pickups, each with a later bar that completes it.
    [Fact]
    public void Find_PickupsAndTheBarsThatCompleteThem_AreNotShort()
    {
        byte[] recognized = RecognizedScore.CreateThreeFour(("0", 1), ("1", 3), ("12", 2), ("X12", 1), ("13", 3), ("28", 2));

        Assert.Equal(0, AudiverisReadingCheck.Find(recognized, string.Empty).Count);
    }

    [Theory]
    [InlineData(1, 2, 2, new[] { 2 })]
    [InlineData(1, 3, 1, new[] { 3 })]
    [InlineData(3, 2, 3, new[] { 2 })]
    public void Find_BarsThatCompleteNoPickup_AreShort(int first, int middle, int last, int[] expected)
    {
        byte[] recognized = RecognizedScore.CreateThreeFour((first == 3 ? "1" : "0", first), ("2", middle), ("3", last));

        Assert.Equal(expected, AudiverisReadingCheck.Find(recognized, string.Empty).ShortMeasures);
    }
}
