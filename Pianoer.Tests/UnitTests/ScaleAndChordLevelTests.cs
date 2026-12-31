using Microsoft.Extensions.Time.Testing;
using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Practice;

namespace Pianoer.Tests.UnitTests;

/// <summary>
/// Which runs count towards the levels of the Scales and Chords paths, played as the learner plays them, and which retries
/// count on any path.
/// </summary>
public sealed class ScaleAndChordLevelTests
{
    private static readonly TimeSpan Tolerance = TimeSpan.FromMilliseconds(60);
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly Pitch WrongKey = new(NoteLetter.C, 0, 1);

    [Fact]
    public void ScaleLevels_AreTheOnesOfTheGuide()
    {
        Assert.Equal(
            [
                (1, "C major · Right hand", "CMajorScale", ScaleHands.Right),
                (2, "C major · Left hand", "CMajorScale", ScaleHands.Left),
                (3, "C major · Both hands, divergent", "CMajorScale", ScaleHands.Divergent),
                (4, "C major · Right hand · Pitch + rhythm", "CMajorScale", ScaleHands.Right),
                (5, "C major · Left hand · Pitch + rhythm", "CMajorScale", ScaleHands.Left),
                (6, "G major · Right hand", "GMajorScale", ScaleHands.Right),
                (7, "G major · Left hand", "GMajorScale", ScaleHands.Left),
                (8, "A natural minor · Right hand", "ANaturalMinorScale", ScaleHands.Right),
                (9, "A natural minor · Left hand", "ANaturalMinorScale", ScaleHands.Left),
                (10, "C major · Both hands", "CMajorScale", ScaleHands.Together),
                (11, "C major · Both hands · Pitch + rhythm", "CMajorScale", ScaleHands.Together),
                (12, "F major · Right hand", "FMajorScale", ScaleHands.Right),
                (13, "F major · Left hand", "FMajorScale", ScaleHands.Left),
                (14, "A harmonic minor · Right hand", "AHarmonicMinorScale", ScaleHands.Right),
                (15, "A harmonic minor · Left hand", "AHarmonicMinorScale", ScaleHands.Left),
                (16, "D harmonic minor · Right hand", "DHarmonicMinorScale", ScaleHands.Right),
                (17, "D harmonic minor · Left hand", "DHarmonicMinorScale", ScaleHands.Left),
                (18, "D major · Right hand", "DMajorScale", ScaleHands.Right),
                (19, "D major · Left hand", "DMajorScale", ScaleHands.Left),
                (20, "A melodic minor · Right hand", "AMelodicMinorScale", ScaleHands.Right),
                (21, "A melodic minor · Left hand", "AMelodicMinorScale", ScaleHands.Left),
                (22, "G major · Both hands", "GMajorScale", ScaleHands.Together),
                (23, "G major · Both hands · Pitch + rhythm", "GMajorScale", ScaleHands.Together),
            ],
            ExerciseLevelCatalog.ScaleLevels.Select(level => (level.Number, level.Name, level.Scale.Id, level.Hands)));
    }

