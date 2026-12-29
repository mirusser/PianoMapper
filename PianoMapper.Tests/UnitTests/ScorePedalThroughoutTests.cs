using System.Globalization;
using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

/// <summary>
/// Left hands as "beat:notes" with "|" between the measures, "h" or "e" after the beat for a half or eighth note instead of a
/// quarter, and "~" for notes tied on. The expected presses are the beats of each measure, again with "|" between them.
/// </summary>
public sealed class ScorePedalThroughoutTests
{
    private static readonly TimeSignature commonTime = new(4, new NoteValue(4));

    /// <summary>
    /// The left hands of "I Hope You Die", which prints one "Ped." for the whole piece: C to A minor and E to D, the second
    /// chord on the last beat, as block chords without their thirds, as broken chords and as octaves.
    /// </summary>
    [Theory]
    [InlineData("0:C3+E3+G3 3:A2+E3+A3 | 0:E2+B2+E3+B3 3:D2+A2+D3", "0 3 | 0 3")]
    [InlineData("0:C3+G3+C4 1:C3+G3+C4 2:C3+G3+C4 3:A2+E3+A3", "0 3")]
    [InlineData("0:C2+C3 0.5:E3 1:G3 1.5:E3 2:C3 2.5:E3 3:A2 3.5:E3 | 0:E2 0.5:B2 1:E3 1.5:B2 2:E2 2.5:B2 3:D2 3.5:A2", "0 3 | 0 3")]
    [InlineData("0:E2+E3 1:E2+E3 2:E2+E3 3:D2+D3 | 0:C3+E3+G3 1:C3+E3+G3 2:C3+E3+G3 3:C3+E3+G3", "0 3 | 0")]
    public void GetPresses_IHopeYouDie_PressesAtEveryMeasureAndChord(string leftHand, string expectedPresses) =>
        AssertPresses(expectedPresses, CreateScore(leftHand));

    [Theory]
    // Broken chords in any order, also when they start on another note than the root.
    [InlineData("0:C3 1:E3 2:G3 3:C4", "0")]
    [InlineData("0e:C3 0.5e:G3 1e:E3 1.5e:G3 2e:C3 2.5e:G3 3e:E3 3.5e:G3", "0")]
    [InlineData("0e:E3 0.5e:C4 1e:G3 1.5e:C4 2e:E3 2.5e:C4", "0")]
    [InlineData("0e:C3 0.5e:G3 1e:E3 1.5e:G3 2e:B2 2.5e:G3 3e:D3 3.5e:G3", "0 2")]
    // A repeated bass, and one that alternates with its fifth.
    [InlineData("0:C3 1:C3 2:C3 3:C3", "0")]
    [InlineData("0:C3 1:G2 2:C3 3:G2", "0")]
    // A bass note followed by its chord keeps sounding, also when the two make a seventh chord or a chord over its fifth.
    [InlineData("0:C2 1:E3+G3 2:E3+G3 | 0:G2 1:B2+D3+F3 2:B2+D3+F3", "0 | 0")]
    [InlineData("0:A2 1:E3 2:G3 3:C4 | 0:D2 1:G2+B2", "0 | 0")]
    // The next chord, which with the last one could also be read as one seventh chord.
    [InlineData("0:A2+C3+E3 2:C3+E3+G3", "0 2")]
    [InlineData("0:F2+A2+C3 1:G2+B2+D3 2:C3+E3+G3", "0 1 2")]
    // A bass note that starts the next chord, before the rest of it comes and also where it only moved to the fifth at first.
    [InlineData("0:C3+E3+G3 1:F2 2:A2+C3", "0 1")]
    [InlineData("0:C3 1:G2 2:G3+B3", "0 2")]
    // A bass by itself that moves by step, up a fourth or down a fifth: the root of the next chord.
    [InlineData("0h:F2 2h:G2", "0 2")]
    [InlineData("0h:C3 2h:F3 | 0h:G2 2h:C2", "0 2 | 0 2")]
    public void GetPresses_LeftHand_PressesWhereItsNotesStopMakingOneChord(string leftHand, string expectedPresses) =>
        AssertPresses(expectedPresses, CreateScore(leftHand));

