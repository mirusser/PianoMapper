using PianoMapper.Music;
using PianoMapper.Practice;

namespace PianoMapper.Tests.UnitTests;

public sealed class GraderTests
{
    private static readonly Pitch C4 = new(NoteLetter.C, 0, 4);
    private static readonly Pitch D4 = new(NoteLetter.D, 0, 4);
    private static readonly Pitch E4 = new(NoteLetter.E, 0, 4);
    private static readonly Pitch F4 = new(NoteLetter.F, 0, 4);
    private static readonly Pitch G4 = new(NoteLetter.G, 0, 4);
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
    public void Grade_TwoKeysAsNearToOneNote_CountsTheOnePressedFirst(bool ignorePitch)
    {
        ScoreEvent[] expected = [new ScoreEvent(C4, 0, 1, Staff.Treble, [])];
        PerformedNote later = PerformedNote.Completed(C4, Anchor + TimeSpan.FromMilliseconds(100), Anchor + TimeSpan.FromMilliseconds(1100));
        PerformedNote earlier = PerformedNote.Completed(C4, Anchor - TimeSpan.FromMilliseconds(100), Anchor + TimeSpan.FromMilliseconds(900));
        GradingResult result = Grader.Grade(expected, Tempo, [later, earlier], Anchor, Anchor + TimeSpan.FromSeconds(2),
            new GradingOptions { IgnorePitch = ignorePitch });

        Assert.Equal([(earlier, Verdict.Early), (later, Verdict.Extra)], result.Events.Select(graded => (graded.Performed!, graded.Verdict)));
    }

