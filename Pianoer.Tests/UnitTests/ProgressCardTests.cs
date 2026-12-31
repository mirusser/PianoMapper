using Microsoft.Extensions.Time.Testing;
using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Practice;

namespace Pianoer.Tests.UnitTests;

/// <summary>The figures on the Progress card, all read at noon on Tuesday 22 December 2026, an hour ahead of UTC.</summary>
public sealed class ProgressCardTests
{
    private static readonly Pitch C4 = new(NoteLetter.C, 0, 4);
    private static readonly Pitch D4 = new(NoteLetter.D, 0, 4);
    private static readonly Pitch E4 = new(NoteLetter.E, 0, 4);
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 11, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Build_NoRuns_SaysSoAndOffersTheFirstLevelWithoutAnyFigures()
    {
        ProgressCardView card = Build();

        Assert.Equal("No runs yet", card.Summary);
        Assert.False(card.HasRuns);
        Assert.Equal(1, card.NextSteps[PracticeExerciseKind.NoteReading].Level.Number);
        Assert.Equal("Level 1 of 36", card.NextSteps[PracticeExerciseKind.NoteReading].Detail);
        Assert.Empty(card.NextSteps[PracticeExerciseKind.NoteReading].Runs);
        Assert.Empty(card.WeakNotes);
        Assert.All(card.ThenAndNow, row => Assert.Null(row.First));
        Assert.Null(card.OffTheBeat);
        Assert.Null(card.WrongKeys);
        Assert.Empty(card.Runs);
    }

    [Fact]
    public void Summary_CountsTheDaysPractisedInTheLastSevenByTheLearnersClock()
    {
        ProgressCardView card = Build(
            Run(DaysAgo(0)),
            Run(DaysAgo(1)),
            Run(DaysAgo(1).AddMinutes(5)),
            // 23:30 UTC on the 15th is already the 16th for the learner, the first of the last seven days.
            Run(new DateTimeOffset(2026, 12, 15, 23, 30, 0, TimeSpan.Zero)),
            Run(new DateTimeOffset(2026, 12, 15, 20, 0, 0, TimeSpan.Zero)));

        Assert.Equal("Practised on 3 of the last 7 days", card.Summary);
    }

    [Fact]
    public void NextStep_PitchOnlyLevel_ShowsTheRuleAndItsRunsOldestFirst()
    {
        ProgressCardView card = Build(
            Run(DaysAgo(3), pitchCorrect: 15, promptCount: 16),
            Run(DaysAgo(1), pitchCorrect: 7));

        Assert.Equal("Five notes · Treble · Pitch only", card.NextSteps[PracticeExerciseKind.NoteReading].Level.Name);
        Assert.Equal("passes at 90% in all three", card.NextSteps[PracticeExerciseKind.NoteReading].Rule);
        Assert.Equal(
            [new NextStepRun(true, "15 of 16", "Sat 19 Dec"), new NextStepRun(false, "7 of 8", "Yesterday")],
            card.NextSteps[PracticeExerciseKind.NoteReading].Runs);
    }

    [Fact]
    public void Build_RetryOfTheMissedNotes_CountsForEverythingButTheLevel()
    {
        ProgressCardView card = Build(
            Run(DaysAgo(1), pitchCorrect: 5, attempts: [new NoteAttemptSummary(C4, Staff.Treble, 5, 1, 0, null)]),
            Run(DaysAgo(0), pitchCorrect: 3, promptCount: 3, attempts: [new NoteAttemptSummary(C4, Staff.Treble, 3, 3, 0, null)]) with
            {
                IsMissedNotesRetry = true,
            });

        Assert.Equal([new NextStepRun(false, "5 of 8", "Yesterday")], card.NextSteps[PracticeExerciseKind.NoteReading].Runs);
        Assert.Equal("Practised on 2 of the last 7 days", card.Summary);
        Assert.Equal([new SessionScore(3, 3), new SessionScore(5, 8)], card.Runs.Select(run => run.Pitch!.Value));
        Assert.Equal("4 of 8 right", Assert.Single(card.WeakNotes).Figure);
        Assert.Equal(("63%", "100%"), (card.ThenAndNow[0].First, card.ThenAndNow[0].Latest));
        Assert.Equal(["63%", "100%"], Chart(card, PracticeExerciseKind.NoteReading, "Pitch").Points.Select(point => point.Value));
    }

