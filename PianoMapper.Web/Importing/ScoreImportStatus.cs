using System.Globalization;
using PianoMapper.Music;

namespace PianoMapper.Web.Importing;

internal static class ScoreImportStatus
{
    /// <summary>The line that says a score was imported: its title and length.</summary>
    internal static string Describe(Score score)
    {
        ArgumentNullException.ThrowIfNull(score);

        string title = string.IsNullOrWhiteSpace(score.Title) ? "score" : score.Title;
        // A no-break space keeps the number with its unit when a long title wraps.
        return $"Imported {title} · {score.Measures.Count}\u00A0{(score.Measures.Count == 1 ? "measure" : "measures")}";
    }

    /// <summary>
    /// What the importer left out or simplified, and how many times, so a file that looks different from its source says
    /// why; null when it kept everything.
    /// </summary>
    internal static string? DescribeSimplifications(IReadOnlyList<MusicXmlImportWarning> warnings)
    {
        ArgumentNullException.ThrowIfNull(warnings);

        if (warnings.Count == 0)
        {
            return null;
        }

        string constructs = string.Join(", ", warnings.Select(warning => warning.Count == 1
            ? warning.Construct
            : string.Create(CultureInfo.InvariantCulture, $"{warning.Construct} ×{warning.Count}")));
        return $"Simplified on import: {constructs}.";
    }
}