    /// <summary>
    /// A line of single notes has no chords to go by. Pressing at each note would make it dry, so a short one after a press is let
    /// through, and the next one clears it.
    /// </summary>
    [Theory]
    [InlineData("0:C3 1:D3 2:E3 3:F3 | 0:G3", "0 2 | 0")]
    [InlineData("0:C3 1:B2 2:A2 3:G2 | 0:F2", "0 2 | 0")]
    [InlineData("0:C3 1:D3 2:C3 3:D3", "0 2")]
    [InlineData("0:B2 1:D3 2:A2 3:D3", "0 2")]
    // The next notes can also show that it belonged to the chord.
    [InlineData("0:G2 1:C3 2:E3 3:G3", "0")]
    // Notes between the beats press nothing by themselves, however many there are.
    [InlineData("0e:C3 0.5e:D3 1e:E3 1.5e:F3 2e:G3 2.5e:A3 3e:B3 3.5e:C4", "0 1 2 3")]
    // A longer note is a bass of its own.
    [InlineData("0h:C3 2h:D3 | 0:E3", "0 2 | 0")]
    public void GetPresses_SingleNotes_DoNotPressAtEveryNote(string leftHand, string expectedPresses) =>
        AssertPresses(expectedPresses, CreateScore(leftHand));

    [Theory]
    [InlineData("1:C3+E3+G3 3:C3+E3+G3 | 2:C3+E3+G3", "0 | 0")]
    // The new chord comes in after its beat, and is held into the next measure.
    [InlineData("0:C3+E3+G3 3.5e:F2+A2+C3~ | 0h:F2+A2+C3 2:G2+B2+D3", "0 3.5 | 0 2")]
    [InlineData(" | 0:C3+E3+G3 | ", "0 | 0 | 0")]
    public void GetPresses_RestsAndHeldChords_PressOnlyWithTheNotes(string leftHand, string expectedPresses) =>
        AssertPresses(expectedPresses, CreateScore(leftHand));

    [Theory]
    // Two beats of three eighth notes. The passing notes inside them press nothing.
    [InlineData(6, 8, "0e:C3 1e:E3 2e:G3 3e:F2 4e:A2 5e:C3", "0 3")]
    [InlineData(6, 8, "0e:C3 1e:D3 2e:E3 3e:C3 4e:E3 5e:G3", "0 3")]
    // Quarter notes also in cut time.
    [InlineData(2, 2, "0:C3+E3+G3 0.5:F2+A2+C3 1:G2+B2+D3 1.5:C3+E3+G3", "0 0.5 1 1.5")]
    public void GetPresses_OtherMeters_ReadsTheLeftHandByItsBeats(int beats, int beatNote, string leftHand, string expectedPresses) =>
        AssertPresses(expectedPresses, CreateScore(leftHand, new TimeSignature(beats, new NoteValue(beatNote))));

    /// <summary>The right hand's melody has too many notes outside the chord to tell the harmony by.</summary>
    [Fact]
    public void GetPresses_RightHandChords_AreLeftOut()
    {
        Score score = CreateScore("0h:C3 2h:C3");
        score = score with
        {
            Measures = [score.Measures[0] with { Notes = [.. score.Measures[0].Notes, Note("D5", 0, 1, 4), Note("B4", 0, 2, 4)] }],
        };

        AssertPresses("0", score);
    }