    [Fact]
    public void Build_WeakNoteDrill_CountsForEverythingButTheLevel()
    {
        ProgressCardView card = Build(
            Run(DaysAgo(1), pitchCorrect: 5, attempts: [new NoteAttemptSummary(C4, Staff.Treble, 5, 1, 0, null)]),
            Run(DaysAgo(0), pitchCorrect: 6, attempts: [new NoteAttemptSummary(C4, Staff.Treble, 6, 4, 0, null)]) with
            {
                IsWeakNoteDrill = true,
            });

        Assert.Equal([new NextStepRun(false, "5 of 8", "Yesterday")], card.NextSteps[PracticeExerciseKind.NoteReading].Runs);
        Assert.Equal("Practised on 2 of the last 7 days", card.Summary);
        Assert.Equal([new SessionScore(6, 8), new SessionScore(5, 8)], card.Runs.Select(run => run.Pitch!.Value));
        Assert.Equal("5 of 11 right", Assert.Single(card.WeakNotes).Figure);
        Assert.Equal(("63%", "75%"), (card.ThenAndNow[0].First, card.ThenAndNow[0].Latest));
        Assert.Equal(["63%", "75%"], Chart(card, PracticeExerciseKind.NoteReading, "Pitch").Points.Select(point => point.Value));
    }

    [Fact]
    public void NextStep_RhythmOnlyLevel_CountsNotesOnTimeAndNamesTheTempo()
    {
        NoteReadingLevel level = ExerciseLevelCatalog.NoteReadingLevels[6];
        ProgressCardView card = Build(
        [
            .. PassingRuns(ExerciseLevelCatalog.NoteReadingLevels.Take(6)),
            RunOf(level, DaysAgo(0)) with { FirstTryCorrectCount = 6, EarlyCount = 1, LateCount = 1 },
        ]);

        Assert.Equal(level, card.NextSteps[PracticeExerciseKind.NoteReading].Level);
        Assert.StartsWith("Level 7 of 36 · ♩ = ", card.NextSteps[PracticeExerciseKind.NoteReading].Detail);
        Assert.Equal("passes at 80% on time in all three", card.NextSteps[PracticeExerciseKind.NoteReading].Rule);
        Assert.Equal([new NextStepRun(false, "6 of 8", "on time · Today")], card.NextSteps[PracticeExerciseKind.NoteReading].Runs);
    }

    [Fact]
    public void NextStep_LevelThatAlsoGradesTime_ShowsBothCounts()
    {
        NoteReadingLevel rhythm = ExerciseLevelCatalog.NoteReadingLevels[9];
        NoteReadingLevel hold = ExerciseLevelCatalog.NoteReadingLevels[18];

        ProgressCardView rhythmCard = Build(
        [
            .. PassingRuns(ExerciseLevelCatalog.NoteReadingLevels.Take(9)),
            RunOf(rhythm, DaysAgo(0)) with { TimingMistakeCount = 1, LateCount = 1 },
        ]);
        ProgressCardView holdCard = Build(PassingRuns(ExerciseLevelCatalog.NoteReadingLevels.Take(18)));

        Assert.Equal("passes at 90% pitch and 80% on time in all three", rhythmCard.NextSteps[PracticeExerciseKind.NoteReading].Rule);
        Assert.Equal([new NextStepRun(true, "8 of 8", "7 of 8 on time · Today")], rhythmCard.NextSteps[PracticeExerciseKind.NoteReading].Runs);
        Assert.Equal(hold, holdCard.NextSteps[PracticeExerciseKind.NoteReading].Level);
        Assert.Equal("passes at 90% pitch and 80% on time and held in all three", holdCard.NextSteps[PracticeExerciseKind.NoteReading].Rule);
    }