    [Fact]
    public void ChordLevels_AreTheOnesOfTheGuide()
    {
        Assert.Equal(
            [
                (1, "C major · I–IV–V–I · Right hand", "C major · I–IV–V–I", ChordExerciseHands.Right),
                (2, "C major · I–IV–V–I · Left hand", "C major · I–IV–V–I", ChordExerciseHands.Left),
                (3, "C major · I–IV–V–I · Both hands", "C major · I–IV–V–I", ChordExerciseHands.Both),
                (4, "C major · Inversions · Right hand", "C major · Inversions", ChordExerciseHands.Right),
                (5, "C major · Inversions · Left hand", "C major · Inversions", ChordExerciseHands.Left),
                (6, "C major · I–IV–V–I · Nearest keys · Right hand", "C major · I–IV–V–I · Nearest keys", ChordExerciseHands.Right),
                (7, "C major · I–IV–V–I · Nearest keys · Both hands", "C major · I–IV–V–I · Nearest keys", ChordExerciseHands.Both),
                (8, "C major · I–IV–V–I · Nearest keys · Both hands · Pitch + rhythm", "C major · I–IV–V–I · Nearest keys", ChordExerciseHands.Both),
                (9, "G major · I–IV–V–I · Both hands", "G major · I–IV–V–I", ChordExerciseHands.Both),
                (10, "A minor · i–iv–V–i · Both hands", "A minor · i–iv–V–i", ChordExerciseHands.Both),
                (11, "A minor · Inversions · Right hand", "A minor · Inversions", ChordExerciseHands.Right),
                (12, "A minor · Inversions · Left hand", "A minor · Inversions", ChordExerciseHands.Left),
                (13, "F major · I–IV–V–I · Both hands", "F major · I–IV–V–I", ChordExerciseHands.Both),
                (14, "C major · I–V–vi–IV · Both hands", "C major · I–V–vi–IV", ChordExerciseHands.Both),
                (15, "C major · I–V–vi–IV · Both hands · Pitch + rhythm", "C major · I–V–vi–IV", ChordExerciseHands.Both),
                (16, "G major · I–V–vi–IV · Both hands", "G major · I–V–vi–IV", ChordExerciseHands.Both),
                (17, "C major · I–IV–V–I · Arpeggios · Right hand", "C major · I–IV–V–I · Arpeggios", ChordExerciseHands.Right),
                (18, "C major · I–IV–V–I · Arpeggios · Left hand", "C major · I–IV–V–I · Arpeggios", ChordExerciseHands.Left),
                (19, "C major · I–IV–V–I · Arpeggios · Both hands", "C major · I–IV–V–I · Arpeggios", ChordExerciseHands.Both),
                (20, "C major · I–IV–V–I · Arpeggios · Both hands · Pitch + rhythm", "C major · I–IV–V–I · Arpeggios", ChordExerciseHands.Both),
            ],
            ExerciseLevelCatalog.ChordLevels.Select(level =>
                (level.Number, level.Name, ChordExerciseComposer.GetTitle(level.Exercise), level.Exercise.Hands)));
    }

    [Theory]
    [InlineData(PracticeExerciseKind.NoteReading, 36)]
    [InlineData(PracticeExerciseKind.Scales, 23)]
    [InlineData(PracticeExerciseKind.Chords, 20)]
    public void Evaluate_EveryLevelPlayedRightThreeTimes_PassesThatLevelAndNoOther(PracticeExerciseKind path, int levelCount)
    {
        IReadOnlyList<ExerciseLevel> levels = ExerciseLevelCatalog.GetLevels(path);
        Assert.Equal(levelCount, levels.Count);
        Assert.All(levels, level =>
        {
            SightReadingHistory history = History(Repeat(3, () => Play(level)));

            LevelProgressionReport report = LevelProgression.Evaluate(history, path);

            // The keys come without any delay here, which is not on the beat a timed level asks for.
            Assert.Equal(
                level.IsTimed ? LevelStatus.InProgress : LevelStatus.Passed,
                report.Levels.Single(progress => progress.Level == level).Status);
            Assert.All(
                Enum.GetValues<PracticeExerciseKind>().SelectMany(kind => LevelProgression.Evaluate(history, kind).Levels),
                progress => Assert.Equal(progress.Level == level ? 3 : 0, progress.WindowSessionCount));
        });
    }

