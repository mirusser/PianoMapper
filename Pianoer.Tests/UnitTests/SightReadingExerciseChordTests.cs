using Microsoft.Extensions.Time.Testing;
using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Practice;

namespace Pianoer.Tests.UnitTests;

public sealed class SightReadingExerciseChordTests
{
    private static readonly TimeSpan Tolerance = TimeSpan.FromMilliseconds(60);

    [Fact]
    public void StartChords_ReleasedPartialChord_DoesNotAdvanceUntilAllThreeKeysAreHeld()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.StartChords(Tolerance);
        var c = new Pitch(NoteLetter.C, 0, 4);
        var e = new Pitch(NoteLetter.E, 0, 4);
        var g = new Pitch(NoteLetter.G, 0, 4);

        coordinator.Session.Check(c);
        coordinator.Session.Release(c);
        coordinator.Session.Check(e);
        coordinator.Session.Check(g);
        Assert.Equal(0, coordinator.CompletedPromptCount);

        Assert.True(coordinator.Session.Check(c).DidAdvance);
        Assert.Equal(1, coordinator.CompletedPromptCount);
        Assert.Equal(4, coordinator.PromptCount);
        Assert.Equal([65, 69, 72], coordinator.Session.ExpectedNotes.Select(note => note.Pitch.MidiNumber).Order());
    }

    [Fact]
    public void StartChords_BothHands_RequiresTheBassAndTrebleTogether()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetChordExercise(ChordExerciseOptions.Default with { Hands = ChordExerciseHands.Both });
        coordinator.StartChords(Tolerance);

        coordinator.Session.Check(new Pitch(NoteLetter.C, 0, 4));
        coordinator.Session.Check(new Pitch(NoteLetter.E, 0, 4));
        coordinator.Session.Check(new Pitch(NoteLetter.G, 0, 4));
        Assert.Equal(0, coordinator.CompletedPromptCount);

        Assert.True(coordinator.Session.Check(new Pitch(NoteLetter.C, 0, 3)).DidAdvance);
        Assert.Equal([53, 65, 69, 72], coordinator.Session.ExpectedNotes.Select(note => note.Pitch.MidiNumber).Order());
    }

    [Fact]
    public void RetryMissed_OneChordMissed_RetainsTheChordAndItsWholeMeasure()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.StartChords(Tolerance);
        coordinator.Session.Check(new Pitch(NoteLetter.D, 0, 4));
        Finish(coordinator);

        Assert.True(coordinator.RetryMissed(Tolerance));

        Assert.Equal(1, coordinator.PromptCount);
        ScoreMeasure missedChord = Assert.Single(coordinator.Score!.Measures);
        Assert.Equal([60, 64, 67], missedChord.Notes.Select(note => note.Pitch.MidiNumber));
        Assert.All(missedChord.Notes, note => Assert.Equal(new NoteValue(1), note.NoteValue));
        Assert.Equal([1, 3, 5], missedChord.Notes.Select(note => note.Fingering?.Number));
    }

    [Theory]
    [InlineData(ChordExerciseHands.Left, Staff.Bass, false)]
    [InlineData(ChordExerciseHands.Both, Staff.Treble, true)]
    public void Complete_ChordProgression_PreservesRunSettingsInHistoryAndOffersTheNextKey(
        ChordExerciseHands hands,
        Staff staff,
        bool isGrandStaff)
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetChordExercise(ChordExerciseOptions.Default with { Hands = hands });
        coordinator.SetStaff(Staff.Treble);
        coordinator.SetMode(NoteReadingMode.PitchAndRhythm, PracticeExerciseKind.Chords);
        coordinator.SetPacing(ExercisePacing.WaitForMe, PracticeExerciseKind.Chords);
        coordinator.SetTempoPulsesPerMinute(90, PracticeExerciseKind.Chords);
        coordinator.SetAutoNext(true);
        coordinator.StartChords(Tolerance);
        Finish(coordinator);

        SightReadingSessionSummary summary = Assert.IsType<SightReadingSessionSummary>(coordinator.ConsumeCompletionSummary());
        Assert.Equal("C major · I–IV–V–I", summary.PresetId);
        Assert.Equal(staff, summary.Staff);
        Assert.Equal(90, summary.TempoBeatsPerMinute);
        Assert.Equal(isGrandStaff, summary.IsGrandStaff);
        Assert.NotNull(coordinator.AutoNextRemaining);
        Assert.Equal("G", coordinator.NextChordExercise?.Key.TonicName);
        Assert.Equal(hands, coordinator.NextChordExercise?.Hands);

        coordinator.StartChords(Tolerance);
        Assert.Equal("G major · I–IV–V–I", coordinator.Score!.Title);
        Assert.Null(coordinator.NextScale);
    }

    [Fact]
    public void NextChordExercise_ChordsStartedAsRecommended_AreTheSameChordsUntilTheLearnerChoosesOthersInPractice()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetMode(NoteReadingMode.PitchAndHold, PracticeExerciseKind.Chords);
        coordinator.GenerateRecommended(new Random(1), Tolerance, new LevelRecommendation(ExerciseLevelCatalog.ChordLevels[1], null));
        Assert.Equal(NoteReadingMode.PitchAndOrder, coordinator.RunMode);
        for (int run = 0; run < 3; run++)
        {
            Finish(coordinator);
            Assert.NotNull(coordinator.ConsumeCompletionSummary());
            Assert.NotNull(coordinator.AutoNextRemaining);
            coordinator.StartChords(Tolerance);
            Assert.Equal("C major · I–IV–V–I", coordinator.Score!.Title);
            Assert.Equal(ChordExerciseHands.Left, coordinator.SelectedChordExercise.Hands);
        }

        coordinator.SetChordExercise(coordinator.SelectedChordExercise with { Hands = ChordExerciseHands.Right });
        Finish(coordinator);
        coordinator.StartChords(Tolerance);
        Finish(coordinator);

        Assert.Equal("G", coordinator.NextChordExercise?.Key.TonicName);
    }

    [Fact]
    public void StartChords_Arpeggios_AskForOneKeyAtATimeAndCountAsNotes()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.StartChords(Tolerance);
        Assert.True(coordinator.IsCountedInChords);

        coordinator.SetChordExercise(ChordExerciseOptions.Default with { IsArpeggio = true });
        coordinator.StartChords(Tolerance);

        Assert.False(coordinator.IsCountedInChords);
        Assert.Equal(16, coordinator.PromptCount);
        foreach (int key in new[] { 60, 64, 67, 64, 65 })
        {
            ScoreNote expected = Assert.Single(coordinator.Session.ExpectedNotes);
            Assert.Equal(key, expected.Pitch.MidiNumber);
            Assert.True(coordinator.Session.Check(expected.Pitch).DidAdvance);
            coordinator.Session.Release(expected.Pitch);
        }
    }

    /// <summary>A step of the guided path plays its chords its own way, whatever Play as was left on.</summary>
    [Theory]
    [InlineData(1, true, 4, "C major · I–IV–V–I")]
    [InlineData(4, true, 5, "C major · Inversions")]
    [InlineData(13, false, 16, "C major · I–IV–V–I · Arpeggios")]
    [InlineData(15, false, 16, "C major · I–IV–V–I · Arpeggios")]
    public void GenerateRecommended_ChordLevel_ChoosesChordsOrArpeggiosItself(
        int number, bool wasArpeggio, int expectedPromptCount, string expectedTitle)
    {
        ChordLevel level = ExerciseLevelCatalog.ChordLevels[number - 1];
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetChordExercise(ChordExerciseOptions.Default with { IsArpeggio = wasArpeggio });

        coordinator.GenerateRecommended(new Random(1), Tolerance, new LevelRecommendation(level, null));

        Assert.Equal(level.Exercise, coordinator.SelectedChordExercise);
        Assert.NotEqual(wasArpeggio, coordinator.SelectedChordExercise.IsArpeggio);
        Assert.Equal(wasArpeggio, coordinator.IsCountedInChords);
        Assert.Equal((expectedPromptCount, expectedTitle), (coordinator.PromptCount, coordinator.Score!.Title));
    }

    [Fact]
    public void NextChordExercise_ArpeggiosStartedAsRecommended_AreTheSameArpeggios()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.GenerateRecommended(new Random(1), Tolerance, new LevelRecommendation(ExerciseLevelCatalog.ChordLevels[12], null));
        PlayAsWritten(coordinator);

        Assert.Equal(ExerciseLevelCatalog.ChordLevels[12].Exercise, coordinator.NextChordExercise);
        coordinator.StartChords(Tolerance);

        Assert.Equal("C major · I–IV–V–I · Arpeggios", coordinator.Score!.Title);
    }

    /// <summary>Played as written, with the bass note held under the four notes of its measure, nothing is a mistake.</summary>
    [Theory]
    [InlineData(NoteReadingMode.PitchAndOrder)]
    [InlineData(NoteReadingMode.PitchAndHold)]
    [InlineData(NoteReadingMode.PitchAndRhythm)]
    [InlineData(NoteReadingMode.PitchHoldAndRhythm)]
    public void Complete_ArpeggiosWithBothHandsPlayedAsWritten_AreCleanInEveryMode(NoteReadingMode mode)
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetChordExercise(ChordExerciseOptions.Default with { Hands = ChordExerciseHands.Both, IsArpeggio = true });
        coordinator.SetMode(mode, PracticeExerciseKind.Chords);
        coordinator.SetPacing(ExercisePacing.WaitForMe, PracticeExerciseKind.Chords);
        coordinator.StartChords(Tolerance);

        PlayAsWritten(coordinator);

        Assert.Equal(SightReadingExercisePhase.Review, coordinator.Phase);
        Assert.Equal((16, 16, 0), (coordinator.PromptCount, coordinator.FirstTryCorrectCount, coordinator.WrongAttemptCount));
    }

    [Fact]
    public void Complete_Arpeggios_AreStoredUnderTheirOwnNameAndGoOnInTheNextKey()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetChordExercise(ChordExerciseOptions.Default with { IsArpeggio = true });
        coordinator.StartChords(Tolerance);
        PlayAsWritten(coordinator);

        SightReadingSessionSummary summary = Assert.IsType<SightReadingSessionSummary>(coordinator.ConsumeCompletionSummary());
        Assert.Equal("C major · I–IV–V–I · Arpeggios", summary.PresetId);
        Assert.Equal(PracticeExerciseKind.Chords, summary.GetKind());

        coordinator.StartChords(Tolerance);
        Assert.Equal("G major · I–IV–V–I · Arpeggios", coordinator.Score!.Title);
    }

    [Fact]
    public void RetryMissed_OneArpeggioNoteMissed_RepeatsItsWholeMeasure()
    {
        SightReadingExerciseCoordinator coordinator = CreateCoordinator();
        coordinator.SetChordExercise(ChordExerciseOptions.Default with { IsArpeggio = true });
        coordinator.StartChords(Tolerance);
        coordinator.Session.Check(new Pitch(NoteLetter.D, 0, 4));
        PlayAsWritten(coordinator);

        Assert.True(coordinator.RetryMissed(Tolerance));

        ScoreMeasure missed = Assert.Single(coordinator.Score!.Measures);
        Assert.Equal([60, 64, 67, 64], missed.Notes.Select(note => note.Pitch.MidiNumber));
        Assert.Equal(4, coordinator.PromptCount);
        Assert.False(coordinator.IsCountedInChords);
    }

    private static SightReadingExerciseCoordinator CreateCoordinator()
    {
        var time = new FakeTimeProvider();
        return new SightReadingExerciseCoordinator(new NoteReadingSession(time), time);
    }

    /// <summary>Presses and releases every key at its written time, a release before a press at the same moment.</summary>
    private static void PlayAsWritten(SightReadingExerciseCoordinator coordinator)
    {
        TimeSpan beat = TimeSpan.FromMinutes(1 / coordinator.Score!.Tempo.BeatsPerMinute);
        var keys = ScoreDerivation.Flatten(coordinator.Score).SelectMany(note => new[]
        {
            (Beat: note.OnsetBeats, IsPress: true, note.Pitch),
            (Beat: note.OnsetBeats + note.DurationBeats, IsPress: false, note.Pitch),
        });
        foreach ((double at, bool isPress, Pitch pitch) in keys.OrderBy(key => key.Beat).ThenBy(key => key.IsPress))
        {
            if (isPress)
            {
                coordinator.Session.Check(pitch, at * beat);
            }
            else
            {
                coordinator.Session.Release(pitch, at * beat);
            }
        }
    }

    private static void Finish(SightReadingExerciseCoordinator coordinator)
    {
        Score score = coordinator.Score!;
        for (int index = 0; index < score.Measures.Count; index++)
        {
            ScoreMeasure measure = score.Measures[index];
            var onset = TimeSpan.FromMinutes(index * 4.0 / score.Tempo.BeatsPerMinute);
            foreach (ScoreNote note in measure.Notes)
            {
                coordinator.Session.Check(note.Pitch, onset);
            }

            foreach (ScoreNote note in measure.Notes)
            {
                coordinator.Session.Release(note.Pitch, onset);
            }
        }

        Assert.Equal(SightReadingExercisePhase.Review, coordinator.Phase);
    }
}