    [Theory]
    [InlineData(0, 2, "2 | 0 3 | 0 3")]
    [InlineData(1, 0, " | 0 3 | 0 3")]
    [InlineData(1, 3, " | 3 | 0 3")]
    public void GetPresses_SignLaterInThePiece_StartsThere(int measure, double beat, string expectedPresses)
    {
        const string twoChords = "0:C3+E3+G3 3:A2+E3+A3";
        Score score = CreateScore(string.Join('|', twoChords, twoChords, twoChords), signs: []);

        AssertPresses(expectedPresses, WithSign(score, measure, new(ScoreDirectionKind.PedalStart, beat, Staff.Bass)));
    }

    /// <summary>Any second sign says where the pedal is meant to come up or go down, so the score is played as it is written.</summary>
    [Theory]
    [InlineData]
    [InlineData(ScoreDirectionKind.PedalStop)]
    [InlineData(ScoreDirectionKind.PedalChange)]
    [InlineData(ScoreDirectionKind.PedalStart, ScoreDirectionKind.PedalStop)]
    [InlineData(ScoreDirectionKind.PedalStart, ScoreDirectionKind.PedalStart)]
    [InlineData(ScoreDirectionKind.PedalStart, ScoreDirectionKind.PedalChange)]
    public void GetPresses_NotJustOnePedalSign_ReturnsNull(params ScoreDirectionKind[] signs)
    {
        Score score = CreateScore("0:C3 | 0:C3", signs: []);
        for (int index = 0; index < signs.Length; index++)
        {
            score = WithSign(score, index, new(signs[index], 0, Staff.Bass));
        }

        Assert.Null(ScorePedalThroughout.GetPresses(score));
    }

    /// <summary>Other marks, such as a dynamic, say nothing about the pedal.</summary>
    [Fact]
    public void GetPresses_OtherMarks_StillCountAsOnePedalSign() =>
        AssertPresses("0 | 0", WithSign(CreateScore("0:C3 | 0:C3"), 1, new(ScoreDirectionKind.Dynamics, 0, Staff.Treble, "p")));

    private static void AssertPresses(string expectedPresses, Score score) =>
        Assert.Equal(
            expectedPresses,
            string.Join(" | ", ScorePedalThroughout.GetPresses(score)!.Select(presses =>
                string.Join(' ', presses.Select(beat => beat.ToString(CultureInfo.InvariantCulture))))));

    private static Score CreateScore(string leftHand, TimeSignature? meter = null, ScoreDirection[]? signs = null) =>
        new("throughout", meter ?? commonTime, new Tempo(120), 0,
        [
            .. leftHand.Split('|').Select((measure, index) => new ScoreMeasure(
                [.. measure.Split(' ', StringSplitOptions.RemoveEmptyEntries).SelectMany(chord => ParseChord(chord, index))],
                [],
                Directions: index > 0 ? null : signs ?? [new ScoreDirection(ScoreDirectionKind.PedalStart, 0, Staff.Bass)])),
        ]);

    private static IEnumerable<ScoreNote> ParseChord(string chord, int measure)
    {
        string[] parts = chord.Split(':');
        int denominator = parts[0][^1] switch { 'h' => 2, 'e' => 8, _ => 4 };
        double beat = double.Parse(parts[0].TrimEnd('h', 'e'), CultureInfo.InvariantCulture);
        return parts[1].TrimEnd('~').Split('+').Select((pitch, index) => Note(pitch, measure, beat, denominator, Staff.Bass) with
        {
            IsChordContinuation = index > 0,
            TiesToNext = chord.EndsWith('~'),
        });
    }

    private static ScoreNote Note(string pitch, int measure, double beat, int denominator, Staff staff = Staff.Treble) =>
        new(new Pitch(Enum.Parse<NoteLetter>(pitch[..1]), 0, pitch[1] - '0'), new NoteValue(denominator), measure, beat, staff);

    private static Score WithSign(Score score, int measure, ScoreDirection sign) => score with
    {
        Measures = [.. score.Measures.Select((item, index) =>
            index == measure ? item with { Directions = [.. item.Directions ?? [], sign] } : item)],
    };
}
