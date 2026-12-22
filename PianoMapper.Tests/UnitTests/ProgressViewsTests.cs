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
        Assert.Equal(1, views.Ladder.Recommended.Level.Number);
    }

    [Fact]
    public void Empty_IsTheViewsOfAnEmptyHistory()
    {
        Assert.False(ProgressViews.Empty.Card.HasRuns);
        Assert.Equal(1, ProgressViews.Empty.Ladder.Recommended.Level.Number);
        Assert.Contains(ProgressViews.Empty.Ladder.Recommended.Level.Name, ProgressViews.Empty.RecommendedExerciseDescription);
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

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(14)]
    [InlineData(int.MaxValue)]
    public void Build_RecommendedExerciseDescription_NamesTheRecommendedLevelWhicheverPlaceItHasInTheCatalog(int passedLevelCount)
    {
        // Passing the first levels moves the recommendation along; passing all of them leaves it on the last level.
        SightReadingHistory history = History(PassingSessions(ExerciseLevelCatalog.Levels.Take(passedLevelCount)));

        ProgressViews views = Build(history);

        LevelRecommendation expected = LevelProgression.Evaluate(history).Recommended;
        Assert.Equal(expected, views.Ladder.Recommended);
        Assert.Contains(expected.Level.Name, views.RecommendedExerciseDescription);
    }

    [Fact]
    public void Views_ReadMoreThanOnce_ReturnTheSameValuesInsteadOfComputingThemAgain()
    {
        ProgressViews views = Build(History(Session(0), Session(1)));

        Assert.Same(views.Card, views.Card);
        Assert.Same(views.NoteMasteryWeakestFirst, views.NoteMasteryWeakestFirst);
        Assert.Same(views.WeakNotes, views.WeakNotes);
        Assert.Same(views.Ladder, views.Ladder);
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
    private static SightReadingSessionSummary[] PassingSessions(IEnumerable<ExerciseLevel> levels) =>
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