    /// <summary>Not even hundreds of runs of the same path, after bad ones of the level itself, take a pass away.</summary>
    [Theory]
    [InlineData(PracticeExerciseKind.NoteReading)]
    [InlineData(PracticeExerciseKind.Scales)]
    [InlineData(PracticeExerciseKind.Chords)]
    public void Evaluate_HundredsOfRunsSinceAPass_KeepTheLevelPassed(PracticeExerciseKind path)
    {
        IReadOnlyList<ExerciseLevel> levels = ExerciseLevelCatalog.GetLevels(path);
        SightReadingSessionSummary other = Play(levels[1], mistakes: 3);
        SightReadingSessionSummary[] runs =
        [
            .. Repeat(3, () => Play(levels[0])),
            .. Repeat(3, () => Play(levels[0], mistakes: 3)),
            .. Repeat(150, () => other with { SessionId = Guid.NewGuid() }),
        ];
        SightReadingHistory history = SightReadingHistory.Empty;
        foreach ((int index, SightReadingSessionSummary run) in runs.Index())
        {
            history = history.WithCompletedSession(run with { CompletedAt = Start.AddHours(index) });
        }

        LevelProgressionReport report = LevelProgression.Evaluate(SightReadingHistory.FromJson(history.ToJson()), path);

        Assert.Equal(LevelStatus.Passed, report.Levels[0].Status);
        Assert.Equal(1, report.PassedLevelCount);
    }

    /// <summary>The rule of every path: 90%, which one wrong note of the fifteen still reaches and one wrong chord of the four does not.</summary>
    [Theory]
    [InlineData(PracticeExerciseKind.Scales, 1, true)]
    [InlineData(PracticeExerciseKind.Scales, 2, false)]
    [InlineData(PracticeExerciseKind.Chords, 0, true)]
    [InlineData(PracticeExerciseKind.Chords, 1, false)]
    public void Evaluate_MistakesInEveryRun_PassWhileNinetyPercentIsRight(PracticeExerciseKind path, int mistakes, bool isPassed)
    {
        ExerciseLevel level = ExerciseLevelCatalog.GetLevels(path)[0];

        LevelProgressionReport report = LevelProgression.Evaluate(History(Repeat(3, () => Play(level, mistakes))), path);

        Assert.Equal(isPassed ? LevelStatus.Passed : LevelStatus.Recommended, report.Levels[0].Status);
        Assert.Equal(isPassed ? 2 : 1, report.Recommended.Level.Number);
    }

    /// <summary>
    /// Runs of the versions that never recorded which way both hands went, how many octaves or how far apart: the notes
    /// they asked for are recorded, and no two versions of a scale ask for the same ones.
    /// </summary>
    [Fact]
    public void ScaleRun_IsKnownByItsNotesAlone()
    {
        Assert.All(ScaleCatalog.Scales, scale =>
        {
            string[] runs =
            [
                .. from hands in Enum.GetValues<ScaleHands>()
                   from octaves in new[] { 1, 2 }
                   from octavesApart in hands == ScaleHands.Together ? new[] { 1, 2 } : [1]
                   select DescribeNotes(PlayScale(scale, hands, octaves, octavesApart)),
            ];

            Assert.Equal(12, runs.Length);
            Assert.Distinct(runs);
        });
    }

    [Fact]
    public void Evaluate_OtherVersionsOfALevelsScale_DoNotCount()
    {
        Scale scale = ScaleCatalog.Scales[0];
        SightReadingHistory history = History(
        [
            PlayScale(scale, ScaleHands.Right, octaves: 2),
            PlayScale(scale, ScaleHands.Together, octavesApart: 2),
            PlayScale(scale, ScaleHands.Convergent),
            PlayScale(ScaleCatalog.Scales.Single(candidate => candidate.Id == "EHarmonicMinorScale"), ScaleHands.Right),
            // A level asks for pitch only or for a steady beat, and for no other grading.
            PlayScale(scale, ScaleHands.Right) with { Mode = NoteReadingMode.PitchAndHold },
        ]);

        Assert.All(
            LevelProgression.Evaluate(history, PracticeExerciseKind.Scales).Levels,
            progress => Assert.Equal(0, progress.WindowSessionCount));
    }

