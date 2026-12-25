using PianoMapper.Music;

namespace PianoMapper.Web.Components;

/// <summary>The line under a score's title: only what the score really says about itself.</summary>
internal static class ScoreDetails
{
    /// <summary>E.g. "Op. 100 No. 2 · 33 measures · A minor", without the parts that are not known.</summary>
    internal static string Describe(Score score)
    {
        ArgumentNullException.ThrowIfNull(score);
        int measureCount = score.Measures.Count;
        string?[] details =
        [
            GetWorkNumber(score),
            measureCount == 1 ? "1 measure" : $"{measureCount} measures",
            ScoreKey.FindName(score),
        ];
        return string.Join(" · ", details.Where(detail => detail is not null));
    }

    // A file can give the number alone ("2"), which says nothing here, and many titles have it already.
    private static string? GetWorkNumber(Score score) =>
        score.WorkNumber is { } number && number.Any(char.IsLetter) &&
        !score.Title.Contains(number, StringComparison.CurrentCultureIgnoreCase)
            ? number
            : null;
}