    /// <summary>Whatever is played: every key stands for one note, a unison or none, near enough to be meant for it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Grade_RandomPerformances_MatchesEveryKeyOnceAndOnlyWithinReach(bool ignorePitch)
    {
        var random = new Random(4351);
        Pitch[] pitches = [C4, D4, E4];
        int[] offsets = [-201, -200, -100, 0, 100, 200, 201, 500];
        for (int sample = 0; sample < 50; sample++)
        {
            ScoreEvent[] expected = Enumerable.Range(0, 12)
                .Select(index => new ScoreEvent(pitches[random.Next(pitches.Length)], index % 6, 1, Staff.Treble, []))
                .ToArray();
            PerformedNote[] performed = Enumerable.Range(0, 24)
                .Select(_ => Completed(
                    pitches[random.Next(pitches.Length)],
                    Anchor + TimeSpan.FromSeconds(random.Next(6)) +
                        TimeSpan.FromMilliseconds(offsets[random.Next(offsets.Length)]),
                    TimeSpan.FromSeconds(1)))
                .ToArray();

            GradingResult result = Grader.Grade(
                expected, Tempo, performed, Anchor, Anchor + TimeSpan.FromSeconds(10), new GradingOptions { IgnorePitch = ignorePitch });

            Assert.Equal(expected, result.Events.Take(expected.Length).Select(graded => graded.Expected));
            GradedEvent[] matched = result.Events.Take(expected.Length).Where(graded => graded.Performed is not null).ToArray();
            Assert.All(matched, graded =>
            {
                double secondsOff = (graded.Performed!.StartTime - Anchor).TotalSeconds - graded.Expected!.OnsetBeats;
                // At 60 BPM a beat is a second: how far a right key reaches; a wrong one only counts near its note.
                Assert.InRange(Math.Round(Math.Abs(secondsOff), 6), 0, graded.Verdict == Verdict.WrongPitch ? 0.2 : 1);
            });
            Assert.All(
                matched.GroupBy(graded => graded.Performed, ReferenceEqualityComparer.Instance),
                sharers => Assert.Single(sharers.DistinctBy(graded => (graded.Expected!.OnsetBeats, graded.Expected.Pitch))));
            // The rest are extras, but for keys pressed before the run starts.
            Assert.Equal(
                performed.Except(matched.Select(graded => graded.Performed), ReferenceEqualityComparer.Instance)
                    .Cast<PerformedNote>()
                    .Where(note => note.StartTime >= Anchor - TimeSpan.FromMilliseconds(200)),
                result.Events.Skip(expected.Length).Select(graded => graded.Performed!));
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
    [InlineData(-250, 0, 1.0, (int)Verdict.Early)]
    [InlineData(250, 0, 1.0, (int)Verdict.Late)]
    [InlineData(1000, 0, 1.0, (int)Verdict.Missed)]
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
    public void Grade_CustomOnsetTolerance_LimitsWhereAWrongKeyStandsForANote()
    {
        ScoreEvent[] expected = [new ScoreEvent(C4, 0, 1, Staff.Treble, [])];
        var performed = Completed(D4, Anchor + TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(1));
        var options = new GradingOptions { OnsetTolerance = TimeSpan.FromMilliseconds(50) };

        var result = Grader.Grade(expected, Tempo, [performed], Anchor, Anchor + TimeSpan.FromSeconds(2), options);

        Assert.Equal([Verdict.Missed, Verdict.Extra], result.Events.Select(graded => graded.Verdict));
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

    /// <summary>
    /// The page's report "the grades feel wrong": every right key a quarter of a second late, in eighths at 126 BPM, came
    /// out as wrong pitches, misses and extras, because a key was only looked for within 200 ms of its note.
    /// </summary>
    [Theory]
    [InlineData(126, 0.5)]
    [InlineData(60, 1)]
    public void Grade_RightKeysAQuarterSecondLate_AreLateAndNothingElse(int beatsPerMinute, double beatsPerNote)
    {
        ScoreEvent[] expected = CreateMelody(beatsPerNote, C4, D4, E4, F4, G4);
        PerformedNote[] performed = PlayMelody(expected, new Tempo(beatsPerMinute), TimeSpan.FromMilliseconds(250));

        var result = Grader.Grade(expected, new Tempo(beatsPerMinute), performed, Anchor, Anchor + TimeSpan.FromSeconds(20));

        Assert.All(result.Events, gradedEvent => Assert.Equal(Verdict.Late, gradedEvent.Verdict));
        Assert.Equal(performed, result.Events.Select(gradedEvent => gradedEvent.Performed));
    }

    /// <summary>A repeated note's keys answer its notes in order, however the presses drift from the beat.</summary>
    [Theory]
    [InlineData(-70, 125, Verdict.Early)]
    [InlineData(70, 125, Verdict.Late)]
    [InlineData(-130, 250, Verdict.Early)]
    [InlineData(600, 1000, Verdict.Late)]
    [InlineData(-400, 1000, Verdict.Early)]
    public void Grade_RepeatedNoteOffTheBeat_MatchesEachKeyToItsOwnNote(
        int offsetMilliseconds,
        int millisecondsPerNote,
        Verdict expectedVerdict)
    {
        ScoreEvent[] expected = CreateMelody(millisecondsPerNote / 1000.0, C4, C4, C4, C4);
        PerformedNote[] performed = PlayMelody(expected, Tempo, TimeSpan.FromMilliseconds(offsetMilliseconds));

        var result = Grader.Grade(expected, Tempo, performed, Anchor, Anchor + TimeSpan.FromSeconds(20));

        Assert.Equal(performed, result.Events.Select(gradedEvent => gradedEvent.Performed));
        Assert.All(result.Events, gradedEvent => Assert.Equal(expectedVerdict, gradedEvent.Verdict));
    }

    [Fact]
    public void Grade_FirstOfARepeatedNoteLeftOut_MissesOnlyThatOne()
    {
        ScoreEvent[] expected = CreateMelody(1, C4, C4, C4);
        PerformedNote[] performed = PlayMelody(expected[1..], Tempo, TimeSpan.FromMilliseconds(-20));

        var result = Grader.Grade(expected, Tempo, performed, Anchor, Anchor + TimeSpan.FromSeconds(20));

        Assert.Equal(
            [Verdict.Missed, Verdict.Correct, Verdict.Correct],
            result.Events.Select(gradedEvent => gradedEvent.Verdict));
    }

    /// <summary>A key struck by accident ahead of its note doesn't cost the note, which is then played on the beat.</summary>
    [Fact]
    public void Grade_KeyStruckEarlyAndAgainOnTheBeat_CountsTheSecondAndTheFirstAsExtra()
    {
        ScoreEvent[] expected = CreateMelody(1, C4, D4, D4);
        PerformedNote accident = Completed(D4, Anchor + TimeSpan.FromSeconds(0.6), TimeSpan.FromSeconds(0.1));
        PerformedNote[] melody = PlayMelody(expected, Tempo, TimeSpan.Zero);

        var result = Grader.Grade(expected, Tempo, [.. melody, accident], Anchor, Anchor + TimeSpan.FromSeconds(20));

        Assert.Equal([.. melody, accident], result.Events.Select(gradedEvent => gradedEvent.Performed));
        Assert.Equal(
            [Verdict.Correct, Verdict.Correct, Verdict.Correct, Verdict.Extra],
            result.Events.Select(gradedEvent => gradedEvent.Verdict));
    }

    /// <summary>A held key has not been let go too early: it only is once it comes up.</summary>
    [Fact]
    public void Grade_RightKeyStillHeld_IsCorrectUntilItIsLetGoTooEarlyOrHeldTooLong()
    {
        ScoreEvent[] expected = [new ScoreEvent(C4, 0, 4, Staff.Treble, [])];
        var held = new PerformedNote { Pitch = C4, StartTime = Anchor };

        Verdict Grade(PerformedNote note, double evaluationSeconds) => Assert.Single(
            Grader.Grade(expected, Tempo, [note], Anchor, Anchor + TimeSpan.FromSeconds(evaluationSeconds)).Events).Verdict;

        Assert.Equal(Verdict.Correct, Grade(held, evaluationSeconds: 0.3));
        Assert.Equal(Verdict.TooShort, Grade(Completed(C4, Anchor, TimeSpan.FromSeconds(0.4)), evaluationSeconds: 0.5));
        Assert.Equal(Verdict.TooLong, Grade(held, evaluationSeconds: 6.1));
    }

    /// <summary>In a fast passage a wrong key stood for the first note within 200 ms, not for the one it was played for.</summary>
    [Fact]
    public void Grade_WrongKeyAfterAMissedNote_StandsForTheNoteItIsNearestTo()
    {
        ScoreEvent[] expected = CreateMelody(0.125, C4, D4);
        PerformedNote wrongKey = Completed(F4, Anchor + TimeSpan.FromMilliseconds(110), TimeSpan.FromMilliseconds(100));

        var result = Grader.Grade(expected, Tempo, [wrongKey], Anchor, Anchor + TimeSpan.FromSeconds(20));

        Assert.Equal([Verdict.Missed, Verdict.WrongPitch], result.Events.Select(gradedEvent => gradedEvent.Verdict));
    }

    [Fact]
    public void Grade_WrongKeyInAChord_StandsForTheMissingNoteNearestInPitch()
    {
        var c3 = new Pitch(NoteLetter.C, 0, 3);
        ScoreEvent[] expected =
        [
            new ScoreEvent(c3, 0, 1, Staff.Bass, []),
            new ScoreEvent(G4, 0, 1, Staff.Treble, []),
        ];

        var result = Grader.Grade(
            expected, Tempo, [Completed(F4, Anchor, TimeSpan.FromSeconds(1))], Anchor, Anchor + TimeSpan.FromSeconds(20));

        Assert.Equal([Verdict.Missed, Verdict.WrongPitch], result.Events.Select(gradedEvent => gradedEvent.Verdict));
    }

    /// <summary>
    /// The cursor moves on by itself, so a note stays open to its key until the cursor reaches the next one on its staff, and
    /// for a beat at least. Timing that isn't graded then can't turn a right key into a mistake.
    /// </summary>
    [Theory]
    [InlineData(-0.9, 1)]
    [InlineData(0.9, 1)]
    [InlineData(0.9, 0.25)]
    [InlineData(-0.9, 0.25)]
    [InlineData(3.5, 4)]
    public void Grade_OnsetNotGraded_RightKeyOffTheBeatIsCorrect(double beatsOff, double beatsPerNote)
    {
        ScoreEvent opening = new(new Pitch(NoteLetter.A, 0, 3), 0, 1, Staff.Treble, []);
        ScoreEvent[] melody =
        [
            .. CreateMelody(beatsPerNote, C4, D4, E4, F4, G4)
                .Select(scoreEvent => scoreEvent with { OnsetBeats = scoreEvent.OnsetBeats + 4 }),
        ];
        ScoreEvent[] expected = [opening, .. melody];
        PerformedNote[] performed =
        [
            .. PlayMelody([opening], Tempo, TimeSpan.Zero),
            .. PlayMelody(melody, Tempo, beatsOff * TimeSpan.FromSeconds(1)),
        ];

        var result = Grader.Grade(
            expected, Tempo, performed, Anchor, Anchor + TimeSpan.FromSeconds(60), new GradingOptions { GradeOnset = false });

        Assert.All(result.Events, gradedEvent => Assert.Equal(Verdict.Correct, gradedEvent.Verdict));
        Assert.Equal(performed, result.Events.Select(gradedEvent => gradedEvent.Performed));
    }

    /// <summary>
    /// A learner most of a beat behind (or ahead) in a passage whose notes come back: each key is nearer to the next time its
    /// note is written, so taking the nearest one turned a melody played right into misses and extras.
    /// </summary>
    [Theory]
    [InlineData(0.7, 1)]
    [InlineData(0.95, 1)]
    [InlineData(0.525, 0.25)]
    [InlineData(0.9, 0.25)]
    [InlineData(-0.7, 1)]
    [InlineData(-0.6, 0.25)]
    public void Grade_OnsetNotGraded_RecurringNotesPlayedBehindOrAheadAreCorrect(double beatsOff, double beatsPerNote)
    {
        ScoreEvent opening = new(new Pitch(NoteLetter.A, 0, 3), 0, 1, Staff.Treble, []);
        ScoreEvent[] melody =
        [
            .. CreateMelody(beatsPerNote, C4, C4, D4, C4, D4, C4, C4, C4, E4, D4, E4, D4)
                .Select(scoreEvent => scoreEvent with { OnsetBeats = scoreEvent.OnsetBeats + 4 }),
        ];
        PerformedNote[] performed =
        [
            .. PlayMelody([opening], Tempo, TimeSpan.Zero),
            .. PlayMelody(melody, Tempo, beatsOff * TimeSpan.FromSeconds(1)),
        ];

        var result = Grader.Grade(
            [opening, .. melody],
            Tempo,
            performed,
            Anchor,
            Anchor + TimeSpan.FromSeconds(60),
            new GradingOptions { GradeOnset = false });

        Assert.Equal(
            Enumerable.Repeat(Verdict.Correct, melody.Length + 1),
            result.Events.Select(gradedEvent => gradedEvent.Verdict));
    }

    [Fact]
    public void Grade_OnsetNotGraded_StillReportsWrongMissedAndExtraKeys()
    {
        ScoreEvent[] expected = CreateMelody(1, C4, D4, E4);
        PerformedNote[] performed =
        [
            Completed(C4, Anchor + TimeSpan.FromSeconds(0.4), TimeSpan.FromSeconds(0.5)),
            Completed(C4, Anchor + TimeSpan.FromSeconds(0.45), TimeSpan.FromSeconds(0.5)),
            Completed(F4, Anchor + TimeSpan.FromSeconds(1.4), TimeSpan.FromSeconds(0.5)),
        ];

        var result = Grader.Grade(
            expected, Tempo, performed, Anchor, Anchor + TimeSpan.FromSeconds(60), new GradingOptions { GradeOnset = false });

        Assert.Equal(
            [Verdict.Correct, Verdict.WrongPitch, Verdict.Missed, Verdict.Extra],
            result.Events.Select(gradedEvent => gradedEvent.Verdict));
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(3)]
    public void Grade_DurationNotGraded_AnyHoldIsCorrect(double holdSeconds)
    {
        ScoreEvent[] expected = CreateMelody(1, C4);

        var result = Grader.Grade(
            expected,
            Tempo,
            [Completed(C4, Anchor, TimeSpan.FromSeconds(holdSeconds))],
            Anchor,
            Anchor + TimeSpan.FromSeconds(20),
            new GradingOptions { GradeDuration = false });

        Assert.Equal(Verdict.Correct, Assert.Single(result.Events).Verdict);
    }

    /// <summary>A key tried out in the count-in is no mistake, and doesn't stand for the first note once that is played.</summary>
    [Fact]
    public void Grade_KeysPressedBeforeTheRunStarts_AreNoExtras()
    {
        ScoreEvent[] expected = CreateMelody(1, C4, D4);
        PerformedNote[] melody = PlayMelody(expected, Tempo, TimeSpan.Zero);
        PerformedNote tryOut = Completed(C4, Anchor - TimeSpan.FromSeconds(0.4), TimeSpan.FromSeconds(0.1));
        PerformedNote wrongTryOut = Completed(G4, Anchor - TimeSpan.FromSeconds(0.3), TimeSpan.FromSeconds(0.1));

        var result = Grader.Grade(
            expected, Tempo, [tryOut, wrongTryOut, .. melody], Anchor, Anchor + TimeSpan.FromSeconds(20));

        Assert.Equal(melody, result.Events.Select(gradedEvent => gradedEvent.Performed));
        Assert.All(result.Events, gradedEvent => Assert.Equal(Verdict.Correct, gradedEvent.Verdict));
    }

    /// <summary>A staccato note is written to be let go early, and a fermata to be held on.</summary>
    [Theory]
    [InlineData(true, false, 0.2, Verdict.Correct)]
    [InlineData(true, false, 1.6, Verdict.TooLong)]
    [InlineData(false, true, 3, Verdict.Correct)]
    [InlineData(false, true, 0.2, Verdict.TooShort)]
    [InlineData(false, false, 0.2, Verdict.TooShort)]
    public void Grade_StaccatoOrFermata_JudgesTheHoldAsWritten(
        bool isStaccato,
        bool hasFermata,
        double holdSeconds,
        Verdict expectedVerdict)
    {
        ScoreEvent[] expected = [CreateMelody(1, C4)[0] with { IsStaccato = isStaccato, HasFermata = hasFermata }];

        var result = Grader.Grade(
            expected, Tempo, [Completed(C4, Anchor, TimeSpan.FromSeconds(holdSeconds))], Anchor, Anchor + TimeSpan.FromSeconds(20));

        Assert.Equal(expectedVerdict, Assert.Single(result.Events).Verdict);
    }

    /// <summary>
    /// Learners whose keys wander by up to 45% of the way to the neighbouring notes: with onsets not graded, each is right.
    /// </summary>
    [Fact]
    public void Grade_OnsetNotGraded_RandomTimingNeverCostsANote()
    {
        var random = new Random(20261226);
        Pitch[] pitches = [C4, D4, E4, F4, G4];
        for (int sample = 0; sample < 100; sample++)
        {
            double beatsPerNote = new[] { 0.25, 0.5, 1, 2 }[random.Next(4)];
            ScoreEvent[] expected = CreateMelody(
                beatsPerNote, [.. Enumerable.Range(0, 16).Select(_ => pitches[random.Next(pitches.Length)])]);
            PerformedNote[] performed =
            [
                .. expected.Select(scoreEvent => Completed(
                    scoreEvent.Pitch,
                    Anchor + TimeSpan.FromSeconds(Math.Max(
                        0, scoreEvent.OnsetBeats + ((random.NextDouble() - 0.5) * 0.9 * beatsPerNote))),
                    TimeSpan.FromSeconds(0.05))),
            ];

            var result = Grader.Grade(
                expected,
                Tempo,
                performed,
                Anchor,
                Anchor + TimeSpan.FromSeconds(60),
                new GradingOptions { GradeOnset = false, GradeDuration = false });

            Assert.Equal(expected.Length, result.Summary.Counts[Verdict.Correct]);
            Assert.Equal(0, result.Summary.Counts[Verdict.Extra]);
        }
    }

    /// <summary>Grace notes are optional in every mode: playing them is no mistake and no extra, and skipping them costs nothing.</summary>
    [Theory]
    [InlineData(NoteReadingMode.Off, true)]
    [InlineData(NoteReadingMode.Off, false)]
    [InlineData(NoteReadingMode.PitchAndOrder, true)]
    [InlineData(NoteReadingMode.PitchAndOrder, false)]
    [InlineData(NoteReadingMode.PitchAndHold, true)]
    [InlineData(NoteReadingMode.PitchHoldAndRhythm, true)]
    public void Grade_GraceNotePlayedOrSkipped_ChangesNoCount(NoteReadingMode mode, bool isPlayed)
    {
        ScoreEvent[] expected = CreateMelody(1, C4, D4);
        ScoreGraceEvent graceNote = GraceBefore(1, E4);
        PerformedNote graceKey = Completed(E4, Anchor + TimeSpan.FromSeconds(0.9), TimeSpan.FromSeconds(0.1));
        PerformedNote[] melody = PlayMelody(expected, Tempo, TimeSpan.Zero);

        GradingResult result = Grader.Grade(
            expected,
            Tempo,
            isPlayed ? [.. melody, graceKey] : melody,
            Anchor,
            Anchor + TimeSpan.FromSeconds(20),
            GradingOptions.ForMode(mode, TimeSpan.FromMilliseconds(60)),
            [graceNote]);

        Assert.Equal(melody, result.Events.Select(gradedEvent => gradedEvent.Performed));
        Assert.Equal(100, result.Summary.AccuracyPercent);
        Assert.Equal(
            isPlayed ? [new GradedGraceNote(graceNote.Note, graceKey)] : [],
            result.GraceNotes);
    }

    /// <summary>
    /// The written E comes a sixteenth after a grace E: the grace note's key would open it early, and the key played on time
    /// would then be left over.
    /// </summary>
    [Theory]
    [InlineData(NoteReadingMode.Off)]
    [InlineData(NoteReadingMode.PitchAndOrder)]
    public void Grade_GraceNoteOfThePitchThatComesNext_LeavesTheWrittenNoteToItsOwnKey(NoteReadingMode mode)
    {
        ScoreEvent[] expected = CreateMelody(0.25, C4, D4, E4, D4, E4);
        PerformedNote graceKey = Completed(E4, Anchor + TimeSpan.FromSeconds(0.15), TimeSpan.FromSeconds(0.1));
        PerformedNote[] melody = PlayMelody(expected, Tempo, TimeSpan.Zero);

        GradingResult result = Grader.Grade(
            expected,
            Tempo,
            [.. melody, graceKey],
            Anchor,
            Anchor + TimeSpan.FromSeconds(20),
            GradingOptions.ForMode(mode, TimeSpan.FromMilliseconds(60)),
            [GraceBefore(0.25, E4)]);

        Assert.Equal(melody, result.Events.Select(gradedEvent => gradedEvent.Performed));
        Assert.All(result.Events, gradedEvent => Assert.Equal(Verdict.Correct, gradedEvent.Verdict));
    }

    /// <summary>A grace note on its main note's own key: played alone it is the main note, and before it the grace note.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Grade_GraceNoteOnItsMainNotesKey_CountsTheKeyOnTheBeat(bool isGracePlayed)
    {
        ScoreEvent[] expected = CreateMelody(1, C4, D4);
        PerformedNote graceKey = Completed(D4, Anchor + TimeSpan.FromSeconds(0.9), TimeSpan.FromSeconds(0.05));
        PerformedNote[] melody = PlayMelody(expected, Tempo, TimeSpan.FromMilliseconds(-55));

        GradingResult result = Grader.Grade(
            expected,
            Tempo,
            isGracePlayed ? [.. melody, graceKey] : melody,
            Anchor,
            Anchor + TimeSpan.FromSeconds(20),
            graceNotes: [GraceBefore(1, D4)]);

        Assert.Equal(melody, result.Events.Select(gradedEvent => gradedEvent.Performed));
        Assert.All(result.Events, gradedEvent => Assert.Equal(Verdict.Correct, gradedEvent.Verdict));
    }

    [Fact]
    public void Grade_KeysThatAreNoGraceNote_AreStillExtra()
    {
        ScoreEvent[] expected = CreateMelody(1, C4, D4, C4, C4);
        PerformedNote wrongGrace = Completed(F4, Anchor + TimeSpan.FromSeconds(0.9), TimeSpan.FromSeconds(0.1));
        PerformedNote farFromItsMainNote = Completed(E4, Anchor + TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(0.1));

        GradingResult result = Grader.Grade(
            expected,
            Tempo,
            [.. PlayMelody(expected, Tempo, TimeSpan.Zero), wrongGrace, farFromItsMainNote],
            Anchor,
            Anchor + TimeSpan.FromSeconds(20),
            graceNotes: [GraceBefore(1, E4)]);

        Assert.Equal([wrongGrace, farFromItsMainNote], result.Events.Skip(expected.Length).Select(gradedEvent => gradedEvent.Performed));
        Assert.Empty(result.GraceNotes);
    }

    /// <summary>
    /// A key that was let go early counts as held while the pedal holds its note: until the pedal comes up, or the key is
    /// struck again. Holding too long is only judged by the key, as the pedal is meant to join notes.
    /// </summary>
    [Theory]
    [InlineData(0.2, null, Verdict.Correct)]
    [InlineData(0.2, 0.9, Verdict.Correct)]
    [InlineData(0.2, 0.3, Verdict.TooShort)]
    [InlineData(1.0, 6.0, Verdict.Correct)]
    [InlineData(1.0, null, Verdict.Correct)]
    [InlineData(1.8, 6.0, Verdict.TooLong)]
    public void Grade_KeyReleasedUnderThePedal_IsJudgedTooShortByItsSoundAndTooLongByItsKey(
        double keySeconds,
        double? soundSeconds,
        Verdict expectedVerdict)
    {
        ScoreEvent[] expected = CreateMelody(1, C4);
        PerformedNote performed = Completed(C4, Anchor, TimeSpan.FromSeconds(keySeconds));
        performed.HoldByPedal();
        if (soundSeconds is { } end)
        {
            performed.EndPedalSound(Anchor + TimeSpan.FromSeconds(end));
        }

        GradingResult result = Grader.Grade(expected, Tempo, [performed], Anchor, Anchor + TimeSpan.FromSeconds(8));

        Assert.Equal(expectedVerdict, Assert.Single(result.Events).Verdict);
        Assert.Null(Grader.GetNextHoldVerdictChange(result, Tempo, Anchor + TimeSpan.FromSeconds(8)));
    }

    private static ScoreGraceEvent GraceBefore(double mainOnsetBeats, Pitch pitch) =>
        new(new ScoreGraceNote(pitch, new NoteValue(8), mainOnsetBeats, Staff.Treble, HasSlash: true), mainOnsetBeats, StepsBeforeMain: 1);

    private static ScoreEvent[] CreateMelody(double beatsPerNote, params Pitch[] pitches) =>
        [.. pitches.Select((pitch, index) => new ScoreEvent(pitch, index * beatsPerNote, beatsPerNote, Staff.Treble, []))];

    private static PerformedNote[] PlayMelody(IReadOnlyList<ScoreEvent> melody, Tempo tempo, TimeSpan offset) =>
    [
        .. melody.Select(scoreEvent => Completed(
            scoreEvent.Pitch,
            Anchor + MusicalTime.BeatsToDuration(scoreEvent.OnsetBeats, tempo) + offset,
            MusicalTime.BeatsToDuration(scoreEvent.DurationBeats * 0.9, tempo))),
    ];

    private static PerformedNote Completed(Pitch pitch, TimeSpan start, TimeSpan duration) =>
        new()
        {
            Pitch = pitch,
            StartTime = start,
            ReleaseTime = start + duration,
        };
}