    /// <summary>
    /// A level asks for whole chords or for arpeggios. The same chords played the other way count for the level that asks for
    /// that, if there is one: levels 1 to 3 and 17 to 19 have the same chords.
    /// </summary>
    [Fact]
    public void Evaluate_ChordsOfALevelPlayedTheOtherWay_CountOnlyForTheLevelThatAsksForThat()
    {
        int?[] countedFor = [.. ExerciseLevelCatalog.ChordLevels.Select(level =>
        {
            SightReadingExerciseCoordinator coordinator = CreateCoordinator();
            coordinator.SetChordExercise(level.Exercise with { IsArpeggio = !level.Exercise.IsArpeggio });
            SightReadingSessionSummary run = Play(coordinator, () => coordinator.StartChords(Tolerance));
            return LevelProgression.Evaluate(History([run]), PracticeExerciseKind.Chords).Levels
                .SingleOrDefault(progress => progress.WindowSessionCount > 0)?.Level.Number;
        })];

        Assert.Equal([17, 18, 19, .. Enumerable.Repeat<int?>(null, 13), 1, 2, 3, 3], countedFor);
    }

    /// <summary>What a learner had passed before levels were added between them stays passed, and the first new one comes next.</summary>
    [Fact]
    public void Evaluate_EveryPitchOnlyChordLevelButTheNewOnesPassed_GoesOnWithTheFirstNewOne()
    {
        int[] added = [6, 7, 8, 15, 20];

        LevelProgressionReport report = LevelProgression.Evaluate(
            History(ExerciseLevelCatalog.ChordLevels
                .Where(level => !added.Contains(level.Number))
                .SelectMany(level => Repeat(3, () => Play(level)))),
            PracticeExerciseKind.Chords);

        Assert.Equal(15, report.PassedLevelCount);
        Assert.Equal(6, report.Recommended.Level.Number);
        Assert.Equal(added, report.Levels.Where(level => level.Status != LevelStatus.Passed).Select(level => level.Level.Number));
    }

