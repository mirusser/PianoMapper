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

    internal static IReadOnlyList<ScoreDirectionMark> Find(Score score)
    {
        var marks = new List<ScoreDirectionMark>();
        var openHairpins = new Dictionary<(Staff Staff, int Number), ScoreDirectionMark>();
        int? openPedalIndex = null;
        for (int measureIndex = 0; measureIndex < score.Measures.Count; measureIndex++)
        {
            foreach (ScoreDirection direction in (score.Measures[measureIndex].Directions ?? []).OrderBy(item => item.BeatOffset))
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
                        AddText(marks, new(GrandStaffDirectionKind.Text, lane, at, "𝄋"));
                        break;
                    case ScoreDirectionKind.Coda:
                        AddText(marks, new(GrandStaffDirectionKind.Text, lane, at, "𝄌"));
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
                    case ScoreDirectionKind.PlaybackTempo:
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(score), direction.Kind, null);
                }
            }
        }

        return marks;
    }

    // "Allegro" and its metronome mark read as one line of text, and both staves' "f" at one moment is one dynamic.
    private static void AddText(List<ScoreDirectionMark> marks, ScoreDirectionMark mark)
    {
        int index = marks.FindIndex(item => item.Kind == mark.Kind && item.Lane == mark.Lane && item.Start == mark.Start);
        if (index < 0)
        {
            marks.Add(mark);
        }
        else if (!marks[index].Text.Split(' ').Contains(mark.Text))
        {
            marks[index] = marks[index] with { Text = $"{marks[index].Text} {mark.Text}" };
        }
    }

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
