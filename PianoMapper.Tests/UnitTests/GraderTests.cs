using PianoMapper.Music;
using PianoMapper.Practice;

namespace PianoMapper.Tests.UnitTests;

public sealed class GraderTests
{
    private static readonly Pitch C4 = new(NoteLetter.C, 0, 4);
    private static readonly Tempo Tempo = new(60);
    private static readonly TimeSpan Anchor = TimeSpan.FromSeconds(10);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Grade_EmptyPerformanceAtTimeLimit_ReportsMissed(bool atMaximum)
    {
        TimeSpan anchor = atMaximum ? TimeSpan.MaxValue : TimeSpan.MinValue;
        ScoreEvent[] expected = [new ScoreEvent(C4, 0, 1, Staff.Treble, [])];

        GradingResult result = Grader.Grade(expected, Tempo, [], anchor, anchor);

        Assert.Equal(Verdict.Missed, Assert.Single(result.Events).Verdict);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Grade_EquidistantUnsortedPerformances_PrefersFirstInput(bool ignorePitch)
    {
        ScoreEvent[] expected = [new ScoreEvent(C4, 0, 1, Staff.Treble, [])];
        PerformedNote later = PerformedNote.Completed(C4, Anchor + TimeSpan.FromMilliseconds(100), Anchor + TimeSpan.FromMilliseconds(1100));
        PerformedNote earlier = PerformedNote.Completed(C4, Anchor - TimeSpan.FromMilliseconds(100), Anchor + TimeSpan.FromMilliseconds(900));
        GradingResult result = Grader.Grade(expected, Tempo, [later, earlier], Anchor, Anchor + TimeSpan.FromSeconds(2),
            new GradingOptions { IgnorePitch = ignorePitch });

        Assert.Same(later, result.Events[0].Performed);
        Assert.Equal(Verdict.Late, result.Events[0].Verdict);
        Assert.Equal(Verdict.Extra, result.Events[1].Verdict);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Grade_UnsortedPerformances_MatchesNearestEligibleNotesInInputOrder(bool ignorePitch)
    {
        var random = new Random(4351);
        Pitch[] pitches = [C4, new Pitch(NoteLetter.D, 0, 4), new Pitch(NoteLetter.E, 0, 4)];
        int[] offsets = [-201, -200, -100, 0, 100, 200, 201];
        TimeSpan tolerance = TimeSpan.FromMilliseconds(200);

        for (int sample = 0; sample < 50; sample++)
        {
            ScoreEvent[] expected = Enumerable.Range(0, 12)
                .Select(_ => new ScoreEvent(pitches[random.Next(pitches.Length)], random.Next(6), 1, Staff.Treble, []))
                .ToArray();
            PerformedNote[] performed = Enumerable.Range(0, 24)
                .Select(_ =>
                {
                    TimeSpan start = Anchor + TimeSpan.FromSeconds(random.Next(6)) +
                        TimeSpan.FromMilliseconds(offsets[random.Next(offsets.Length)]);
                    return PerformedNote.Completed(pitches[random.Next(pitches.Length)], start, start + TimeSpan.FromSeconds(1));
                })
                .ToArray();
            var used = new bool[performed.Length];
            var expectedMatches = new PerformedNote?[expected.Length];

            void Match(bool requirePitch)
            {
                for (int index = 0; index < expected.Length; index++)
                {
                    if (expectedMatches[index] is not null)
                    {
                        continue;
                    }

                    TimeSpan onset = Anchor + TimeSpan.FromSeconds(expected[index].OnsetBeats);
                    int nearest = Enumerable.Range(0, performed.Length)
                        .Where(candidate => !used[candidate] &&
                            (!requirePitch || performed[candidate].Pitch.MidiNumber == expected[index].Pitch.MidiNumber) &&
                            (performed[candidate].StartTime - onset).Duration() <= tolerance)
                        .OrderBy(candidate => (performed[candidate].StartTime - onset).Duration())
                        .FirstOrDefault(-1);
                    if (nearest >= 0)
                    {
                        used[nearest] = true;
                        expectedMatches[index] = performed[nearest];
                    }
                    else if (requirePitch)
                    {
                        // A unison: the key of an earlier note of the same pitch and onset answers this one too.
                        expectedMatches[index] = Enumerable.Range(0, index)
                            .Where(earlier => expectedMatches[earlier] is not null &&
                                expected[earlier].Pitch.MidiNumber == expected[index].Pitch.MidiNumber &&
                                expected[earlier].OnsetBeats == expected[index].OnsetBeats)
                            .Select(earlier => expectedMatches[earlier])
                            .FirstOrDefault();
                    }
                }
            }

            Match(requirePitch: !ignorePitch);
            if (!ignorePitch)
            {
                Match(requirePitch: false);
            }

            GradingResult result = Grader.Grade(expected, Tempo, performed, Anchor, Anchor + TimeSpan.FromSeconds(10),
                new GradingOptions { IgnorePitch = ignorePitch, OnsetTolerance = tolerance });
            for (int index = 0; index < expected.Length; index++)
            {
                Assert.Same(expectedMatches[index], result.Events[index].Performed);
            }

            Assert.Equal(performed.Where((_, index) => !used[index]),
                result.Events.Skip(expected.Length).Select(graded => graded.Performed));
        }
    }

    [Fact]
    public void Grade_ExactPitchOnsetAndDuration_ReturnsCorrect()
    {
        ScoreEvent[] expected = [new ScoreEvent(C4, 0, 1, Staff.Treble, [])];
        PerformedNote[] performed =
        [
            new PerformedNote
            {
                Pitch = C4,
                StartTime = Anchor,
                ReleaseTime = Anchor + TimeSpan.FromSeconds(1),
            },
        ];

        var result = Grader.Grade(expected, Tempo, performed, Anchor, Anchor + TimeSpan.FromSeconds(1));

        var gradedEvent = Assert.Single(result.Events);
        Assert.Equal(Verdict.Correct, gradedEvent.Verdict);
        Assert.Equal(100, result.Summary.AccuracyPercent);
    }

    [Theory]
    [InlineData(-100, 0, 1.0, (int)Verdict.Early)]
    [InlineData(100, 0, 1.0, (int)Verdict.Late)]
    [InlineData(-250, 0, 1.0, (int)Verdict.Missed)]
    [InlineData(250, 0, 1.0, (int)Verdict.Missed)]
    [InlineData(0, 1, 1.0, (int)Verdict.WrongPitch)]
    [InlineData(0, 0, 0.4, (int)Verdict.TooShort)]
    [InlineData(0, 0, 1.6, (int)Verdict.TooLong)]
    public void Grade_SinglePerformance_ReturnsExpectedVerdict(
        int onsetOffsetMilliseconds,
        int pitchOffset,
        double durationRatio,
        int expectedVerdictValue)
    {
        ScoreEvent[] expected = [new ScoreEvent(C4, 0, 1, Staff.Treble, [])];
        TimeSpan start = Anchor + TimeSpan.FromMilliseconds(onsetOffsetMilliseconds);
        var performedPitch = new Pitch(NoteLetter.C, pitchOffset, 4);
        PerformedNote[] performed =
        [
            new PerformedNote
            {
                Pitch = performedPitch,
                StartTime = start,
                ReleaseTime = start + TimeSpan.FromSeconds(durationRatio),
            },
        ];

        var result = Grader.Grade(expected, Tempo, performed, Anchor, Anchor + TimeSpan.FromSeconds(2));

        Assert.Equal((Verdict)expectedVerdictValue, result.Events[0].Verdict);
    }

    [Fact]
    public void Grade_IgnorePitch_AcceptsAnyKeyWithinTheOnsetWindowAndNeverEmitsWrongPitch()
    {
        ScoreEvent[] expected =
        [
            new ScoreEvent(C4, 0, 1, Staff.Treble, []),
            new ScoreEvent(C4, 1, 1, Staff.Treble, []),
        ];
        PerformedNote[] performed =
        [
            new PerformedNote
            {
                Pitch = new Pitch(NoteLetter.G, 0, 2),
                StartTime = Anchor,
                ReleaseTime = Anchor + TimeSpan.FromSeconds(1),
            },
            new PerformedNote
            {
                Pitch = new Pitch(NoteLetter.A, 1, 5),
                StartTime = Anchor + TimeSpan.FromSeconds(1),
                ReleaseTime = Anchor + TimeSpan.FromSeconds(2),
            },
        ];

        var result = Grader.Grade(
            expected,
            Tempo,
            performed,
            Anchor,
            Anchor + TimeSpan.FromSeconds(3),
            new GradingOptions { IgnorePitch = true });

        Assert.All(result.Events, gradedEvent => Assert.Equal(Verdict.Correct, gradedEvent.Verdict));
        Assert.Equal(0, result.Summary.Counts[Verdict.WrongPitch]);
        Assert.Equal(100, result.Summary.AccuracyPercent);
    }

    [Fact]
    public void Grade_IgnorePitch_StillReportsLateAndMissedNotes()
    {
        ScoreEvent[] expected =
        [
            new ScoreEvent(C4, 0, 1, Staff.Treble, []),
            new ScoreEvent(C4, 1, 1, Staff.Treble, []),
        ];
        PerformedNote[] performed =
        [
            new PerformedNote
            {
                Pitch = new Pitch(NoteLetter.F, 0, 3),
                StartTime = Anchor + TimeSpan.FromMilliseconds(120),
                ReleaseTime = Anchor + TimeSpan.FromSeconds(1),
            },
        ];

        var result = Grader.Grade(
            expected,
            Tempo,
            performed,
            Anchor,
            Anchor + TimeSpan.FromSeconds(3),
            new GradingOptions { IgnorePitch = true });

        Assert.Equal(Verdict.Late, result.Events[0].Verdict);
        Assert.Equal(Verdict.Missed, result.Events[1].Verdict);
    }

    [Fact]
    public void Grade_DefaultOptions_StillEmitsWrongPitch()
    {
        ScoreEvent[] expected = [new ScoreEvent(C4, 0, 1, Staff.Treble, [])];
        PerformedNote[] performed =
        [
            new PerformedNote
            {
                Pitch = new Pitch(NoteLetter.D, 0, 4),
                StartTime = Anchor,
                ReleaseTime = Anchor + TimeSpan.FromSeconds(1),
            },
        ];

        var result = Grader.Grade(expected, Tempo, performed, Anchor, Anchor + TimeSpan.FromSeconds(2));

        Assert.Equal(Verdict.WrongPitch, result.Events[0].Verdict);
    }

    [Fact]
    public void Grade_UnmatchedExpectedAndPerformed_ReturnsMissedAndExtra()
    {
        ScoreEvent[] expected = [new ScoreEvent(C4, 0, 1, Staff.Treble, [])];
        PerformedNote[] performed =
        [
            new PerformedNote
            {
                Pitch = new Pitch(NoteLetter.D, 0, 4),
                StartTime = Anchor + TimeSpan.FromSeconds(1),
                ReleaseTime = Anchor + TimeSpan.FromSeconds(2),
            },
        ];

        var result = Grader.Grade(expected, Tempo, performed, Anchor, Anchor + TimeSpan.FromSeconds(2));

        Assert.Collection(
            result.Events,
            gradedEvent => Assert.Equal(Verdict.Missed, gradedEvent.Verdict),
            gradedEvent => Assert.Equal(Verdict.Extra, gradedEvent.Verdict));
    }

    [Fact]
    public void Grade_ChordWithOneWrongMember_ReturnsCorrectAndWrongPitch()
    {
        var e4 = new Pitch(NoteLetter.E, 0, 4);
        ScoreEvent[] expected =
        [
            new ScoreEvent(C4, 0, 1, Staff.Treble, []),
            new ScoreEvent(e4, 0, 1, Staff.Treble, []),
        ];
        PerformedNote[] performed =
        [
            Completed(C4, Anchor, TimeSpan.FromSeconds(1)),
            Completed(new Pitch(NoteLetter.D, 0, 4), Anchor, TimeSpan.FromSeconds(1)),
        ];

        var result = Grader.Grade(expected, Tempo, performed, Anchor, Anchor + TimeSpan.FromSeconds(1));

        Assert.Equal(Verdict.Correct, result.Events[0].Verdict);
        Assert.Equal(Verdict.WrongPitch, result.Events[1].Verdict);
    }

    /// <summary>
    /// Both hands on one key, as a contrary-motion scale starts: the piano has one key for the two notes, so one press
    /// answers both, and a wrong key nearby is still an extra note instead of standing in for the second one.
    /// </summary>
    [Fact]
    public void Grade_UnisonOfBothStavesPlayedWithOneKey_IsCorrectForBothNotes()
    {
        ScoreEvent[] expected =
        [
            new ScoreEvent(C4, 0, 1, Staff.Treble, []),
            new ScoreEvent(C4, 0, 1, Staff.Bass, []),
        ];
        PerformedNote key = Completed(C4, Anchor, TimeSpan.FromSeconds(1));
        PerformedNote wrongKey = Completed(new Pitch(NoteLetter.D, 0, 4), Anchor + TimeSpan.FromMilliseconds(50), TimeSpan.FromSeconds(1));

        var result = Grader.Grade(expected, Tempo, [key, wrongKey], Anchor, Anchor + TimeSpan.FromSeconds(1));

        Assert.Equal(
            [(Verdict.Correct, key), (Verdict.Correct, key), (Verdict.Extra, wrongKey)],
            result.Events.Select(gradedEvent => (gradedEvent.Verdict, gradedEvent.Performed)));
    }

    /// <summary>A key pressed twice for a unison is two answers, one for each note, as for any other chord.</summary>
    [Fact]
    public void Grade_UnisonPlayedWithTwoPresses_MatchesOnePressToEachNote()
    {
        ScoreEvent[] expected =
        [
            new ScoreEvent(C4, 0, 1, Staff.Treble, []),
            new ScoreEvent(C4, 0, 1, Staff.Bass, []),
        ];
        PerformedNote first = Completed(C4, Anchor, TimeSpan.FromSeconds(1));
        PerformedNote second = Completed(C4, Anchor + TimeSpan.FromMilliseconds(30), TimeSpan.FromSeconds(1));

        var result = Grader.Grade(expected, Tempo, [first, second], Anchor, Anchor + TimeSpan.FromSeconds(1));

        Assert.Equal([first, second], result.Events.Select(gradedEvent => gradedEvent.Performed));
    }

    [Fact]
    public void Grade_RepeatedPitchInCloseSuccession_MatchesNearestOnsets()
    {
        ScoreEvent[] expected =
        [
            new ScoreEvent(C4, 0, 0.1, Staff.Treble, []),
            new ScoreEvent(C4, 0.3, 0.1, Staff.Treble, []),
        ];
        var nearSecond = Completed(C4, Anchor + TimeSpan.FromSeconds(0.29), TimeSpan.FromSeconds(0.1));
        var nearFirst = Completed(C4, Anchor + TimeSpan.FromSeconds(0.01), TimeSpan.FromSeconds(0.1));

        var result = Grader.Grade(expected, Tempo, [nearSecond, nearFirst], Anchor, Anchor + TimeSpan.FromSeconds(1));

        Assert.Same(nearFirst, result.Events[0].Performed);
        Assert.Same(nearSecond, result.Events[1].Performed);
    }

    [Fact]
    public void Grade_WrongPitchCloserThanCorrectPitch_PrefersCorrectPitch()
    {
        ScoreEvent[] expected = [new ScoreEvent(C4, 0, 1, Staff.Treble, [])];
        var wrong = Completed(new Pitch(NoteLetter.C, 1, 4), Anchor, TimeSpan.FromSeconds(1));
        var correctButLate = Completed(C4, Anchor + TimeSpan.FromMilliseconds(150), TimeSpan.FromSeconds(1));

        var result = Grader.Grade(expected, Tempo, [wrong, correctButLate], Anchor, Anchor + TimeSpan.FromSeconds(2));

        Assert.Same(correctButLate, result.Events[0].Performed);
        Assert.Equal(Verdict.Late, result.Events[0].Verdict);
        Assert.Equal(Verdict.Extra, result.Events[1].Verdict);
    }

    [Fact]
    public void Grade_CustomOnsetTolerance_UsesOptionsValue()
    {
        ScoreEvent[] expected = [new ScoreEvent(C4, 0, 1, Staff.Treble, [])];
        var performed = Completed(C4, Anchor + TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(1));
        var options = new GradingOptions { OnsetTolerance = TimeSpan.FromMilliseconds(50) };

        var result = Grader.Grade(expected, Tempo, [performed], Anchor, Anchor + TimeSpan.FromSeconds(2), options);

        Assert.Equal(Verdict.Missed, result.Events[0].Verdict);
    }

    [Theory]
    [InlineData(-60, (int)Verdict.Correct)]
    [InlineData(60, (int)Verdict.Correct)]
    [InlineData(-61, (int)Verdict.Early)]
    [InlineData(61, (int)Verdict.Late)]
    public void Grade_OnTimeToleranceBoundary_IsInclusive(int onsetOffsetMilliseconds, int expectedVerdictValue)
    {
        ScoreEvent[] expected = [new ScoreEvent(C4, 0, 1, Staff.Treble, [])];
        TimeSpan start = Anchor + TimeSpan.FromMilliseconds(onsetOffsetMilliseconds);
        var performed = Completed(C4, start, TimeSpan.FromSeconds(1));
        var options = new GradingOptions { OnTimeTolerance = TimeSpan.FromMilliseconds(60) };

        var result = Grader.Grade(expected, Tempo, [performed], Anchor, Anchor + TimeSpan.FromSeconds(2), options);

        Assert.Equal((Verdict)expectedVerdictValue, Assert.Single(result.Events).Verdict);
    }

    [Theory]
    [InlineData(0.4, (int)Verdict.TooShort)]
    [InlineData(0.6, (int)Verdict.Correct)]
    [InlineData(0.8, (int)Verdict.TooLong)]
    public void Grade_CustomDurationRatios_UsesOptionsValues(double durationRatio, int expectedVerdictValue)
    {
        ScoreEvent[] expected = [new ScoreEvent(C4, 0, 1, Staff.Treble, [])];
        var performed = Completed(C4, Anchor, TimeSpan.FromSeconds(durationRatio));
        var options = new GradingOptions
        {
            MinimumDurationRatio = 0.5,
            MaximumDurationRatio = 0.7,
        };

        var result = Grader.Grade(expected, Tempo, [performed], Anchor, Anchor + TimeSpan.FromSeconds(1), options);

        Assert.Equal((Verdict)expectedVerdictValue, Assert.Single(result.Events).Verdict);
    }

    [Fact]
    public void Grade_MixedPerformance_SummarizesEveryVerdictAndAccuracy()
    {
        ScoreEvent[] expected =
        [
            new ScoreEvent(C4, 0, 1, Staff.Treble, []),
            new ScoreEvent(new Pitch(NoteLetter.D, 0, 4), 1, 1, Staff.Treble, []),
        ];
        PerformedNote[] performed =
        [
            Completed(C4, Anchor, TimeSpan.FromSeconds(1)),
            Completed(new Pitch(NoteLetter.E, 0, 4), Anchor + TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1)),
        ];

        var result = Grader.Grade(expected, Tempo, performed, Anchor, Anchor + TimeSpan.FromSeconds(3));

        Assert.Equal(50, result.Summary.AccuracyPercent);
        Assert.Equal(1, result.Summary.Counts[Verdict.Correct]);
        Assert.Equal(1, result.Summary.Counts[Verdict.Missed]);
        Assert.Equal(1, result.Summary.Counts[Verdict.Extra]);
        Assert.Equal(Enum.GetValues<Verdict>().Length, result.Summary.Counts.Count);
    }

    private static PerformedNote Completed(Pitch pitch, TimeSpan start, TimeSpan duration) =>
        new()
        {
            Pitch = pitch,
            StartTime = start,
            ReleaseTime = start + duration,
        };
}