    /// <summary>The same notes at the learner's own pace are another exercise than on a steady beat.</summary>
    [Fact]
    public void Evaluate_ScalesAndChordsOnASteadyBeat_CountOnlyForTheLevelsThatAskForIt()
    {
        foreach (ExerciseLevel level in ExerciseLevelCatalog.ScaleLevels.Concat<ExerciseLevel>(ExerciseLevelCatalog.ChordLevels)
            .Where(level => level.IsTimed))
        {
            SightReadingSessionSummary played = Play(level);
            SightReadingSessionSummary run = played with
            {
                TimingMistakeCount = 0,
                FirstTryCorrectCount = played.PromptCount,
                TempoBeatsPerMinute = 60,
            };
            LevelProgressionReport steady = LevelProgression.Evaluate(History(Repeat(3, () => run with { SessionId = Guid.NewGuid() })), run.GetKind());
            LevelProgressionReport untimed = LevelProgression.Evaluate(History([run with { Mode = NoteReadingMode.PitchAndOrder }]), run.GetKind());

            LevelProgress passed = Assert.Single(steady.Levels, progress => progress.Status == LevelStatus.Passed);
            Assert.Equal((level, 65), (passed.Level, passed.RecommendedTempoPulsesPerMinute));
            LevelProgress other = Assert.Single(untimed.Levels, progress => progress.WindowSessionCount > 0);
            Assert.Equal((false, $"{other.Level.Name} · Pitch + rhythm"), (other.Level.IsTimed, level.Name));
        }
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void Evaluate_MistakesInArpeggios_PassWhileNinetyPercentOfTheNotesAreRight(int mistakes, bool isPassed)
    {
        ExerciseLevel level = ExerciseLevelCatalog.ChordLevels[16];

        SightReadingSessionSummary run = Play(level, mistakes);

        Assert.Equal(16, run.PromptCount);
        Assert.Equal(
            isPassed,
            Assert.Single(LevelProgression.Evaluate(History([run]), PracticeExerciseKind.Chords).Levels[16].LastRuns).IsPassed);
    }

    [Theory]
    [InlineData(PracticeExerciseKind.NoteReading)]
    [InlineData(PracticeExerciseKind.Scales)]
    [InlineData(PracticeExerciseKind.Chords)]
    public void Evaluate_RetryOfTheMissedNotes_IsNoRunOfTheLevel(PracticeExerciseKind path)
    {
        ExerciseLevel level = ExerciseLevelCatalog.GetLevels(path)[0];
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        StartLevel(coordinator, level);
        Finish(coordinator, mistakes: 2);
        SightReadingSessionSummary whole = coordinator.ConsumeCompletionSummary()!;
        Assert.True(coordinator.RetryMissed(Tolerance));
        Finish(coordinator);
        SightReadingSessionSummary missed = coordinator.ConsumeCompletionSummary()!;
        // "Retry same notes" after it repeats the short exercise.
        coordinator.Retry(Tolerance);
        Finish(coordinator);
        SightReadingSessionSummary again = coordinator.ConsumeCompletionSummary()!;

        LevelProgressionReport report = LevelProgression.Evaluate(History([whole, missed, again]), path);

        Assert.Equal((2, 2), (missed.PromptCount, again.PromptCount));
        Assert.False(Assert.Single(report.Levels[0].LastRuns).IsPassed);
    }

    /// <summary>
    /// Notes just read can be played from memory, so a second run at them shows no reading. A scale or a progression has the
    /// same notes every time. A run stored before this was tracked counts.
    /// </summary>
    [Theory]
    [InlineData(PracticeExerciseKind.NoteReading, true, 1)]
    [InlineData(PracticeExerciseKind.Scales, null, 3)]
    [InlineData(PracticeExerciseKind.Chords, null, 3)]
    public void Evaluate_RetriesOfTheSameNotes_CountOnlyForScalesAndChords(PracticeExerciseKind path, bool? expectedMark, int expectedRuns)
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        ExerciseLevel level = ExerciseLevelCatalog.GetLevels(path)[0];
        SightReadingSessionSummary first = Play(coordinator, () => StartLevel(coordinator, level));
        SightReadingSessionSummary[] again = [.. Repeat(2, () => Play(coordinator, () => coordinator.Retry(Tolerance)))];
        SightReadingSessionSummary next = Play(coordinator, () => StartLevel(coordinator, level));

        int CountRuns(IEnumerable<SightReadingSessionSummary> runs) =>
            LevelProgression.Evaluate(History(runs), path).Levels[0].WindowSessionCount;

        Assert.All(again, run => Assert.Equal(expectedMark, run.IsSameNotesRetry));
        Assert.Equal(expectedRuns, CountRuns([first, .. again]));
        Assert.Equal(3, CountRuns([first, .. again.Select(run => run with { IsSameNotesRetry = null })]));
        Assert.NotEqual(true, next.IsSameNotesRetry);
    }

    [Theory]
    [InlineData(PracticeExerciseKind.Scales)]
    [InlineData(PracticeExerciseKind.Chords)]
    public void Evaluate_RetryOfTheSameScaleOrChords_IsAnotherRunOfTheLevel(PracticeExerciseKind path)
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        StartLevel(coordinator, ExerciseLevelCatalog.GetLevels(path)[0]);
        Finish(coordinator, mistakes: 2);
        SightReadingSessionSummary first = coordinator.ConsumeCompletionSummary()!;
        coordinator.Retry(Tolerance);
        Finish(coordinator);

        LevelProgressionReport report = LevelProgression.Evaluate(History([first, coordinator.ConsumeCompletionSummary()!]), path);