    [Fact]
    public void NextStep_ScalesAndChords_HaveTheirOwnLevelRuleAndRuns()
    {
        SightReadingSessionSummary scale = Run(DaysAgo(1), pitchCorrect: 14, promptCount: 15) with
        {
            PresetId = "CMajorScale",
            PitchAttempts = [.. "CDEFGAB".Select(letter => Attempts(letter, 4, 2)), Attempts('C', 5, 1)],
        };
        ProgressCardView card = Build(scale, Run(DaysAgo(0), pitchCorrect: 3, promptCount: 4) with { PresetId = "C major · I–IV–V–I" });

        NextStepView scales = card.NextSteps[PracticeExerciseKind.Scales];
        Assert.Equal(("C major · Right hand", "Level 1 of 23 · 1 octave", "passes at 90% in all three"), (scales.Level.Name, scales.Detail, scales.Rule));
        Assert.Equal([new NextStepRun(true, "14 of 15", "Yesterday")], scales.Runs);
        NextStepView chords = card.NextSteps[PracticeExerciseKind.Chords];
        Assert.Equal(
            ("C major · I–IV–V–I · Right hand", "Level 1 of 20", "passes at 4 of 4 chords in all three"),
            (chords.Level.Name, chords.Detail, chords.Rule));
        Assert.Equal([new NextStepRun(false, "3 of 4", "Today")], chords.Runs);

        static PitchAttemptSummary Attempts(char letter, int octave, int count) =>
            new(new Pitch(Enum.Parse<NoteLetter>($"{letter}"), 0, octave), count, count);
    }

    /// <summary>
    /// A learner who had passed every level of whole chords is offered the arpeggios next. Their notes are counted one by one, so
    /// the rule is the percentage of the other single notes.
    /// </summary>
    [Fact]
    public void NextStep_EveryWholeChordLevelPassed_IsTheFirstArpeggioLevelCountedInNotes()
    {
        SightReadingSessionSummary[] wholeChords = [.. ExerciseLevelCatalog.ChordLevels.Take(16).SelectMany(level => Enumerable.Range(0, 3)
            .Select(repeat => Run(DaysAgo(30 - level.Number).AddMinutes(repeat), level.PromptCount, level.PromptCount) with
            {
                PresetId = ChordExerciseComposer.GetTitle(level.Exercise),
                Staff = level.Exercise.TriadStaff,
                IsGrandStaff = level.Exercise.IsGrandStaff,
                Mode = level.Mode,
            }))];

        ProgressViews views = BuildViews(
        [
            .. wholeChords,
            Run(DaysAgo(1), pitchCorrect: 15, promptCount: 16) with { PresetId = "C major · I–IV–V–I · Arpeggios" },
        ]);

        LevelProgressionReport path = views.Paths[PracticeExerciseKind.Chords];
        Assert.Equal((16, 20), (path.PassedLevelCount, path.Levels.Count));
        NextStepView next = views.Card.NextSteps[PracticeExerciseKind.Chords];
        Assert.Equal(
            ("C major · I–IV–V–I · Arpeggios · Right hand", "Level 17 of 20", "passes at 90% in all three"),
            (next.Level.Name, next.Detail, next.Rule));
        Assert.Equal([new NextStepRun(true, "15 of 16", "Yesterday")], next.Runs);
    }

    /// <summary>On a steady beat the scale or the chords have to be right and on time.</summary>
    [Fact]
    public void NextStep_ScalesAndChordsOnASteadyBeat_NameTheTempoAndTheTiming()
    {
        ScaleLevel scale = ExerciseLevelCatalog.ScaleLevels.First(level => level.IsTimed);
        ChordLevel chords = ExerciseLevelCatalog.ChordLevels.First(level => level.IsTimed);
        LevelProgressionReport Report(ExerciseLevel level) =>
            new([new LevelProgress(level, LevelStatus.Recommended, [], null, null, 65)], new LevelRecommendation(level, 65), false);

        ProgressCardView card = ProgressCardBuilder.Build(
            SightReadingHistory.Empty,
            new Dictionary<PracticeExerciseKind, LevelProgressionReport>
            {
                [PracticeExerciseKind.Scales] = Report(scale),
                [PracticeExerciseKind.Chords] = Report(chords),
            },
            [],
            [],
            TimeProvider.System);

        Assert.Equal(
            ("Level 4 of 1 · 1 octave · ♩ = 65", "passes at 90% pitch and 80% on time in all three"),
            (card.NextSteps[PracticeExerciseKind.Scales].Detail, card.NextSteps[PracticeExerciseKind.Scales].Rule));
        Assert.Equal(
            ("Level 8 of 1 · ♩ = 65", "passes at 4 of 4 chords and 80% on time in all three"),
            (card.NextSteps[PracticeExerciseKind.Chords].Detail, card.NextSteps[PracticeExerciseKind.Chords].Rule));
    }

