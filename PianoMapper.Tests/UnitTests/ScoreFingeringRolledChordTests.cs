using PianoMapper.Music;
using static PianoMapper.Tests.UnitTests.FingeringTestScores;

namespace PianoMapper.Tests.UnitTests;

public sealed class ScoreFingeringRolledChordTests
{
    [Fact]
    public void Generate_UnpedalledWideChord_ReportsReachInsteadOfCrossedFingers()
    {
        var score = CreateScore(WideChord(0));

        var exception = Assert.Throws<ScoreFingeringGenerationException>(() => ScoreFingeringGenerator.Generate(score));

        Assert.Equal(new ScoreFingeringNoteAddress(0, 0), exception.Address);
        Assert.Contains("reach", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("cross", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Generate_WideChordAfterLonePedalSign_RollsItAndPreservesTheWrittenScore()
    {
        var score = CreateScore(4, 120,
            [CreateNote(NoteLetter.C, 3, Staff.Bass, 0)], WideChord(1));
        score = score with
        {
            Measures = [score.Measures[0] with { Directions = [new ScoreDirection(ScoreDirectionKind.PedalStart, 0, Staff.Bass)] }, score.Measures[1]],
        };

        ScoreFingeringGenerationResult result = ScoreFingeringGenerator.GenerateAlternatives(score,
            new ScoreFingeringGenerationOptions(maximumAlternatives: 3));

        Assert.InRange(result.Alternatives.Count, 1, 3);
        Assert.All(result.Alternatives, alternative =>
        {
            Assert.All(FingeringNumbers(alternative.Score), finger => Assert.InRange(finger, 1, 5));
            Assert.Equal(new ScoreFingeringRoll(Staff.Bass, new ScoreFingeringNoteAddress(1, 0)), Assert.Single(alternative.RolledChords));
            for (int measure = 0; measure < score.Measures.Count; measure++)
            {
                Assert.Equal(score.Measures[measure].Directions, alternative.Score.Measures[measure].Directions);
                Assert.Equal(score.Measures[measure].Notes,
                    alternative.Score.Measures[measure].Notes.Select(note => note with { Fingering = null }));
            }
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Generate_SuggestedPedalRolls_WorkWithPlaybackPedalThroughoutOff(bool hasLonePedal)
    {
        var score = CreateScore(4, 120, [CreateNote(NoteLetter.C, 3, Staff.Bass, 0)], WideChord(1));
        if (hasLonePedal)
        {
            score = score with
            {
                Measures = [score.Measures[0] with { Directions = [new ScoreDirection(ScoreDirectionKind.PedalStart, 0, Staff.Bass)] }, score.Measures[1]],
            };
        }

        var result = ScoreFingeringGenerator.GenerateAlternatives(score,
            new ScoreFingeringGenerationOptions(pedalThroughout: false, suggestPedalForRolls: true));

        Assert.Equal(new ScoreFingeringRoll(Staff.Bass, new ScoreFingeringNoteAddress(1, 0)), Assert.Single(result.Alternatives[0].RolledChords));
        Assert.NotNull(result.Alternatives[0].RollAdvice);
        Assert.Equal(score.Measures[1].Notes, result.BestScore.Measures[1].Notes.Select(note => note with { Fingering = null }));
        Assert.Equal(score.Measures[0].Directions, result.BestScore.Measures[0].Directions);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Generate_WideChordWithPedalReleasedBeforeTheChordEnds_ReportsTheReachLimit(bool suggestPedalForRolls)
    {
        var score = CreateScore(WideChord(0));
        score = score with
        {
            Measures = [score.Measures[0] with { Directions =
                [new ScoreDirection(ScoreDirectionKind.PedalStart, 0, Staff.Bass), new ScoreDirection(ScoreDirectionKind.PedalStop, 0.5, Staff.Bass)] }],
        };

        var exception = Assert.Throws<ScoreFingeringGenerationException>(() => ScoreFingeringGenerator.Generate(
            score, new ScoreFingeringGenerationOptions(suggestPedalForRolls: suggestPedalForRolls)));

        Assert.Contains("reach", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Generate_WideChordBeyondLonePedalSignWithPedalThroughoutOff_ReportsTheReachLimit()
    {
        var score = CreateScore(4, 120, [CreateNote(NoteLetter.C, 3, Staff.Bass, 0)], WideChord(1));
        score = score with
        {
            Measures = [score.Measures[0] with { Directions = [new ScoreDirection(ScoreDirectionKind.PedalStart, 0, Staff.Bass)] }, score.Measures[1]],
        };

        var exception = Assert.Throws<ScoreFingeringGenerationException>(() => ScoreFingeringGenerator.Generate(
            score, new ScoreFingeringGenerationOptions(pedalThroughout: false)));

        Assert.Contains("reach", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(Staff.Bass, 3, 5, 1)]
    [InlineData(Staff.Treble, 4, 1, 5)]
    public void Generate_WideRolledInterval_PrefersTheOuterFingers(Staff hand, int octave, int lowerFinger, int upperFinger)
    {
        var score = CreateScore(
        [
            CreateNote(NoteLetter.C, octave, hand, 0),
            CreateNote(NoteLetter.C, octave, hand, 1),
            CreateNote(NoteLetter.G, octave + 1, hand, 1),
            CreateNote(NoteLetter.C, octave, hand, 2),
        ]);
        score = score with { Measures = [score.Measures[0] with { Directions = [new ScoreDirection(ScoreDirectionKind.PedalStart, 0, hand)] }] };

        var result = ScoreFingeringGenerator.GenerateAlternatives(score);

        Assert.Single(result.Alternatives[0].RolledChords);
        Assert.Equal(lowerFinger, result.BestScore.Measures[0].Notes[1].Fingering!.Number);
        Assert.Equal(upperFinger, result.BestScore.Measures[0].Notes[2].Fingering!.Number);
    }

    [Fact]
    public void Generate_PedalledRollWithAnEarlierHeldKey_StillRespectsThatKeysReach()
    {
        var score = CreateScore(
        [
            CreateNote(NoteLetter.C, 3, Staff.Bass, 0, noteValue: new NoteValue(1)),
            CreateNote(NoteLetter.G, 3, Staff.Bass, 1),
            CreateNote(NoteLetter.G, 4, Staff.Bass, 1),
        ]);
        score = score with { Measures = [score.Measures[0] with { Directions = [new ScoreDirection(ScoreDirectionKind.PedalStart, 0, Staff.Bass)] }] };

        var exception = Assert.Throws<ScoreFingeringGenerationException>(() => ScoreFingeringGenerator.Generate(score));

        Assert.Contains("reach", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Generate_PedalledChordWithinReach_UsesAnOrdinaryFingering()
    {
        var score = CreateScore(
        [
            CreateNote(NoteLetter.C, 3, Staff.Bass, 0),
            CreateNote(NoteLetter.E, 3, Staff.Bass, 0),
            CreateNote(NoteLetter.G, 3, Staff.Bass, 0),
        ]);
        score = score with { Measures = [score.Measures[0] with { Directions = [new ScoreDirection(ScoreDirectionKind.PedalStart, 0, Staff.Bass)] }] };

        var result = ScoreFingeringGenerator.GenerateAlternatives(score);

        Assert.Empty(result.Alternatives[0].RolledChords);
        Assert.Null(result.Alternatives[0].RollAdvice);
        Assert.Empty(FingeringConstraintValidator.Validate(result.BestScore, ScoreFingeringProfile.Default));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Generate_PedalledWideChordMarkedNonArpeggiate_ReportsReach(bool suggestPedalForRolls)
    {
        ScoreNote[] chord = WideChord(0);
        chord[0] = chord[0] with { Arpeggio = ScoreArpeggio.NonArpeggiate };
        var score = CreateScore(chord);
        score = score with { Measures = [score.Measures[0] with { Directions = [new ScoreDirection(ScoreDirectionKind.PedalStart, 0, Staff.Bass)] }] };

        var exception = Assert.Throws<ScoreFingeringGenerationException>(() => ScoreFingeringGenerator.Generate(
            score, new ScoreFingeringGenerationOptions(suggestPedalForRolls: suggestPedalForRolls)));

        Assert.Contains("reach", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Generate_PedalledWideChordWithLocks_RollsWithoutReplacingLockedFingers()
    {
        var score = CreateScore(WideChord(0));
        score = score with { Measures = [score.Measures[0] with { Directions = [new ScoreDirection(ScoreDirectionKind.PedalStart, 0, Staff.Bass)] }] };
        var options = new ScoreFingeringGenerationOptions(locks:
        [
            new ScoreFingeringLock(new ScoreFingeringNoteAddress(0, 0), 5),
            new ScoreFingeringLock(new ScoreFingeringNoteAddress(0, 3), 1),
        ]);

        var result = ScoreFingeringGenerator.GenerateAlternatives(score, options);

        Assert.Single(result.Alternatives[0].RolledChords);
        Assert.NotNull(result.Alternatives[0].RollAdvice);
        Assert.Equal(5, result.BestScore.Measures[0].Notes[0].Fingering!.Number);
        Assert.Equal(1, result.BestScore.Measures[0].Notes[3].Fingering!.Number);
    }

    private static ScoreNote[] WideChord(int measure) =>
    [
        CreateNote(NoteLetter.C, 3, Staff.Bass, 0, measureIndex: measure),
        CreateNote(NoteLetter.G, 3, Staff.Bass, 0, measureIndex: measure),
        CreateNote(NoteLetter.C, 4, Staff.Bass, 0, measureIndex: measure),
        CreateNote(NoteLetter.G, 4, Staff.Bass, 0, measureIndex: measure),
    ];
}
