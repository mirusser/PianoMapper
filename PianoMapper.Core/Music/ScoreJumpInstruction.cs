using System.Text.RegularExpressions;

namespace PianoMapper.Music;

/// <summary>What the words or sign of one jump mark say, such as "D.C. al Fine".</summary>
/// <param name="Destination">
/// The mark a D.C. or D.S. goes on to: <see cref="ScoreJumpKind.Fine"/>, <see cref="ScoreJumpKind.ToCoda"/>, or null when it
/// names none.
/// </param>
/// <param name="TakesRepeats">Whether it asks for the repeats again ("con repetizione").</param>
public sealed partial record ScoreJumpInstruction(
    ScoreJumpKind Kind,
    ScoreJumpKind? Destination = null,
    bool TakesRepeats = false)
{
    public const string SegnoSign = "𝄋";
    public const string CodaSign = "𝄌";

    private const string DaCapoGroup = "dacapo";
    private const string DalSegnoGroup = "dalsegno";
    private const string ToCodaGroup = "tocoda";
    private const string FineGroup = "fine";
    private const string SegnoGroup = "segno";
    private const string CodaGroup = "coda";
    private const string ToFineGroup = "alfine";
    private const string ToTheCodaGroup = "alcoda";
    private const string RepeatsGroup = "repeats";

    private const string CodaPattern = $@"(?:coda|{CodaSign})(?:\s*(?:coda|{CodaSign}))*";
    private const string SegnoPattern = $@"(?:segno|{SegnoSign})(?:\s*(?:segno|{SegnoSign}))*";

    /// <summary>
    /// Reads the text of a mark, its signs written as <see cref="SegnoSign"/> and <see cref="CodaSign"/>. Null unless all of
    /// it is a jump mark: a longer sentence can say something else, and a wrong order is worse than none.
    /// </summary>
    public static ScoreJumpInstruction? Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Match match = JumpText().Match(text);
        if (!match.Success)
        {
            return null;
        }

        ScoreJumpKind kind = match.Groups[DaCapoGroup].Success ? ScoreJumpKind.DaCapo
            : match.Groups[DalSegnoGroup].Success ? ScoreJumpKind.DalSegno
            : match.Groups[ToCodaGroup].Success ? ScoreJumpKind.ToCoda
            : match.Groups[FineGroup].Success ? ScoreJumpKind.Fine
            : match.Groups[SegnoGroup].Success ? ScoreJumpKind.Segno
            : ScoreJumpKind.Coda;
        ScoreJumpKind? destination = match.Groups[ToFineGroup].Success ? ScoreJumpKind.Fine
            : match.Groups[ToTheCodaGroup].Success ? ScoreJumpKind.ToCoda
            : null;
        return new ScoreJumpInstruction(kind, destination, match.Groups[RepeatsGroup].Success);
    }

    [GeneratedRegex(
        $@"^\s*(?:(?:(?<{DaCapoGroup}>d\.?\s*c\.?|da\s+capo)|(?<{DalSegnoGroup}>d\.?\s*s\.?(?:\s*{SegnoSign})?|dal\s+{SegnoPattern}))" +
        $@"(?:\s*al\s+(?:(?<{ToFineGroup}>fine)|(?<{ToTheCodaGroup}>{CodaPattern})))?" +
        $@"(?:[\s,(]+(?:(?<{RepeatsGroup}>con|with)|senza|without|no)\s+r[ei]p\p{{L}}*\.?\)?)?" +
        $@"|(?<{ToCodaGroup}>to\s+(?:the\s+)?{CodaPattern})|(?<{FineGroup}>fine)|(?<{SegnoGroup}>{SegnoPattern})|(?<{CodaGroup}>{CodaPattern}))\.?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture)]
    private static partial Regex JumpText();
}