    [Fact]
    public void WeakNotes_AreTheFirstFiveNotesTheDrillPractises()
    {
        NoteAttemptSummary[] attempts = Enum.GetValues<NoteLetter>()
            .Select((letter, index) => new NoteAttemptSummary(new Pitch(letter, 0, 4), Staff.Treble, 10, index, 0, null))
            .ToArray();

        ProgressViews views = BuildViews(Run(DaysAgo(0), attempts: attempts));

        Assert.Equal(7, views.WeakNotes.Count);
        Assert.Equal(views.WeakNotes.Take(5).Select(note => note.Pitch), views.Card.WeakNotes.Select(note => note.Pitch));
        Assert.True(views.Card.HasRankedNotes);
    }

    [Fact]
    public void WeakNotes_OftenMissedNote_ShowsAllTriesAndTheLastFiveRunsThatAskedForIt()
    {
        SightReadingSessionSummary[] runs = Enumerable.Range(0, 7)
            .Select(index => Run(
                DaysAgo(7 - index),
                attempts: [new NoteAttemptSummary(C4, Staff.Bass, 2, index < 4 ? 0 : 2, 0, null)]))
            .ToArray();

        WeakNoteView note = Assert.Single(Build(runs).WeakNotes);

        Assert.Equal((C4, Staff.Bass, "C4"), (note.Pitch, note.Staff, note.Name));
        Assert.Equal("6 of 14 right", note.Figure);
        // The oldest two of the seven runs are left out: 2 misses, 2 misses, then 3 clean runs.
        Assert.Equal("lately 6 of 10", note.Comparison);
    }

    [Fact]
    public void WeakNotes_PerfectScaleRunsAfterReadingThemWrong_ChangeNeitherTheListNorItsFigures()
    {
        SightReadingSessionSummary[] reading = Enumerable.Range(0, 6)
            .Select(index => Run(DaysAgo(20 - index), attempts: [new NoteAttemptSummary(C4, Staff.Treble, 2, index % 2, 0, null)]))
            .ToArray();
        SightReadingSessionSummary[] scales = Enumerable.Range(0, 10)
            .Select(index => Run(DaysAgo(10 - index), attempts: [new NoteAttemptSummary(C4, Staff.Treble, 2, 2, 0, null)]) with
            {
                PresetId = "CMajorScale",
            })
            .ToArray();

        WeakNoteView note = Assert.Single(Build([.. reading, .. scales]).WeakNotes);

        Assert.Equal(("3 of 12 right", "lately 3 of 10"), (note.Figure, note.Comparison));
    }

    [Fact]
    public void WeakNotes_AskedInFiveRunsOrFewer_AreNotComparedWithTheSameRuns()
    {
        WeakNoteView note = Assert.Single(Build(
            Run(DaysAgo(1), attempts: [new NoteAttemptSummary(C4, Staff.Bass, 3, 1, 0, null)]),
            Run(DaysAgo(0), attempts: [new NoteAttemptSummary(C4, Staff.Bass, 3, 1, 0, null)])).WeakNotes);

        Assert.Equal("2 of 6 right", note.Figure);
        Assert.Null(note.Comparison);
    }

    [Fact]
    public void WeakNotes_SlowNote_ShowsItsTimeNextToTheLearnersUsualOne()
    {
        WeakNoteView note = Assert.Single(Build(Run(
            DaysAgo(0),
            attempts:
            [
                new NoteAttemptSummary(C4, Staff.Treble, 5, 5, 5, 10_000),
                new NoteAttemptSummary(D4, Staff.Treble, 5, 5, 5, 10_000),
                new NoteAttemptSummary(new Pitch(NoteLetter.F, 1, 4), Staff.Treble, 5, 5, 5, 27_000),
            ])).WeakNotes);

        Assert.Equal("F♯4", note.Name);
        Assert.Equal("5.4 s to find", note.Figure);
        Assert.Equal("usually 2.0 s", note.Comparison);
    }

    [Fact]
    public void WeakNotes_OlderRunsWithoutAStaff_AreDrawnWherePianistsReadThemAndSayNoStaff()
    {
        SightReadingSessionSummary older = Run(DaysAgo(1)) with
        {
            SchemaVersion = SightReadingSessionSummary.LegacySchemaVersion,
            PitchAttempts = [new PitchAttemptSummary(C4, 0, 5), new PitchAttemptSummary(new Pitch(NoteLetter.B, 0, 3), 0, 5)],
            NoteAttempts = null,
            Confusions = null,
        };

        IReadOnlyList<WeakNoteView> notes = Build(older).WeakNotes;

        Assert.Equal([Staff.Bass, Staff.Treble], notes.Select(note => note.Staff));
        Assert.All(notes, note => Assert.False(note.IsStaffRecorded));
    }

