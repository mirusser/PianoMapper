using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class ImportWarningsTests
{
    [Fact]
    public void Describe_NoProblems_IsEmpty() =>
        Assert.Empty(ImportWarnings.Describe(new AudiverisReadingProblems([], [], [], 0)));

    [Fact]
    public void Describe_EveryKindOfProblem_NamesTheMeasuresInOrderAndWhatIsMissing() =>
        Assert.Equal(
            [
                "measures 2, 4, 10 may be misread",
                "measure 8 on page 1 is missing",
                "measure 3 on page 2 is missing",
                "clef not read on 7 staves (their notes may be wrong)",
            ],
            ImportWarnings.Describe(new AudiverisReadingProblems([4, 10], [2], [(1, 8), (2, 3)], 7)));

    [Fact]
    public void Describe_SuspectMeasures_AreNamedAmongTheOthers() =>
        Assert.Equal(
            ["measures 2, 3, 4, 10 may be misread"],
            ImportWarnings.Describe(new AudiverisReadingProblems([10], [3], [], 0) { SuspectMeasures = [2, 4] }));

    [Fact]
    public void Describe_OneOfEach_UsesTheSingular() =>
        Assert.Equal(
            ["measure 4 may be misread", "clef not read on 1 staff (its notes may be wrong)"],
            ImportWarnings.Describe(new AudiverisReadingProblems([4], [], [], 1)));

    [Fact]
    public void Describe_PhotoCoverage_SurvivesTheMusicXmlArchive()
    {
        var archive = MusicXmlArchive.Open(RecognizedScore.CreateThreeFour(("1", 3)));
        new PhotoCoverage(1, 2).Write(archive.Score);

        var warnings = ImportWarnings.Describe(AudiverisReadingCheck.Find(archive.Save(), string.Empty));

        Assert.Equal(["photo may be missing 1 staff", "photo may be missing 2 measures"], warnings);
    }

    [Fact]
    public void Measure_ImageWithNoReliableGeometryAndMostlyInvalidBars_ReportsUnverifiedCoverage()
    {
        var reading = new AudiverisReading(RecognizedScore.CreateThreeFour(("1", 4), ("2", 4), ("3", 3)), string.Empty);

        PhotoReadingQuality quality = PhotoReadingQuality.Measure(reading, geometry: null, new AudiverisMusicXmlNormalizer(), CancellationToken.None);

        Assert.True(quality.Coverage.IsUnverified);
        var archive = MusicXmlArchive.Open(reading.CompressedMusicXml);
        quality.Coverage.Write(archive.Score);
        Assert.Contains("photo staff and measure coverage could not be fully verified", ImportWarnings.Describe(AudiverisReadingCheck.Find(archive.Save(), string.Empty)));
    }
}
