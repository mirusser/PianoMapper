using Microsoft.Extensions.Time.Testing;
using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Practice;
using Pianoer.Web.Rendering;

namespace Pianoer.Tests.UnitTests;

/// <summary>Guided scales run through the same coordinator as generated exercises; these cover what is different.</summary>
public sealed class SightReadingExerciseScaleTests
{
    private static readonly TimeSpan Tolerance = TimeSpan.FromMilliseconds(60);

    [Fact]
    public void StartScale_ChosenScaleAndHand_StartsItWhateverTheRangeAndStaffSettingsSay()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetStaff(Staff.Treble);
        coordinator.SetIsGrandStaff(true);
        coordinator.SetPresetId(SightReadingPresetId.Chords);
        coordinator.SetScale(GetScale("E♭ major"));
        coordinator.SetScaleHands(ScaleHands.Left);

        coordinator.StartScale(Tolerance);

        Assert.Equal(SightReadingExercisePhase.Active, coordinator.Phase);
        Assert.Equal("E♭ major scale", coordinator.Score!.Title);
        Assert.All(GetNotes(coordinator), note => Assert.Equal(Staff.Bass, note.Staff));
        Assert.Equal(15, coordinator.PromptCount);
    }

    [Fact]
    public void StartScale_TwoOctavesChosen_RunsTwoOctavesUpAndBackDown()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        Assert.Equal(1, coordinator.ScaleOctaves);
        coordinator.SetScaleOctaves(2);

        coordinator.StartScale(Tolerance);

        Assert.Equal(29, coordinator.PromptCount);
        Assert.Equal(
            ["C4", "C5", "C6", "C5", "C4"],
            GetNotes(coordinator).Where((_, index) => index % 7 == 0).Select(note => note.Pitch.ToString()));
    }

    [Fact]
    public void ScaleOctavesApart_NothingChosen_IsOneOctaveAsTheABRSMSyllabusAsks()
    {
        Assert.Equal(1, CreateCoordinator().ScaleOctavesApart);
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 2)]
    public void StartScale_BothHandsTwoOctaves_AdvancesWhenBothHandsPlayTheChosenOctavesApart(
        int octavesApart,
        int leftHandOctave)
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetScaleHands(ScaleHands.Together);
        coordinator.SetScaleOctaves(2);
        coordinator.SetScaleOctavesApart(octavesApart);

        coordinator.StartScale(Tolerance);

        Assert.Equal(29, coordinator.PromptCount);
        coordinator.Session.Check(new Pitch(NoteLetter.C, 0, 4));
        Assert.Equal(0, coordinator.CompletedPromptCount);
        coordinator.Session.Check(new Pitch(NoteLetter.C, 0, leftHandOctave));
        Assert.Equal(1, coordinator.CompletedPromptCount);
    }

    [Fact]
    public void StartScale_ChosenTempo_IsUsedAndTheDefaultIsTheQuarterNoteOneEvenInCompoundRhythm()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetRhythmPreset(SightReadingRhythmPreset.Compound);

        coordinator.StartScale(Tolerance);
        Assert.Equal(60, coordinator.Score!.Tempo.BeatsPerMinute);

        coordinator.SetTempoPulsesPerMinute(84, PracticeExerciseKind.Scales);
        coordinator.StartScale(Tolerance);
        Assert.Equal(84, coordinator.Score!.Tempo.BeatsPerMinute);
    }

    [Fact]
    public void NextScale_ScaleInReview_IsTheNextKeyOfItsType()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        Assert.Null(coordinator.NextScale);

        coordinator.StartScale(Tolerance);
        Assert.Null(coordinator.NextScale);

        Finish(coordinator);
        Assert.Equal("G major", coordinator.NextScale?.Name);

        coordinator.StartScale(Tolerance);
        Assert.Equal("G major scale", coordinator.Score!.Title);
        Assert.Equal("G major", coordinator.SelectedScale.Name);
    }

    [Theory]
    [InlineData("F major", "C major")]
    [InlineData("D natural minor", "A natural minor")]
    [InlineData("D harmonic minor", "A harmonic minor")]
    public void NextScale_LastKeyOfAType_WrapsToItsFirst(string last, string expected)
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetScale(GetScale(last));
        coordinator.StartScale(Tolerance);
        Finish(coordinator);

        Assert.Equal(expected, coordinator.NextScale?.Name);
    }

    [Fact]
    public void NextScale_AnotherScaleOrHandChosenDuringTheRun_IsThatChoiceInsteadOfTheNextKey()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.StartScale(Tolerance);
        coordinator.SetScaleHands(ScaleHands.Left);
        Finish(coordinator);

        Assert.Equal("C major", coordinator.NextScale?.Name);
        coordinator.StartScale(Tolerance);
        Assert.Equal("C major scale", coordinator.Score!.Title);
        Assert.All(GetNotes(coordinator), note => Assert.Equal(Staff.Bass, note.Staff));

        coordinator.SetScale(GetScale("A harmonic minor"));
        Finish(coordinator);
        Assert.Equal("A harmonic minor", coordinator.NextScale?.Name);
    }

    /// <summary>The next key waits for a run as good as one that counts toward a level: 90% right with the first key.</summary>
    [Theory]
    [InlineData(1, "G major")]
    [InlineData(2, "C major")]
    public void NextScale_RunWithMistakes_IsTheSameScaleUntilTheRunIsGoodEnough(int mistakes, string expected)
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.StartScale(Tolerance);
        for (int index = 0; index < mistakes; index++)
        {
            coordinator.Session.Check(new Pitch(NoteLetter.C, 0, 7));
            coordinator.Session.Check(GetNotes(coordinator)[index].Pitch);
        }

        foreach (ScoreNote note in GetNotes(coordinator).Skip(mistakes))
        {
            coordinator.Session.Check(note.Pitch);
        }

        Assert.Equal(expected, coordinator.NextScale?.Name);
    }

    [Fact]
    public void NextScale_EveryKeyLetGoTooSoon_IsTheSameScale()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetMode(NoteReadingMode.PitchAndHold, PracticeExerciseKind.Scales);
        coordinator.StartScale(Tolerance);
        for (int index = 0; index < 15; index++)
        {
            Pitch pitch = GetNotes(coordinator)[index].Pitch;
            coordinator.Session.Check(pitch, TimeSpan.FromSeconds(index));
            coordinator.Session.Release(pitch, TimeSpan.FromSeconds(index + 0.1));
        }

        Assert.Equal(SightReadingExercisePhase.Review, coordinator.Phase);
        Assert.Equal("C major", coordinator.NextScale?.Name);
    }

    [Fact]
    public void NextScale_CleanRetryOfTheMissedNotes_IsTheWholeScaleAgain()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.StartScale(Tolerance);
        coordinator.Session.Check(new Pitch(NoteLetter.C, 0, 7));
        Finish(coordinator);
        coordinator.RetryMissed(Tolerance);
        Finish(coordinator);

        Assert.Equal("C major", coordinator.NextScale?.Name);
    }

    /// <summary>The path goes on by itself, and Practice still offers the scale the learner chose there.</summary>
    [Fact]
    public void NextScale_ScaleStartedAsRecommended_IsLeftToThePathThatChoseIt()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetScale(GetScale("D major"));
        coordinator.GenerateRecommended(new Random(1), Tolerance, new LevelRecommendation(ExerciseLevelCatalog.ScaleLevels[2], null));
        Assert.Equal("C major scale", coordinator.Score!.Title);
        Finish(coordinator);

        Assert.Equal(PracticeExerciseKind.Scales, coordinator.RecommendedPath);
        Assert.Null(coordinator.NextScale);
        coordinator.Retry(Tolerance);
        Assert.Equal(PracticeExerciseKind.Scales, coordinator.RecommendedPath);

        coordinator.StartScale(Tolerance);
        Assert.Equal("D major scale", coordinator.Score!.Title);
        Assert.Null(coordinator.RecommendedPath);
    }

    [Fact]
    public void NextScale_StartedInPracticeWhileARecommendedScaleWasRunning_IsTheNextKey()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.GenerateRecommended(new Random(1), Tolerance, new LevelRecommendation(ExerciseLevelCatalog.ScaleLevels[0], null));

        coordinator.StartScale(Tolerance);
        Finish(coordinator);

        Assert.Equal("G major", coordinator.NextScale?.Name);
    }

    [Fact]
    public void GenerateRecommended_ScaleLevel_PlaysOneOctaveAtTheLearnersTempoWhateverPracticeSays()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetScaleOctaves(2);
        coordinator.SetScaleOctavesApart(2);
        coordinator.SetMode(NoteReadingMode.PitchAndHold, PracticeExerciseKind.Scales);
        coordinator.SetTempoPulsesPerMinute(84, PracticeExerciseKind.Scales);

        coordinator.GenerateRecommended(new Random(1), Tolerance, new LevelRecommendation(ExerciseLevelCatalog.ScaleLevels[9], null));

        Assert.Equal(PracticeExerciseKind.Scales, coordinator.RunKind);
        Assert.Equal(NoteReadingMode.PitchAndOrder, coordinator.RunMode);
        Assert.Equal(15, coordinator.PromptCount);
        Assert.Equal(["C3", "C4"], coordinator.Session.ExpectedNotes.Select(note => note.Pitch.ToString()).Order());
        Assert.Equal(84, coordinator.Score!.Tempo.BeatsPerMinute);
    }

    [Fact]
    public void GenerateRecommended_ScaleOnASteadyBeat_PlaysTheRecommendedTempoAndKeepsTheLearnersOwn()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetTempoPulsesPerMinute(84, PracticeExerciseKind.Scales);
        ScaleLevel level = ExerciseLevelCatalog.ScaleLevels.First(level => level.IsTimed);

        coordinator.GenerateRecommended(new Random(1), Tolerance, new LevelRecommendation(level, null));
        Assert.Equal((NoteReadingMode.PitchAndRhythm, 60d), (coordinator.RunMode, coordinator.Score!.Tempo.BeatsPerMinute));

        coordinator.GenerateRecommended(new Random(1), Tolerance, new LevelRecommendation(level, 75));
        Assert.Equal(75, coordinator.Score!.Tempo.BeatsPerMinute);
        Assert.Equal(84, coordinator.GetTempo(PracticeExerciseKind.Scales));
    }

    [Fact]
    public void NextScale_OctavesChangedDuringTheRun_IsTheSameScaleOverTheNewRange()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.StartScale(Tolerance);
        coordinator.SetScaleOctaves(2);
        Finish(coordinator);

        Assert.Equal("C major", coordinator.NextScale?.Name);
        coordinator.StartScale(Tolerance);
        Assert.Equal("C major scale", coordinator.Score!.Title);
        Assert.Equal(29, coordinator.PromptCount);

        Finish(coordinator);
        Assert.Equal("G major", coordinator.NextScale?.Name);
    }

    [Fact]
    public void NextScale_OctavesApartChangedDuringTheRun_IsTheSameScaleWithTheNewSpacing()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetScaleHands(ScaleHands.Together);
        coordinator.StartScale(Tolerance);
        coordinator.SetScaleOctavesApart(2);
        Finish(coordinator);

        Assert.Equal("C major", coordinator.NextScale?.Name);
        coordinator.StartScale(Tolerance);
        Assert.Equal(
            ["C2", "C4"],
            GetNotes(coordinator).Where(note => note.MeasureIndex == 0 && note.BeatOffset == 0).Select(note => note.Pitch.ToString()).Order());

        Finish(coordinator);
        Assert.Equal("G major", coordinator.NextScale?.Name);
    }

    [Fact]
    public void PracticeTiming_StartingAndRetryingDifferentActivities_UsesOnlyTheirOwnSettings()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetMode(NoteReadingMode.RhythmOnly);
        coordinator.SetRhythmPreset(SightReadingRhythmPreset.Compound);
        coordinator.SetPacing(ExercisePacing.PlayAlong);
        coordinator.SetTempoPulsesPerMinute(72);
        coordinator.SetMode(NoteReadingMode.PitchAndHold, PracticeExerciseKind.Scales);
        coordinator.SetTempoPulsesPerMinute(84, PracticeExerciseKind.Scales);
        coordinator.SetMode(NoteReadingMode.PitchAndRhythm, PracticeExerciseKind.Chords);
        coordinator.SetPacing(ExercisePacing.PlayAlong, PracticeExerciseKind.Chords);
        coordinator.SetTempoPulsesPerMinute(96, PracticeExerciseKind.Chords);

        coordinator.StartScale(Tolerance);
        Score scale = coordinator.Score!;
        Assert.Equal(84, scale.Tempo.BeatsPerMinute);
        Assert.Equal(PracticeExerciseKind.Scales, coordinator.RunKind);
        Assert.Equal(NoteReadingMode.PitchAndHold, coordinator.RunMode);
        Assert.Equal(ExercisePacing.WaitForMe, coordinator.RunPacing);

        coordinator.SetTempoPulsesPerMinute(102, PracticeExerciseKind.Chords);
        Assert.True(coordinator.Retry(Tolerance));
        Assert.Same(scale, coordinator.Score);
        Assert.Equal(NoteReadingMode.PitchAndHold, coordinator.RunMode);
        Assert.Equal(ExercisePacing.WaitForMe, coordinator.RunPacing);

        coordinator.StartChords(Tolerance);
        Assert.Equal(102, coordinator.Score!.Tempo.BeatsPerMinute);
        Assert.Equal(PracticeExerciseKind.Chords, coordinator.RunKind);
        Assert.Equal(NoteReadingMode.PitchAndRhythm, coordinator.RunMode);
        Assert.Equal(ExercisePacing.PlayAlong, coordinator.RunPacing);

        coordinator.SetPromptCountOption(8);
        coordinator.Generate(new Random(5), Tolerance);
        Assert.Equal(72, coordinator.TempoPulsesPerMinute);
        Assert.Equal(PracticeExerciseKind.NoteReading, coordinator.RunKind);
        Assert.Equal(NoteReadingMode.RhythmOnly, coordinator.RunMode);
        Assert.Equal(ExercisePacing.PlayAlong, coordinator.RunPacing);
    }

    [Fact]
    public void NextScale_RhythmOnlyNoteReadingSetting_LeavesTheScaleSequenceAvailable()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.StartScale(Tolerance);
        Finish(coordinator);

        coordinator.SetMode(NoteReadingMode.RhythmOnly);
        Assert.Equal("G major", coordinator.NextScale?.Name);

        coordinator.SetMode(NoteReadingMode.PitchAndOrder);
        Assert.NotNull(coordinator.NextScale);

        coordinator.SetPromptCountOption(4);
        coordinator.Generate(new Random(11), Tolerance);
        Finish(coordinator);
        Assert.Null(coordinator.NextScale);
    }

    [Fact]
    public void ConsumeCompletionSummary_Scale_RecordsTheScaleThatWasPlayedNotTheExerciseSettings()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetMode(NoteReadingMode.PitchAndHold, PracticeExerciseKind.Scales);
        coordinator.SetIsGrandStaff(true);
        coordinator.SetRhythmPreset(SightReadingRhythmPreset.Basic);
        coordinator.SetScale(GetScale("F♯ harmonic minor"));
        coordinator.SetScaleHands(ScaleHands.Left);
        coordinator.SetTempoPulsesPerMinute(66, PracticeExerciseKind.Scales);
        coordinator.StartScale(Tolerance);
        FinishHeld(coordinator);

        // Changed while the scale is still on screen: these belong to the next exercise.
        coordinator.SetScale(GetScale("C major"));
        coordinator.SetScaleHands(ScaleHands.Right);
        coordinator.SetTempoPulsesPerMinute(120, PracticeExerciseKind.Scales);
        SightReadingSessionSummary? summary = coordinator.ConsumeCompletionSummary();

        Assert.NotNull(summary);
        Assert.Equal("FSharpHarmonicMinorScale", summary.PresetId);
        Assert.Equal(Staff.Bass, summary.Staff);
        Assert.False(summary.IsGrandStaff);
        Assert.Equal(nameof(SightReadingRhythmPreset.Fixed), summary.RhythmPreset);
        Assert.Null(summary.Motion);
        Assert.Equal(66, summary.TempoBeatsPerMinute);
        Assert.Equal(15, summary.PromptCount);
        Assert.NotNull(coordinator.AutoNextRemaining);
    }

    [Fact]
    public void ConsumeCompletionSummary_Scale_DoesNotCountTowardAnyNoteReadingLevel()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.StartScale(Tolerance);
        Finish(coordinator);

        LevelProgressionReport report = LevelProgression.Evaluate(
            SightReadingHistory.Empty.WithCompletedSession(coordinator.ConsumeCompletionSummary()!));

        Assert.All(report.Levels, level => Assert.Equal(0, level.WindowSessionCount));
    }

    [Fact]
    public void RetryMissed_Scale_KeepsTheScaleFingeringOfTheMissedNotes()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetScale(GetScale("B♭ major"));
        coordinator.StartScale(Tolerance);
        // The right hand starts B♭ major on finger 4 and plays the E♭ with finger 3.
        ScoreNote[] notes = GetNotes(coordinator);
        coordinator.Session.Check(new Pitch(NoteLetter.C, 0, 7));
        coordinator.Session.Check(notes[0].Pitch);
        coordinator.Session.Check(notes[1].Pitch);
        coordinator.Session.Check(notes[2].Pitch);
        coordinator.Session.Check(new Pitch(NoteLetter.C, 0, 7));
        foreach (ScoreNote note in notes.Skip(3))
        {
            coordinator.Session.Check(note.Pitch);
        }

        coordinator.SetMode(NoteReadingMode.RhythmOnly);
        Assert.True(coordinator.RetryMissed(Tolerance));

        Assert.Equal(["Bb4", "Eb5"], GetNotes(coordinator).Select(note => note.Pitch.ToString()));
        Assert.Equal([4, 3], GetNotes(coordinator).Select(note => note.Fingering!.Number));
    }

    [Fact]
    public void StartScale_BothHands_AdvancesOnlyWhenBothHandsHavePlayedTheirNote()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetScaleHands(ScaleHands.Together);

        coordinator.StartScale(Tolerance);

        Assert.Equal(15, coordinator.PromptCount);
        coordinator.Session.Check(new Pitch(NoteLetter.C, 0, 4));
        Assert.Equal(0, coordinator.CompletedPromptCount);
        coordinator.Session.Check(new Pitch(NoteLetter.C, 0, 3));
        Assert.Equal(1, coordinator.CompletedPromptCount);
    }

    [Fact]
    public void ConsumeCompletionSummary_BothHands_IsRecordedAsAGrandStaffScale()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetScale(GetScale("A harmonic minor"));
        coordinator.SetScaleHands(ScaleHands.Together);
        coordinator.StartScale(Tolerance);
        Finish(coordinator);

        // Changed while the scale is still on screen: it belongs to the next one.
        coordinator.SetScaleHands(ScaleHands.Left);
        SightReadingSessionSummary summary = coordinator.ConsumeCompletionSummary()!;

        Assert.Equal("AHarmonicMinorScale", summary.PresetId);
        Assert.True(summary.IsGrandStaff);
        Assert.Equal(15, summary.PromptCount);
    }

    /// <summary>Both thumbs share middle C, one key on the piano, so pressing it once answers both hands.</summary>
    [Fact]
    public void StartScale_Divergent_OneKeyAnswersTheUnisonAndThenBothHandsMoveApart()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetScaleHands(ScaleHands.Divergent);

        coordinator.StartScale(Tolerance);

        Assert.Equal(15, coordinator.PromptCount);
        coordinator.Session.Check(new Pitch(NoteLetter.C, 0, 4));
        Assert.Equal(1, coordinator.CompletedPromptCount);
        coordinator.Session.Check(new Pitch(NoteLetter.D, 0, 4));
        Assert.Equal(1, coordinator.CompletedPromptCount);
        coordinator.Session.Check(new Pitch(NoteLetter.B, 0, 3));
        Assert.Equal(2, coordinator.CompletedPromptCount);
    }

    [Theory]
    [InlineData(ScaleHands.Divergent)]
    [InlineData(ScaleHands.Convergent)]
    public void ConsumeCompletionSummary_ContraryMotion_IsRecordedAsAGrandStaffScale(ScaleHands hands)
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetScale(GetScale("G major"));
        coordinator.SetScaleHands(hands);
        coordinator.StartScale(Tolerance);
        Finish(coordinator);

        SightReadingSessionSummary summary = coordinator.ConsumeCompletionSummary()!;

        Assert.Equal("GMajorScale", summary.PresetId);
        Assert.Equal(Staff.Treble, summary.Staff);
        Assert.True(summary.IsGrandStaff);
        Assert.Equal(15, summary.PromptCount);
    }

    [Fact]
    public void NextScale_ContraryMotionChosenDuringTheRun_IsTheSameScaleInThatMotion()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetScaleHands(ScaleHands.Together);
        coordinator.StartScale(Tolerance);
        coordinator.SetScaleHands(ScaleHands.Convergent);
        Finish(coordinator);

        Assert.Equal("C major", coordinator.NextScale?.Name);
        coordinator.StartScale(Tolerance);
        Assert.Equal(
            ["C3", "C5"],
            GetNotes(coordinator).Where(note => note.MeasureIndex == 0 && note.BeatOffset == 0).Select(note => note.Pitch.ToString()).Order());
    }

    /// <summary>The retry is a new score, and drawn by pitch its right-hand A3 would join the left hand on the bass staff.</summary>
    [Fact]
    public void RetryMissed_BothHands_KeepsBothNotesOnTheirOwnStavesAndFingers()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetScale(GetScale("A natural minor"));
        coordinator.SetScaleHands(ScaleHands.Together);
        coordinator.StartScale(Tolerance);
        coordinator.Session.Check(new Pitch(NoteLetter.C, 0, 7));
        Finish(coordinator);

        Assert.True(coordinator.RetryMissed(Tolerance));

        Assert.Equal(
            [("A2", Staff.Bass, 5), ("A3", Staff.Treble, 1)],
            GetNotes(coordinator).Select(note => (note.Pitch.ToString(), note.Staff, note.Fingering!.Number)));
        Assert.Equal(
            [Staff.Bass, Staff.Treble],
            GetNotes(coordinator).Select(note => GrandStaffSceneBuilder.GetNotationStaff(coordinator.Score!, note)));
    }

    /// <summary>
    /// One octave apart over two octaves, the left hand's top C5 is written C4 under an 8va line; replayed alone it must
    /// still be, or it would stand four ledger lines up in the treble staff.
    /// </summary>
    [Fact]
    public void RetryMissed_LeftHandUnderTheOctaveLine_StaysWrittenAnOctaveLower()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetScaleHands(ScaleHands.Together);
        coordinator.SetScaleOctaves(2);
        coordinator.StartScale(Tolerance);
        ScoreNote[] notes = GetNotes(coordinator);
        for (int index = 0; index < notes.Length; index++)
        {
            // Two notes to a prompt, right hand first: a wrong key before the top one misses it.
            if (index == 28)
            {
                coordinator.Session.Check(new Pitch(NoteLetter.C, 0, 7));
            }

            coordinator.Session.Check(notes[index].Pitch);
        }

        Assert.True(coordinator.RetryMissed(Tolerance));

        Assert.Equal(
            [("C5", Staff.Bass, 1), ("C6", Staff.Treble, 0)],
            GetNotes(coordinator).Select(note => (note.Pitch.ToString(), note.Staff, note.SoundingOctavesAboveNotated)));
    }

    [Fact]
    public void Retry_Scale_PlaysTheSameScaleAgain()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.StartScale(Tolerance);
        Finish(coordinator);

        coordinator.Retry(Tolerance);
        Finish(coordinator);

        Assert.Equal("C major scale", coordinator.Score!.Title);
        Assert.Equal("CMajorScale", coordinator.ConsumeCompletionSummary()!.PresetId);
    }

    private static SightReadingExerciseCoordinator CreateCoordinator() =>
        new(new NoteReadingSession(), new FakeTimeProvider());

    private static Scale GetScale(string name) => ScaleCatalog.Scales.Single(scale => scale.Name == name);

    private static ScoreNote[] GetNotes(SightReadingExerciseCoordinator coordinator) =>
        coordinator.Score!.Measures.SelectMany(measure => measure.Notes).ToArray();

    private static void Finish(SightReadingExerciseCoordinator coordinator)
    {
        foreach (ScoreNote note in GetNotes(coordinator))
        {
            coordinator.Session.Check(note.Pitch);
        }

        Assert.Equal(SightReadingExercisePhase.Review, coordinator.Phase);
    }

    private static void FinishHeld(SightReadingExerciseCoordinator coordinator)
    {
        Score score = coordinator.Score!;
        foreach (ScoreEvent scoreEvent in ScoreDerivation.Flatten(score))
        {
            TimeSpan onset = TimeSpan.FromSeconds(10) + MusicalTime.BeatsToDuration(scoreEvent.OnsetBeats, score.Tempo);
            coordinator.Session.Check(scoreEvent.Pitch, onset);
            coordinator.Session.Release(
                scoreEvent.Pitch,
                onset + MusicalTime.BeatsToDuration(scoreEvent.DurationBeats, score.Tempo));
        }

        Assert.Equal(SightReadingExercisePhase.Review, coordinator.Phase);
    }
}