    [Fact]
    public void WeakNotes_EnoughTriesButNothingWeak_IsToldApartFromTooFewTries()
    {
        Assert.False(Build(Run(DaysAgo(0), attempts: [new NoteAttemptSummary(C4, Staff.Treble, 4, 0, 0, null)])).HasRankedNotes);
        Assert.True(Build(Run(DaysAgo(0), attempts: [new NoteAttemptSummary(C4, Staff.Treble, 9, 9, 0, null)])).HasRankedNotes);
    }

    [Fact]
    public void ThenAndNow_ComparesTheOldestRunsWithAsManyNewestOnesWithoutSharingAny()
    {
        ProgressCardView card = Build(
            Run(DaysAgo(5), pitchCorrect: 2, promptCount: 8),
            Run(DaysAgo(4), pitchCorrect: 16, promptCount: 16),
            // The odd one in the middle belongs to neither side.
            Run(DaysAgo(3), pitchCorrect: 0),
            Run(DaysAgo(2), pitchCorrect: 8),
            Run(DaysAgo(1), pitchCorrect: 7));

        ThenAndNowRow pitch = card.ThenAndNow[0];

        Assert.Equal("Pitch", pitch.Name);
        Assert.Equal(2, pitch.RunsEach);
        // Notes are pooled, so 18 of 24 is 75%, not the average of 25% and 100%.
        Assert.Equal(("75%", "94%"), (pitch.First, pitch.Latest));
        Assert.Equal((75, 93.75), (pitch.FirstPercent, pitch.LatestPercent));
    }

    [Fact]
    public void ThenAndNow_ManyRuns_UsesTenOfEach()
    {
        SightReadingSessionSummary[] runs = Enumerable.Range(0, 30)
            .Select(index => Run(DaysAgo(30 - index), pitchCorrect: index < 10 ? 4 : index < 20 ? 0 : 8))
            .ToArray();

        ThenAndNowRow pitch = Build(runs).ThenAndNow[0];

        Assert.Equal((10, "50%", "100%"), (pitch.RunsEach, pitch.First, pitch.Latest));
    }

    [Fact]
    public void ThenAndNow_OneRun_HasNothingToCompareItWith()
    {
        Assert.All(
            Build(TimedRun(DaysAgo(0))).ThenAndNow,
            row => Assert.Equal((0, null, null, null, null), (row.RunsEach, row.First, row.Latest, row.FirstPercent, row.LatestPercent)));
    }

    [Fact]
    public void ThenAndNow_OnTimeAndHeld_ComeFromTheRunsThatGradeThem()
    {
        IReadOnlyList<ThenAndNowRow> rows = Build(
            TimedRun(DaysAgo(2)) with { EarlyCount = 2, LateCount = 2, TooShortCount = 1, TooLongCount = 0 },
            Run(DaysAgo(1)),
            TimedRun(DaysAgo(0)) with { EarlyCount = 0, LateCount = 2, TooShortCount = 0, TooLongCount = 0 }).ThenAndNow;

        Assert.Equal(["Pitch", "On time", "Held", "Finding a note"], rows.Select(row => row.Name));
        Assert.Equal((1, "50%", "75%"), (rows[1].RunsEach, rows[1].First, rows[1].Latest));
        Assert.Equal((1, "88%", "100%"), (rows[2].RunsEach, rows[2].First, rows[2].Latest));
    }

    [Fact]
    public void ThenAndNow_FindingANote_AveragesOverNotesInSeconds()
    {
        ThenAndNowRow speed = Build(
            Run(DaysAgo(1), attempts: [new NoteAttemptSummary(C4, Staff.Treble, 8, 8, 8, 32_000)]),
            Run(DaysAgo(0), attempts:
            [
                new NoteAttemptSummary(C4, Staff.Treble, 2, 2, 2, 2_000),
                new NoteAttemptSummary(D4, Staff.Treble, 6, 6, 6, 18_000),
                // Never timed, so it says nothing about speed.
                new NoteAttemptSummary(E4, Staff.Treble, 1, 1, 0, null),
            ])).ThenAndNow[3];

        Assert.Equal(("4.0 s", "2.5 s"), (speed.First, speed.Latest));
        Assert.Null(speed.FirstPercent);
    }