        Assert.Equal([true, false], report.Levels[0].LastRuns.Select(run => run.IsPassed));
    }

    [Theory]
    [InlineData(PracticeExerciseKind.NoteReading)]
    [InlineData(PracticeExerciseKind.Scales)]
    [InlineData(PracticeExerciseKind.Chords)]
    public void ConsumeCompletionSummary_OnlyARunOfTheMissedNotes_SaysItIsARetryOfThem(PracticeExerciseKind path)
    {
        ExerciseLevel level = ExerciseLevelCatalog.GetLevels(path)[0];
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();

        bool?[] isMissedNotesRetry =
        [
            Record(() => StartLevel(coordinator, level)),
            Record(() => coordinator.Retry(Tolerance)),
            Record(() => coordinator.RetryMissed(Tolerance)),
            Record(() => coordinator.Retry(Tolerance)),
            Record(() => coordinator.RetryMissed(Tolerance)),
            Record(() => StartLevel(coordinator, level)),
        ];

        Assert.Equal([false, false, true, true, true, false], isMissedNotesRetry);

        bool? Record(Action start)
        {
            start();
            Finish(coordinator, mistakes: 2);
            return coordinator.ConsumeCompletionSummary()!.IsMissedNotesRetry;
        }
    }

    /// <summary>A drill repeats the few notes the learner misses, so three clean ones say nothing about the range of the level.</summary>
    [Fact]
    public void Evaluate_ThreeCleanWeakNoteDrills_PassNothing()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        ChooseFirstReadingLevel(coordinator);

        SightReadingSessionSummary[] drills = [.. Repeat(3, () => Play(coordinator, () => StartDrill(coordinator)))];

        Assert.Empty(LevelProgression.Evaluate(History(drills)).Levels[0].LastRuns);
    }

    [Fact]
    public void Evaluate_RetryOfTheSameNotesAfterADrill_IsNoRunOfTheLevel()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        ChooseFirstReadingLevel(coordinator);
        SightReadingSessionSummary drill = Play(coordinator, () => StartDrill(coordinator));
        SightReadingSessionSummary again = Play(coordinator, () => coordinator.Retry(Tolerance));

        Assert.Equal(drill.PitchAttempts, again.PitchAttempts);
        Assert.Empty(LevelProgression.Evaluate(History([drill, again])).Levels[0].LastRuns);
    }

    /// <summary>
    /// The next exercise button and the automatic next exercise both generate an ordinary exercise, of the same settings.
    /// </summary>
    [Fact]
    public void Evaluate_NextExercisesAfterADrill_CountAgain()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        ChooseFirstReadingLevel(coordinator);
        SightReadingSessionSummary drill = Play(coordinator, () => StartDrill(coordinator));
        SightReadingSessionSummary[] ordinary = [.. Repeat(3, () => Play(coordinator, () => coordinator.Generate(new Random(3), Tolerance)))];

        LevelProgress level = LevelProgression.Evaluate(History([drill, .. ordinary])).Levels[0];

        Assert.Equal(3, level.WindowSessionCount);
        Assert.Equal(LevelStatus.Passed, level.Status);
    }

    [Theory]
    [InlineData(PracticeExerciseKind.NoteReading)]
    [InlineData(PracticeExerciseKind.Scales)]
    [InlineData(PracticeExerciseKind.Chords)]
    public void ConsumeCompletionSummary_OnlyADrillAndItsRetries_SayItIsAWeakNoteDrill(PracticeExerciseKind next)
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        ChooseFirstReadingLevel(coordinator);

        bool?[] isWeakNoteDrill =
        [
            Record(() => coordinator.Generate(new Random(3), Tolerance)),
            Record(() => StartDrill(coordinator)),
            Record(() => coordinator.Retry(Tolerance)),
            Record(() => coordinator.RetryMissed(Tolerance)),
            Record(() => coordinator.Retry(Tolerance)),
            Record(() => StartLevel(coordinator, ExerciseLevelCatalog.GetLevels(next)[0])),
            Record(() => coordinator.RetryMissed(Tolerance)),
        ];

        Assert.Equal([false, true, true, true, true, false, false], isWeakNoteDrill);

        bool? Record(Action start) => Play(coordinator, start, mistakes: 2).IsWeakNoteDrill;
    }

    /// <summary>Runs stored before retries were marked are still told apart by the notes they asked for.</summary>
    [Theory]
    [InlineData(PracticeExerciseKind.Scales)]
    [InlineData(PracticeExerciseKind.Chords)]
    public void Evaluate_UnmarkedRetryOfTheMissedNotes_IsNoRunOfAScaleOrChordLevel(PracticeExerciseKind path)
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        StartLevel(coordinator, ExerciseLevelCatalog.GetLevels(path)[0]);
        Finish(coordinator, mistakes: 2);
        Assert.True(coordinator.RetryMissed(Tolerance));
        Finish(coordinator);
        SightReadingSessionSummary unmarked = coordinator.ConsumeCompletionSummary()! with { IsMissedNotesRetry = null };

        Assert.Empty(LevelProgression.Evaluate(History([unmarked]), path).Levels[0].LastRuns);
    }

    /// <summary>A run as this browser stored it before scales, chords and later arpeggios had levels.</summary>
    [Theory]
    [InlineData(PracticeExerciseKind.Scales, "CMajorScale", "bass", false, 15, "c3 d3 e3 f3 g3 a3 b3 c4", "2 2 2 2 2 2 2 1", 2)]
    [InlineData(PracticeExerciseKind.Scales, "CMajorScale", "treble", true, 15, "c3 d3 e3 f3 g3 a3 b3 c4 d4 e4 f4 g4 a4 b4 c5", "1 2 2 2 2 2 2 4 2 2 2 2 2 2 1", 3)]
    [InlineData(PracticeExerciseKind.Chords, "C major · I–IV–V–I", "treble", false, 4, "c4", "4", 1)]
    [InlineData(PracticeExerciseKind.Chords, "C major · I–IV–V–I", "bass", false, 4, "c3", "4", 2)]
    [InlineData(PracticeExerciseKind.Chords, "C major · I–IV–V–I", "treble", true, 4, "c3 c4", "4 4", 3)]
    [InlineData(PracticeExerciseKind.Chords, "C major · I–IV–V–I · Arpeggios", "treble", false, 16, "c4 d5 e4 f4 g4 a4 b4 c5", "2 1 4 1 3 2 2 1", 17)]
    [InlineData(PracticeExerciseKind.Chords, "C major · I–IV–V–I · Arpeggios", "bass", false, 16, "c3 d4 e3 f3 g3 a3 b3 c4", "2 1 4 1 3 2 2 1", 18)]
    [InlineData(PracticeExerciseKind.Chords, "C major · I–IV–V–I · Arpeggios", "treble", true, 16, "c3 f3 g3 c4 d5 e4 f4 g4 a4 b4 c5", "2 1 1 2 1 4 1 3 2 2 1", 19)]
    public void Evaluate_RunsStoredBeforeTheLevelsExisted_Count(
        PracticeExerciseKind path,
        string presetId,
        string staff,
        bool isGrandStaff,
        int promptCount,
        string pitches,
        string attempts,
        int expectedLevel)
    {
        string pitchAttempts = string.Join(',', pitches.Split(' ').Zip(attempts.Split(' '), (pitch, count) =>
            $$"""{"pitch":{"letter":"{{pitch[0]}}","alter":0,"octave":{{pitch[1]}}},"correctFirstTryCount":{{count}},"attemptCount":{{count}}}"""));
        string json = $$"""
            [{"schemaVersion":3,"sessionId":"5b0e8c2e-6f0e-4b1c-9d7c-0a4d2f6e9b11","completedAt":"2026-12-15T18:00:00+00:00",
              "presetId":"{{presetId}}","staff":"{{staff}}","mode":"pitchAndOrder","promptCount":{{promptCount}},"elapsedTime":"00:00:20",
              "firstTryCorrectCount":{{promptCount}},"wrongAttemptCount":0,"pitchAttempts":[{{pitchAttempts}}],"rhythmPreset":"Fixed",
              "isGrandStaff":{{(isGrandStaff ? "true" : "false")}},"tempoBeatsPerMinute":60,"pitchFirstTryCorrectCount":{{promptCount}},
              "timingMistakeCount":0}]
            """;

        LevelProgressionReport report = LevelProgression.Evaluate(SightReadingHistory.FromJson(json), path);

        Assert.Equal(expectedLevel, Assert.Single(report.Levels, progress => progress.WindowSessionCount == 1).Level.Number);
    }

    private static IEnumerable<SightReadingSessionSummary> Repeat(int count, Func<SightReadingSessionSummary> play) =>
        Enumerable.Range(0, count).Select(_ => play());

    private static SightReadingHistory History(IEnumerable<SightReadingSessionSummary> runs) =>
        SightReadingHistory.Empty.MergedWith(runs.Select((run, index) => run with { CompletedAt = Start.AddHours(index) }));

    private static SightReadingSessionSummary Play(ExerciseLevel level, int mistakes = 0)
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        StartLevel(coordinator, level);
        Finish(coordinator, mistakes);
        return coordinator.ConsumeCompletionSummary()!;
    }

    private static SightReadingSessionSummary Play(SightReadingExerciseCoordinator coordinator, Action start, int mistakes = 0)
    {
        start();
        Finish(coordinator, mistakes);
        return coordinator.ConsumeCompletionSummary()!;
    }

    private static SightReadingSessionSummary PlayScale(Scale scale, ScaleHands hands, int octaves = 1, int octavesApart = 1)
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetScale(scale);
        coordinator.SetScaleHands(hands);
        coordinator.SetScaleOctaves(octaves);
        coordinator.SetScaleOctavesApart(octavesApart);
        coordinator.StartScale(Tolerance);
        Finish(coordinator);
        return coordinator.ConsumeCompletionSummary()!;
    }

    /// <summary>The settings of the first reading level, with the pattern a drill needs.</summary>
    private static void ChooseFirstReadingLevel(SightReadingExerciseCoordinator coordinator)
    {
        coordinator.SetPromptCountOption(8);
        coordinator.SetMotion(SightReadingMotion.Random);
    }

    private static void StartDrill(SightReadingExerciseCoordinator coordinator) =>
        coordinator.GenerateWeaknessDrill(
            new Random(2),
            Tolerance,
            [new NoteMastery(new Pitch(NoteLetter.G, 0, 4), Staff.Treble, AttemptCount: 6, CorrectFirstTryCount: 0, MedianResponseTime: null, WeaknessScore: 1)]);

    private static void StartLevel(SightReadingExerciseCoordinator coordinator, ExerciseLevel level) =>
        coordinator.GenerateRecommended(new Random(1), Tolerance, new LevelRecommendation(level, null));

    private static SightReadingExerciseCoordinator CreateCoordinator()
    {
        var time = new FakeTimeProvider(Start);
        return new SightReadingExerciseCoordinator(new NoteReadingSession(time), time);
    }

    /// <summary>Plays the exercise on the staff, with a wrong key first on as many prompts as there are mistakes.</summary>
    private static void Finish(SightReadingExerciseCoordinator coordinator, int mistakes = 0)
    {
        for (int prompt = 0; coordinator.Phase == SightReadingExercisePhase.Active; prompt++)
        {
            if (prompt < mistakes)
            {
                coordinator.Session.Check(WrongKey);
                coordinator.Session.Release(WrongKey);
            }

            Pitch[] keys = coordinator.Session.ExpectedNotes.Select(note => note.Pitch).ToArray();
            foreach (Pitch key in keys)
            {
                coordinator.Session.Check(key);
            }

            foreach (Pitch key in keys)
            {
                coordinator.Session.Release(key);
            }
        }

        Assert.Equal(SightReadingExercisePhase.Review, coordinator.Phase);
    }

    private static string DescribeNotes(SightReadingSessionSummary run) =>
        string.Join(' ', run.PitchAttempts.OrderBy(attempt => attempt.Pitch.MidiNumber).Select(attempt => $"{attempt.Pitch}x{attempt.AttemptCount}"));
}
