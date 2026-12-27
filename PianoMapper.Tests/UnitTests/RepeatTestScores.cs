using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

/// <summary>Scores with repeat signs and endings, shared by the tests of everything that follows them.</summary>
internal static class RepeatTestScores
{
    internal const int BeatsPerMeasure = 4;

    /// <summary>
    /// A score written as signs: "m" is a measure, "|:" and ":|" are its repeat signs (":|x3" plays three times), "[1,2" starts
    /// an ending with those numbers and "]" ends it. "$" and "@" put a segno and a coda sign over the start of the next measure,
    /// and "{D.C. al Fine}" prints those words at the end of the last one ("{𝄌}" and "{𝄋}" a sign).
    /// Every measure has four quarter notes on its own pitch.
    /// </summary>
    internal static Score Parse(string notation)
    {
        var measures = new List<ScoreMeasure>();
        var left = new ScoreBarline();
        string openNumbers = string.Empty;
        ScoreDirection? openSign = null;

        void EditLastRight(Func<ScoreBarline, ScoreBarline> edit) =>
            measures[^1] = measures[^1] with { RightBarline = edit(measures[^1].RightBarline ?? new ScoreBarline()) };

        for (int index = 0; index < notation.Length;)
        {
            string rest = notation[index..];
            switch (rest[0])
            {
                case ' ':
                    index++;
                    break;
                case 'm':
                    measures.Add(CreateMeasure(measures.Count, left == new ScoreBarline() ? null : left) with
                    {
                        Directions = openSign is null ? null : [openSign],
                    });
                    left = new ScoreBarline();
                    openSign = null;
                    index++;
                    break;
                case '$' or '@':
                    openSign = new ScoreDirection(
                        rest[0] == '$' ? ScoreDirectionKind.Segno : ScoreDirectionKind.Coda, 0, Staff.Treble);
                    index++;
                    break;
                case '{':
                    string words = rest[1..rest.IndexOf('}')];
                    measures[^1] = measures[^1] with
                    {
                        Directions = [.. measures[^1].Directions ?? [], CreateEndMark(words)],
                    };
                    index += words.Length + 2;
                    break;
                case '|' when rest.StartsWith("|:", StringComparison.Ordinal):
                    left = left with { Repeat = ScoreRepeatDirection.Forward };
                    index += 2;
                    break;
                case ':' when rest.StartsWith(":|", StringComparison.Ordinal):
                    index += 2;
                    int times = 2;
                    if (index < notation.Length && notation[index] == 'x')
                    {
                        string digits = string.Concat(notation[(index + 1)..].TakeWhile(char.IsDigit));
                        times = int.Parse(digits);
                        index += 1 + digits.Length;
                    }

                    EditLastRight(right => right with { Repeat = ScoreRepeatDirection.Backward, RepeatTimes = times });
                    break;
                case '[':
                    string written = string.Concat(rest.Skip(1).TakeWhile(symbol => symbol != 'm'));
                    openNumbers = written.Trim();
                    left = left with { Ending = new ScoreEnding(openNumbers, ScoreEndingType.Start) };
                    index += 1 + written.Length;
                    break;
                case ']':
                    EditLastRight(right => right with { Ending = new ScoreEnding(openNumbers, ScoreEndingType.Stop) });
                    index++;
                    break;
                default:
                    throw new FormatException($"Unknown sign at {index} in '{notation}'.");
            }
        }

        return CreateScore(measures);
    }

    /// <summary>
    /// The structure of "I Hope You Die": 68 measures of four quarter notes, with its repeat signs and endings. The recognized
    /// file opens measure 41 with a "final" style.
    /// </summary>
    internal static Score CreateReference(string secondEndingNumbers = "2")
    {
        ScoreMeasure[] measures = Enumerable.Range(0, 68).Select(index => CreateMeasure(index, null)).ToArray();
        foreach (int measure in new[] { 11, 18, 37, 42, 54, 59 })
        {
            measures[measure - 1] = measures[measure - 1] with
            {
                LeftBarline = new ScoreBarline(Repeat: ScoreRepeatDirection.Forward),
            };
        }

        foreach (int measure in new[] { 14, 21, 40, 45, 57, 62 })
        {
            measures[measure - 1] = measures[measure - 1] with
            {
                RightBarline = new ScoreBarline(Repeat: ScoreRepeatDirection.Backward),
            };
        }

        foreach (int measure in new[] { 14, 40, 57 })
        {
            measures[measure - 1] = measures[measure - 1] with
            {
                LeftBarline = new ScoreBarline(Ending: new ScoreEnding("1", ScoreEndingType.Start)),
                RightBarline = measures[measure - 1].RightBarline! with { Ending = new ScoreEnding("1", ScoreEndingType.Stop) },
            };
            measures[measure] = measures[measure] with
            {
                LeftBarline = new ScoreBarline(Ending: new ScoreEnding(secondEndingNumbers, ScoreEndingType.Start)),
                RightBarline = new ScoreBarline(Ending: new ScoreEnding(secondEndingNumbers, ScoreEndingType.Discontinue)),
            };
        }

        measures[40] = measures[40] with
        {
            LeftBarline = measures[40].LeftBarline! with { Style = ScoreBarlineStyle.Final },
        };
        return CreateScore(measures);
    }

    internal static Score CreateScore(IReadOnlyList<ScoreMeasure> measures) =>
        new("repeats", new TimeSignature(BeatsPerMeasure, new NoteValue(4)), new Tempo(120), 0, measures);

    private static ScoreDirection CreateEndMark(string words) => words switch
    {
        "𝄋" => new ScoreDirection(ScoreDirectionKind.Segno, BeatsPerMeasure, Staff.Treble),
        "𝄌" => new ScoreDirection(ScoreDirectionKind.Coda, BeatsPerMeasure, Staff.Treble),
        _ => new ScoreDirection(ScoreDirectionKind.Words, BeatsPerMeasure, Staff.Treble, words),
    };

    private static ScoreMeasure CreateMeasure(int index, ScoreBarline? left) =>
        new(
            Enumerable.Range(0, BeatsPerMeasure)
                .Select(beat => new ScoreNote(GetPitch(index), new NoteValue(4), index, beat, Staff.Treble))
                .ToArray(),
            [new ScoreRest(new NoteValue(1), index, 0, Staff.Bass, IsMeasureRest: true)],
            LeftBarline: left);

    /// <summary>The one pitch of a measure of these scores.</summary>
    internal static Pitch GetPitch(int measureIndex) => new((NoteLetter)(measureIndex % 7), measureIndex / 70, (measureIndex / 7) % 10);
}