    [Fact]
    public void ThenAndNow_GuidedScalesAndChordsAndRhythmOnlyRuns_AreNotPitchReading()
    {
        ProgressCardView card = Build(
            Run(DaysAgo(4)) with { PresetId = "CMajorScale", PitchFirstTryCorrectCount = 0 },
            Run(DaysAgo(3)) with { PresetId = "C major · I–IV–V–I", PitchFirstTryCorrectCount = 0 },
            Run(DaysAgo(2)) with { Mode = NoteReadingMode.RhythmOnly, EarlyCount = 0, LateCount = 0 },
            Run(DaysAgo(1), pitchCorrect: 4));

        Assert.Equal(0, card.ThenAndNow[0].RunsEach);
    }

    [Fact]
    public void OffTheBeat_AddsUpTheRunsGradedOnTheBeatOnly()
    {
        ProgressCardView card = Build(
            TimedRun(DaysAgo(3)) with { EarlyCount = 3, LateCount = 1 },
            Run(DaysAgo(2)) with { Mode = NoteReadingMode.RhythmOnly, EarlyCount = 2, LateCount = 0 },
            // Hold only never checks the beat, so its zeros are not good timing.
            Run(DaysAgo(1)) with { Mode = NoteReadingMode.PitchAndHold, EarlyCount = 0, LateCount = 0 });

        Assert.Equal(new BeatMisses(5, 1), card.OffTheBeat);
        Assert.Null(Build(Run(DaysAgo(1)) with { Mode = NoteReadingMode.PitchAndHold }).OffTheBeat);
        Assert.Null(Build(TimedRun(DaysAgo(1)) with { EarlyCount = null }).OffTheBeat);
    }

    [Fact]
    public void WrongKeys_IsTheCommonestHabit()
    {
        ProgressCardView card = Build(
            Run(DaysAgo(1)) with { Confusions = [new ConfusionSummary(C4, D4, Staff.Bass, 4), new ConfusionSummary(E4, C4, Staff.Treble, 3)] });

        Assert.Equal((Staff.Bass, 4), (card.WrongKeys!.Staff, card.WrongKeys.Count));
    }

    [Fact]
    public void Runs_AreEveryRunNewestFirstWithTheDayOnItsFirstRowOnly()
    {
        IReadOnlyList<RunView> runs = Build(
            Run(new DateTimeOffset(2025, 12, 31, 12, 0, 0, TimeSpan.Zero)),
            Run(new DateTimeOffset(2026, 12, 20, 17, 20, 0, TimeSpan.Zero)),
            Run(new DateTimeOffset(2026, 12, 21, 17, 9, 0, TimeSpan.Zero)),
            Run(new DateTimeOffset(2026, 12, 21, 17, 16, 0, TimeSpan.Zero)),
            Run(new DateTimeOffset(2026, 12, 22, 7, 5, 0, TimeSpan.Zero))).Runs;

        Assert.Equal(["Today", "Yesterday", null, "Sun 20 Dec", "Wed 31 Dec 2025"], runs.Select(run => run.Day));
        Assert.Equal(["08:05", "18:16", "18:09", "18:20", "13:00"], runs.Select(run => run.Time));
    }

    [Fact]
    public void Runs_ShowWhatEachRunGradedAndLeaveTheRestOut()
    {
        IReadOnlyList<RunView> runs = Build(
            Run(DaysAgo(3)) with
            {
                SchemaVersion = SightReadingSessionSummary.LegacySchemaVersion,
                Mode = NoteReadingMode.PitchAndHold,
                RhythmPreset = null,
                IsGrandStaff = null,
                PitchFirstTryCorrectCount = null,
                TimingMistakeCount = null,
                EarlyCount = null,
                LateCount = null,
                TooShortCount = null,
                TooLongCount = null,
                NoteAttempts = null,
                Confusions = null,
            },
            Run(DaysAgo(2)) with
            {
                Mode = NoteReadingMode.RhythmOnly,
                RhythmPreset = "Basic",
                TempoBeatsPerMinute = 60,
                FirstTryCorrectCount = 7,
                EarlyCount = 1,
                LateCount = 0,
            },
            TimedRun(DaysAgo(1)) with { EarlyCount = 1, LateCount = 2, TooShortCount = 1, TooLongCount = 0 }).Runs;

        Assert.Equal(
            ("Five notes · Treble", "Pitch + hold + rhythm · Basic 4/4 · ♩ = 70", new SessionScore(8, 8), new SessionScore(5, 8), new SessionScore(7, 8), "1:05"),
            (runs[0].Name, runs[0].Details, runs[0].Pitch, runs[0].OnTime, runs[0].Held, runs[0].Elapsed));
        Assert.Equal(
            ("Rhythm only", "Treble · Basic 4/4 · ♩ = 60", null, new SessionScore(7, 8), null),
            (runs[1].Name, runs[1].Details, runs[1].Pitch, runs[1].OnTime, runs[1].Held));
        Assert.Equal(
            ("Five notes · Treble", "Pitch + hold · older session", null, null, null),
            (runs[2].Name, runs[2].Details, runs[2].Pitch, runs[2].OnTime, runs[2].Held));
    }

