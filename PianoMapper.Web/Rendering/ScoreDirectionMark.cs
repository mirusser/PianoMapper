using PianoMapper.Music;

namespace PianoMapper.Web.Rendering;

/// <summary>
/// A marking as it is printed: directions that stand together are one mark, and the two ends of a hairpin or a pedal
/// are joined over the whole score, so that a page between them still shows it.
/// </summary>
/// <param name="End">Where a hairpin closes, or a pedal is released, when that is known.</param>
internal sealed record ScoreDirectionMark(
    GrandStaffDirectionKind Kind,
    ScoreDirectionLane Lane,
    (int MeasureIndex, double Beat) Start,
    string Text = "",
    (int MeasureIndex, double Beat)? End = null,
    bool IsDiminuendo = false)
{
    private const string PedalDown = "𝆮";
    private const string PedalUp = "𝆯";

    internal static string HeldPedal => $"({PedalDown})";

    /// <summary>Whether its words are a jump, which is taken at the end of the measure, or a Fine.</summary>
    internal bool EndsMeasure =>
        JumpKind is ScoreJumpKind.DaCapo or ScoreJumpKind.DalSegno or ScoreJumpKind.ToCoda or ScoreJumpKind.Fine;

    /// <summary>Whether it is a segno or a coda, where a jump goes on.</summary>
    internal bool IsJumpTarget => JumpKind is ScoreJumpKind.Segno or ScoreJumpKind.Coda;

    private ScoreJumpKind? JumpKind => ScoreJumpInstruction.Read(Text)?.Kind;

    internal static IReadOnlyList<ScoreDirectionMark> Find(Score score)
    {
        var marks = new List<ScoreDirectionMark>();
        var openHairpins = new Dictionary<(Staff Staff, int Number), ScoreDirectionMark>();
        int? openPedalIndex = null;
        for (int measureIndex = 0; measureIndex < score.Measures.Count; measureIndex++)
        {
            ScoreMeasure measure = score.Measures[measureIndex];
            if (ReadBarlineSign(measure.LeftBarline, (measureIndex, 0)) is { } openingSign)
            {
                AddText(marks, openingSign);
            }

            foreach (ScoreDirection direction in (measure.Directions ?? []).OrderBy(item => item.BeatOffset))
            {
                (int, double) at = (measureIndex, direction.BeatOffset);
                ScoreDirectionLane lane = GetLane(direction);
                switch (direction.Kind)
                {
                    case ScoreDirectionKind.Dynamics:
                        AddText(marks, new(GrandStaffDirectionKind.Dynamics, lane, at, direction.Text));
                        break;
                    case ScoreDirectionKind.Words when lane != ScoreDirectionLane.AboveStaves:
                        AddText(marks, new(GrandStaffDirectionKind.Expression, lane, at, direction.Text));
                        break;
                    case ScoreDirectionKind.Words or ScoreDirectionKind.Metronome or ScoreDirectionKind.ChordSymbol:
                        AddText(marks, new(GrandStaffDirectionKind.Text, lane, at, direction.Text));
                        break;
                    case ScoreDirectionKind.Segno:
                        AddText(marks, new(GrandStaffDirectionKind.Text, lane, at, ScoreJumpInstruction.SegnoSign));
                        break;
                    case ScoreDirectionKind.Coda:
                        AddText(marks, new(GrandStaffDirectionKind.Text, lane, at, ScoreJumpInstruction.CodaSign));
                        break;
                    case ScoreDirectionKind.Rehearsal:
                        AddText(marks, new(GrandStaffDirectionKind.BoxedText, lane, at, direction.Text));
                        break;
                    case ScoreDirectionKind.CrescendoStart or ScoreDirectionKind.DiminuendoStart:
                        // One that was still open never got its stop; where it closed is not known, so it is not drawn.
                        openHairpins[(direction.Staff, direction.Number)] = new(
                            GrandStaffDirectionKind.Hairpin,
                            lane,
                            at,
                            IsDiminuendo: direction.Kind == ScoreDirectionKind.DiminuendoStart);
                        break;
                    case ScoreDirectionKind.WedgeStop:
                        if (openHairpins.Remove((direction.Staff, direction.Number), out ScoreDirectionMark? hairpin))
                        {
                            marks.Add(hairpin with { End = at });
                        }

                        break;
                    case ScoreDirectionKind.PedalStart or ScoreDirectionKind.PedalStop or ScoreDirectionKind.PedalChange:
                        if (openPedalIndex is { } openIndex && direction.Kind != ScoreDirectionKind.PedalStart)
                        {
                            marks[openIndex] = marks[openIndex] with { End = at };
                        }

                        openPedalIndex = direction.Kind == ScoreDirectionKind.PedalStop ? null : marks.Count;
                        marks.Add(new(GrandStaffDirectionKind.Pedal, lane, at, direction.Kind switch
                        {
                            ScoreDirectionKind.PedalStart => PedalDown,
                            ScoreDirectionKind.PedalStop => PedalUp,
                            _ => PedalUp + PedalDown,
                        }));
                        break;
                    case ScoreDirectionKind.PlaybackTempo or ScoreDirectionKind.PlaybackDaCapo or
                        ScoreDirectionKind.PlaybackDalSegno or ScoreDirectionKind.PlaybackToCoda or
                        ScoreDirectionKind.PlaybackFine or ScoreDirectionKind.PlaybackSegno or ScoreDirectionKind.PlaybackCoda:
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(score), direction.Kind, null);
                }
            }

            (int, double) end = (measureIndex, measure.LengthInBeats ?? score.TimeSignature.Numerator);
            if (ReadBarlineSign(measure.RightBarline, end) is { } closingSign)
            {
                AddClosingSign(marks, closingSign);
            }
        }

        return marks;
    }

    private static ScoreDirectionMark? ReadBarlineSign(ScoreBarline? barline, (int, double) at) => barline?.Mark is { } sign
        ? new(
            GrandStaffDirectionKind.Text,
            ScoreDirectionLane.AboveStaves,
            at,
            sign == ScoreBarlineMark.Segno ? ScoreJumpInstruction.SegnoSign : ScoreJumpInstruction.CodaSign)
        : null;

    // As in ScoreJumps, a sign on the right barline is what the next measure starts with, except that "To Coda" takes a coda.
    private static void AddClosingSign(List<ScoreDirectionMark> marks, ScoreDirectionMark sign)
    {
        int toCodaIndex = marks.FindIndex(mark =>
            sign.JumpKind == ScoreJumpKind.Coda && mark.JumpKind == ScoreJumpKind.ToCoda &&
            mark.Lane == sign.Lane && mark.Start.MeasureIndex == sign.Start.MeasureIndex);
        if (toCodaIndex < 0)
        {
            marks.Add(sign);
        }
        else
        {
            marks[toCodaIndex] = marks[toCodaIndex].Append(sign.Text);
        }
    }

    // "Allegro" and its metronome mark read as one line of text, and both staves' "f" at one moment is one dynamic. A jump
    // belongs to the end of the measure, so only its own parts join it: "D.C. al" and "Fine", or "To Coda" and its sign.
    private static void AddText(List<ScoreDirectionMark> marks, ScoreDirectionMark mark)
    {
        int index = marks.FindIndex(item =>
            item.Kind == mark.Kind && item.Lane == mark.Lane && item.Start == mark.Start &&
            (item.Append(mark.Text).EndsMeasure || !(item.EndsMeasure || mark.EndsMeasure)));
        if (index < 0)
        {
            marks.Add(mark);
        }
        else
        {
            marks[index] = marks[index].Append(mark.Text);
        }
    }

    private ScoreDirectionMark Append(string text) =>
        Text.Split(' ').Contains(text) ? this : this with { Text = $"{Text} {text}" };

    private static ScoreDirectionLane GetLane(ScoreDirection direction) => direction switch
    {
        { Kind: ScoreDirectionKind.PedalStart or ScoreDirectionKind.PedalStop or ScoreDirectionKind.PedalChange } =>
            ScoreDirectionLane.Pedal,
        { Kind: ScoreDirectionKind.ChordSymbol } => ScoreDirectionLane.ChordSymbols,
        { Staff: Staff.Bass, IsBelow: true } => ScoreDirectionLane.BelowStaves,
        { Staff: Staff.Bass } or { IsBelow: true } => ScoreDirectionLane.BetweenStaves,
        _ => ScoreDirectionLane.AboveStaves,
    };
}
