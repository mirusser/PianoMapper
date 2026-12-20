namespace PianoMapper.Server.Omr;

/// <summary>
/// The wording the learner sees under "Simplified on import" for what a recognizer may have read wrong; ASCII only, as it
/// can travel in a header.
/// </summary>
internal static class ImportWarnings
{
    internal static IReadOnlyList<string> Describe(AudiverisReadingProblems problems)
    {
        ArgumentNullException.ThrowIfNull(problems);
        var warnings = new List<string>();
        int[] suspectMeasures = [.. problems.OverfullMeasures.Concat(problems.ShortMeasures).Union(problems.SuspectMeasures).Order()];
        if (suspectMeasures.Length > 0)
        {
            warnings.Add(DescribeSuspectMeasures(suspectMeasures));
        }

        warnings.AddRange(problems.LostMeasures.Select(measure => $"measure {measure.Number} on page {measure.Page} is missing"));
        if (problems.StavesWithoutClef > 0)
        {
            warnings.Add(problems.StavesWithoutClef == 1
                ? "clef not read on 1 staff (its notes may be wrong)"
                : $"clef not read on {problems.StavesWithoutClef} staves (their notes may be wrong)");
        }

        return warnings;
    }

    internal static string DescribeSuspectMeasures(IReadOnlyList<int> measures) =>
        $"{(measures.Count == 1 ? "measure" : "measures")} {string.Join(", ", measures)} may be misread";
}