    /// <summary>A retry of a drill's missed notes is both, and the retry is what the learner chose last.</summary>
    [Theory]
    [InlineData(true, false, "Drill")]
    [InlineData(false, true, "Retry")]
    [InlineData(true, true, "Retry")]
    [InlineData(false, false, null)]
    [InlineData(null, null, null)]
    public void Runs_OnlyADrillOrARetryOfMissedNotes_HasALabel(bool? isWeakNoteDrill, bool? isMissedNotesRetry, string? expected)
    {
        ProgressCardView card = Build(
            Run(DaysAgo(1)) with { IsWeakNoteDrill = isWeakNoteDrill, IsMissedNotesRetry = isMissedNotesRetry });

        Assert.Equal(expected, Assert.Single(card.Runs).Label);
    }

    [Fact]
    public void Charts_PoolEachDaysRunsAndShareOneTimeAxis()
    {
        ProgressCardView card = Build(
            Run(DaysAgo(10), pitchCorrect: 4),
            Run(DaysAgo(10).AddMinutes(5), pitchCorrect: 12, promptCount: 12),
            Run(DaysAgo(5), pitchCorrect: 8),
            Run(DaysAgo(0)) with { PresetId = "CMajorScale" });

        ProgressChart pitch = Chart(card, PracticeExerciseKind.NoteReading, "Pitch");

        Assert.Equal(("12 Dec", "22 Dec"), (card.ChartsFrom, card.ChartsTo));
        Assert.Equal(
            [new ProgressChartPoint(0, 0.8, "80%", "Sat 12 Dec · 16 of 20"), new ProgressChartPoint(0.5, 1, "100%", "Thu 17 Dec · 8 of 8")],
            pitch.Points);
        Assert.Equal(["100%", "50%", "0%"], pitch.Scale);
        Assert.Equal(1, Chart(card, PracticeExerciseKind.Scales, "Pitch").Points.Single().Position);
    }

    [Fact]
    public void Charts_PassLines_AreOnNoteReadingOnly()
    {
        ProgressCardView card = Build(Run(DaysAgo(1)), Run(DaysAgo(0)) with { PresetId = "CMajorScale" });

        Assert.Equal([90, 80, 80, null], card.Charts[PracticeExerciseKind.NoteReading].Select(chart => chart.GoalPercent));
        Assert.All(card.Charts[PracticeExerciseKind.Scales], chart => Assert.Null(chart.GoalPercent));
        Assert.Equal(
            Enum.GetValues<PracticeExerciseKind>(),
            card.Charts.Keys.Order());
    }

    [Fact]
    public void Charts_FindingANote_ScalesToAnEvenNumberOfSecondsSharedByEveryKind()
    {
        ProgressCardView card = Build(
            Run(DaysAgo(1), attempts: [new NoteAttemptSummary(C4, Staff.Treble, 8, 8, 8, 32_800)]),
            Run(DaysAgo(0), attempts: [new NoteAttemptSummary(C4, Staff.Treble, 8, 8, 8, 12_000)]) with { PresetId = "CMajorScale" });

        ProgressChart reading = Chart(card, PracticeExerciseKind.NoteReading, "Finding a note");
        ProgressChart scales = Chart(card, PracticeExerciseKind.Scales, "Finding a note");

        Assert.Equal(["6 s", "3 s", "0 s"], reading.Scale);
        Assert.Equal(reading.Scale, scales.Scale);
        Assert.Equal(("4.1 s", "Yesterday · 8 notes"), (reading.Points[0].Value, reading.Points[0].Detail));
        Assert.Equal(0.25, scales.Points[0].Height);
    }

