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
}
