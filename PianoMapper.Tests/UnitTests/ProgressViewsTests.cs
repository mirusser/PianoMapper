using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Practice;

namespace PianoMapper.Tests.UnitTests;

public sealed class ProgressViewsTests
{
    private static readonly Pitch C4 = new(NoteLetter.C, 0, 4);
    private static readonly Pitch D4 = new(NoteLetter.D, 0, 4);
    private static readonly Pitch E4 = new(NoteLetter.E, 0, 4);
    private static readonly DateTimeOffset Start = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Build_EmptyHistory_HasNothingToShowAndRecommendsTheFirstLevel()
    {
        ProgressViews views = Build(SightReadingHistory.Empty);

        Assert.False(views.Card.HasRuns);
        Assert.Empty(views.NoteMasteryWeakestFirst);
        Assert.Empty(views.WeakNotes);
        Assert.Equal(1, views.Paths[PracticeExerciseKind.NoteReading].Recommended.Level.Number);
    }

    [Fact]
    public void Empty_IsTheViewsOfAnEmptyHistory()
    {
        Assert.False(ProgressViews.Empty.Card.HasRuns);
        Assert.Equal(1, ProgressViews.Empty.Paths[PracticeExerciseKind.NoteReading].Recommended.Level.Number);
        Assert.Contains(ProgressViews.Empty.Paths[PracticeExerciseKind.NoteReading].Recommended.Level.Name, ProgressViews.Empty.RecommendedReadingDescription);
    }

    [Fact]
    public void Build_NoteMastery_ListsEnoughDataNotesWorstFirstAndWeakNotesAreTheOnesPastTheThreshold()
    {
        SightReadingHistory history = History(Session(
            0,
            noteAttempts:
            [
                new NoteAttemptSummary(C4, Staff.Bass, 10, 2, 0, null),
                new NoteAttemptSummary(D4, Staff.Treble, 10, 7, 0, null),
                new NoteAttemptSummary(E4, Staff.Treble, 10, 10, 0, null),
            ]));

        ProgressViews views = Build(history);

        Assert.Equal([C4, D4, E4], views.NoteMasteryWeakestFirst.Select(mastery => mastery.Pitch));
        Assert.Equal([C4, D4], views.WeakNotes.Select(mastery => mastery.Pitch));
    }

    /// <summary>The drill sets up the staff, range, pattern and mode it needs, so one weak note is enough.</summary>
    [Theory]
    [InlineData(NoteLetter.D, 0, 4, Staff.Treble)]
    [InlineData(NoteLetter.C, 0, 2, Staff.Bass)]
    [InlineData(NoteLetter.E, -1, 4, Staff.Treble)]
    public void Build_AnyWeakNote_CanBeDrilled(NoteLetter letter, int alter, int octave, Staff staff)
    {
        ProgressViews views = Build(History(Session(
            0,
            noteAttempts: [new NoteAttemptSummary(new Pitch(letter, alter, octave), staff, 10, 2, 0, null)])));

        Assert.True(views.DrillAvailability.IsAvailable);
        Assert.Null(views.DrillAvailability.Reason);
    }

    [Fact]
    public void Build_NoWeakNotes_CannotBeDrilledAndSaysWhy()
    {
        ProgressViews views = Build(History(Session(0, noteAttempts: [new NoteAttemptSummary(E4, Staff.Treble, 10, 10, 0, null)])));

        Assert.Equal(DrillAvailability.Unavailable("No weak notes yet. Play a few more exercises first."), views.DrillAvailability);
        Assert.Equal(views.DrillAvailability, ProgressViews.Empty.DrillAvailability);
    }

    /// <summary>Only chord exercises ask for F4 on the bass staff, and those are whole chords.</summary>
    [Fact]
    public void Build_WeakNoteOnlyChordsHave_CannotBeDrilledAndSaysWhy()
    {
        ProgressViews views = Build(History(Session(
            0,
            noteAttempts: [new NoteAttemptSummary(new Pitch(NoteLetter.F, 0, 4), Staff.Bass, 10, 2, 0, null)])));

        Assert.Single(views.WeakNotes);
        Assert.Equal(DrillAvailability.Unavailable("Your weak notes are not in any range that can be drilled."), views.DrillAvailability);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(14)]
    [InlineData(int.MaxValue)]
    public void Build_RecommendedReadingDescription_NamesTheRecommendedLevelWhicheverPlaceItHasInTheCatalog(int passedLevelCount)
    {
        // Passing the first levels moves the recommendation along; passing all of them leaves it on the last level.
        SightReadingHistory history = History(PassingSessions(ExerciseLevelCatalog.NoteReadingLevels.Take(passedLevelCount)));

        ProgressViews views = Build(history);

        LevelRecommendation expected = LevelProgression.Evaluate(history).Recommended;
        Assert.Equal(expected, views.Paths[PracticeExerciseKind.NoteReading].Recommended);
        Assert.Contains(expected.Level.Name, views.RecommendedReadingDescription);
    }

