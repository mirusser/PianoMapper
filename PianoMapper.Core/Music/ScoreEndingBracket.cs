namespace PianoMapper.Music;

/// <summary>
/// A first or second ending's bracket (volta) over the measures <paramref name="FirstMeasure"/> to
/// <paramref name="LastMeasure"/>, both included.
/// </summary>
/// <param name="Label">The saved ending numbers as printed ("1.", "1., 2."), or empty for none.</param>
/// <param name="HasRightHook">Whether the bracket closes with a hook, or stops open.</param>
public sealed record ScoreEndingBracket(int FirstMeasure, int LastMeasure, string Label, bool HasRightHook)
{
    /// <summary>
    /// The brackets of a score, in order. One runs from the start of an ending to its end, whatever number that end carries.
    /// An end that recognition lost is taken to be, without a hook, at the first backward repeat, else before the next
    /// ending or forward repeat, else at the end of the score. An end without a start is no bracket.
    /// </summary>
    public static IReadOnlyList<ScoreEndingBracket> Find(Score score)
    {
        ArgumentNullException.ThrowIfNull(score);

        var brackets = new List<ScoreEndingBracket>();
        for (int first = 0; first < score.Measures.Count; first++)
        {
            if (score.Measures[first].LeftBarline?.Ending is not { Type: ScoreEndingType.Start } start)
            {
                continue;
            }

            int last = first;
            while (!EndsBracket(score, last))
            {
                last++;
            }

            bool hasRightHook = score.Measures[last].RightBarline?.Ending?.Type == ScoreEndingType.Stop;
            brackets.Add(new ScoreEndingBracket(first, last, CreateLabel(start.Numbers), hasRightHook));
        }

        return brackets;
    }

    private static bool EndsBracket(Score score, int measureIndex)
    {
        if (measureIndex == score.Measures.Count - 1)
        {
            return true;
        }

        ScoreBarline? right = score.Measures[measureIndex].RightBarline;
        ScoreBarline? nextLeft = score.Measures[measureIndex + 1].LeftBarline;
        return right?.Ending?.Type is ScoreEndingType.Stop or ScoreEndingType.Discontinue ||
            right?.Repeat == ScoreRepeatDirection.Backward ||
            nextLeft?.Ending?.Type == ScoreEndingType.Start ||
            nextLeft?.Repeat == ScoreRepeatDirection.Forward;
    }

    private static string CreateLabel(string numbers) =>
        string.Join(
            ", ",
            numbers
                .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(number => $"{number}."));
}
