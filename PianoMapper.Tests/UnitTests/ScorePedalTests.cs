using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScorePedalTests
{
    /// <summary>
    /// Marks as "measure:beat", with "+" for pedal down, "-" for pedal up and "^" for a change, against the beats the pedal
    /// is down for in measures of four beats. Recognized scores often lack a mark, so a mark without its partner only
    /// counts inside its own measure.
    /// </summary>
    [Theory]
    [InlineData("", "")]
    [InlineData("0:0+ 0:4-", "0-4")]
    [InlineData("0:1+ 2:2-", "1-10")]
    [InlineData("0:0+ 1:0^ 2:0^ 3:0-", "0-4 4-8 8-12")]
    // A new "Ped." where the old one ends: the release printed there comes first, in whatever order the file has them.
    [InlineData("0:0+ 0:2- 0:2+ 0:4-", "0-2 2-4")]
    [InlineData("0:0+ 0:2+ 0:2- 0:4-", "0-2 2-4")]
    // No release before the next "Ped.", or none at all.
    [InlineData("0:0+ 0:2+ 0:4-", "0-2 2-4")]
    [InlineData("0:1+ 2:0+ 2:4-", "1-4 8-12")]
    [InlineData("0:0+", "0-4")]
    [InlineData("0:0+ 1:0^", "0-4 4-8")]
    // A release whose "Ped." is missing, as in a range that starts under the pedal.
    [InlineData("0:3-", "0-3")]
    [InlineData("1:2^ 2:2-", "4-6 6-10")]
    // Stray ones after another release are not guessed at.
    [InlineData("0:0+ 0:2- 0:3-", "0-2")]
    public void GetSpans_Marks_AreTheBeatsThePedalIsDownFor(string marks, string expectedSpans)
    {
        IReadOnlyList<ScorePedalSpan> spans = ScorePedal.GetSpans(CreateScore(marks));

        Assert.Equal(expectedSpans, string.Join(' ', spans.Select(span => $"{span.StartBeat}-{span.EndBeat}")));
    }

    /// <summary>Four measures of four beats without notes.</summary>
    private static Score CreateScore(string marks)
    {
        ILookup<int, ScoreDirection> directions = marks
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(mark => (Measure: int.Parse(mark[..1]), Direction: new ScoreDirection(
                mark[^1] switch
                {
                    '+' => ScoreDirectionKind.PedalStart,
                    '-' => ScoreDirectionKind.PedalStop,
                    _ => ScoreDirectionKind.PedalChange,
                },
                int.Parse(mark[2..^1]),
                Staff.Bass)))
            .ToLookup(item => item.Measure, item => item.Direction);
        return new Score("pedal", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0,
            [.. Enumerable.Range(0, 4).Select(measure => new ScoreMeasure([], [], Directions: [.. directions[measure]]))]);
    }
}