    [Fact]
    public void Views_ReadMoreThanOnce_ReturnTheSameValuesInsteadOfComputingThemAgain()
    {
        ProgressViews views = Build(History(Session(0), Session(1)));

        Assert.Same(views.Card, views.Card);
        Assert.Same(views.NoteMasteryWeakestFirst, views.NoteMasteryWeakestFirst);
        Assert.Same(views.WeakNotes, views.WeakNotes);
        Assert.Same(views.Paths, views.Paths);
    }

    /// <summary>From the oldest run to the newest; a path that was never practised comes before any that was.</summary>
    [Theory]
    [InlineData("", PracticeExerciseKind.NoteReading)]
    [InlineData("FiveNote", PracticeExerciseKind.Scales)]
    [InlineData("FiveNote CMajorScale", PracticeExerciseKind.Chords)]
    [InlineData("CMajorScale chords", PracticeExerciseKind.NoteReading)]
    [InlineData("FiveNote CMajorScale chords", PracticeExerciseKind.NoteReading)]
    [InlineData("FiveNote CMajorScale chords FiveNote", PracticeExerciseKind.Scales)]
    [InlineData("chords FiveNote CMajorScale chords FiveNote CMajorScale", PracticeExerciseKind.Chords)]
    public void Build_LeastRecentPath_IsTheOnePractisedLongestAgo(string presetIds, PracticeExerciseKind expected)
    {
        SightReadingSessionSummary[] runs = presetIds
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select((presetId, index) => Session(index) with { PresetId = presetId == "chords" ? "C major · I–IV–V–I" : presetId })
            .ToArray();

        Assert.Equal(expected, Build(History(runs)).LeastRecentPath);
    }

    [Fact]
    public void Build_Paths_AreIndependentOfEachOther()
    {
        ProgressViews views = Build(History(PassingSessions(ExerciseLevelCatalog.NoteReadingLevels.Take(5))));

        Assert.Equal([5, 0, 0], Enum.GetValues<PracticeExerciseKind>().Select(path => views.Paths[path].PassedLevelCount));
        Assert.Equal([33, 19, 12], Enum.GetValues<PracticeExerciseKind>().Select(path => views.Paths[path].Levels.Count));
        Assert.Equal([6, 1, 1], Enum.GetValues<PracticeExerciseKind>().Select(path => views.Paths[path].Recommended.Level.Number));
    }

    private static ProgressViews Build(SightReadingHistory history) => ProgressViews.Build(history, TimeProvider.System);

    private static SightReadingHistory History(params SightReadingSessionSummary[] sessions)
    {
        SightReadingHistory history = SightReadingHistory.Empty;
        foreach (SightReadingSessionSummary session in sessions)
        {
            history = history.WithCompletedSession(session);
        }

        return history;
    }

    /// <summary>Three clean, on-time sessions for each level, which is what passes it.</summary>
    private static SightReadingSessionSummary[] PassingSessions(IEnumerable<NoteReadingLevel> levels) =>
        [.. levels.SelectMany((level, levelIndex) => Enumerable.Range(0, 3).Select(repeat =>
            Session(levelIndex * 3 + repeat) with
            {
                PresetId = level.PresetId.ToString(),
                Staff = level.Staff,
                Mode = level.Mode,
                RhythmPreset = level.RhythmPreset.ToString(),
                IsGrandStaff = level.IsGrandStaff,
                TempoBeatsPerMinute = level.StartTempoPulsesPerMinute,
            }))];

    private static SightReadingSessionSummary Session(
        int index,
        IReadOnlyList<NoteAttemptSummary>? noteAttempts = null) =>
        new(
            SightReadingSessionSummary.CurrentSchemaVersion,
            Guid.NewGuid(),
            Start.AddHours(index),
            "FiveNote",
            Staff.Treble,
            NoteReadingMode.PitchAndOrder,
            8,
            TimeSpan.FromSeconds(30),
            8,
            0,
            [])
        {
            RhythmPreset = "Fixed",
            IsGrandStaff = false,
            PitchFirstTryCorrectCount = 8,
            TimingMistakeCount = 0,
            NoteAttempts = noteAttempts ?? [],
            Confusions = [],
        };
}