    [Fact]
    public void Charts_OnePracticeDay_PutsItsPointInTheMiddleAndNamesTheDayOnce()
    {
        ProgressCardView card = Build(Run(DaysAgo(0)), Run(DaysAgo(0).AddMinutes(5)));

        Assert.Equal(0.5, Chart(card, PracticeExerciseKind.NoteReading, "Pitch").Points.Single().Position);
        Assert.Equal(("22 Dec", null), (card.ChartsFrom, card.ChartsTo));
    }

    [Fact]
    public void Charts_NothingToDraw_SayWhatIsMissing()
    {
        ProgressCardView pitchOnly = Build(Run(DaysAgo(0)));
        ProgressCardView rhythmOnly = Build(Run(DaysAgo(0)) with { Mode = NoteReadingMode.RhythmOnly });

        Assert.Equal(
            ["No runs", "No timed runs", "No timed runs", "No runs"],
            pitchOnly.Charts[PracticeExerciseKind.Chords].Select(chart => chart.EmptyText));
        Assert.Equal("No timed runs", Chart(pitchOnly, PracticeExerciseKind.NoteReading, "On time").EmptyText);
        // This learner has runs, and timed ones: the texts must not deny it.
        Assert.Equal("No pitch runs", Chart(rhythmOnly, PracticeExerciseKind.NoteReading, "Pitch").EmptyText);
        Assert.Equal("No runs with hold", Chart(rhythmOnly, PracticeExerciseKind.NoteReading, "Held").EmptyText);
        Assert.Equal("No self-paced runs", Chart(rhythmOnly, PracticeExerciseKind.NoteReading, "Finding a note").EmptyText);
    }

    private static ProgressChart Chart(ProgressCardView card, PracticeExerciseKind kind, string name) =>
        card.Charts[kind].Single(chart => chart.Name == name);

    private static ProgressCardView Build(params SightReadingSessionSummary[] runs) => BuildViews(runs).Card;

    private static ProgressViews BuildViews(params SightReadingSessionSummary[] runs)
    {
        var clock = new FakeTimeProvider(Now);
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("Learner", TimeSpan.FromHours(1), "Learner", "Learner"));
        return ProgressViews.Build(SightReadingHistory.Empty.MergedWith(runs), clock);
    }

    private static DateTimeOffset DaysAgo(int days) => Now.AddDays(-days).AddHours(-2);

    /// <summary>Three clean, on-time runs for each level, which is what passes it.</summary>
    private static SightReadingSessionSummary[] PassingRuns(IEnumerable<NoteReadingLevel> levels) =>
        [.. levels.SelectMany(level => Enumerable.Range(0, 3)
            .Select(repeat => RunOf(level, DaysAgo(40 - level.Number).AddMinutes(repeat))))];

    private static SightReadingSessionSummary RunOf(NoteReadingLevel level, DateTimeOffset at) =>
        Run(at) with
        {
            PresetId = level.PresetId.ToString(),
            Staff = level.Staff,
            Mode = level.Mode,
            RhythmPreset = level.RhythmPreset.ToString(),
            IsGrandStaff = level.IsGrandStaff,
            TempoBeatsPerMinute = level.StartTempoPulsesPerMinute,
        };

    private static SightReadingSessionSummary TimedRun(DateTimeOffset at) =>
        Run(at) with { Mode = NoteReadingMode.PitchHoldAndRhythm, RhythmPreset = "Basic", TempoBeatsPerMinute = 70 };

    private static SightReadingSessionSummary Run(
        DateTimeOffset at,
        int pitchCorrect = 8,
        int promptCount = 8,
        IReadOnlyList<NoteAttemptSummary>? attempts = null) =>
        new(
            SightReadingSessionSummary.CurrentSchemaVersion,
            Guid.NewGuid(),
            at,
            "FiveNote",
            Staff.Treble,
            NoteReadingMode.PitchAndOrder,
            promptCount,
            TimeSpan.FromSeconds(65),
            pitchCorrect,
            promptCount - pitchCorrect,
            [])
        {
            RhythmPreset = "Fixed",
            IsGrandStaff = false,
            PitchFirstTryCorrectCount = pitchCorrect,
            TimingMistakeCount = 0,
            EarlyCount = 0,
            LateCount = 0,
            TooShortCount = 0,
            TooLongCount = 0,
            NoteAttempts = attempts ?? [],
            Confusions = [],
        };
}
