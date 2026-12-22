using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Practice;

namespace PianoMapper.Tests.UnitTests;

public sealed class SightReadingInsightsTests
{
    private static readonly Pitch C4 = new(NoteLetter.C, 0, 4);
    private static readonly Pitch D4 = new(NoteLetter.D, 0, 4);
    private static readonly Pitch E4 = new(NoteLetter.E, 0, 4);
    private static readonly Pitch G3 = new(NoteLetter.G, 0, 3);
    private static readonly Pitch A3 = new(NoteLetter.A, 0, 3);
    private static readonly DateTimeOffset Start = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void GetWeakNotes_AreTheNotesByPitchAndStaffPastTheThresholdWorstFirst()
    {
        SightReadingHistory history = History(
            Session(0, attempts:
            [
                new NoteAttemptSummary(C4, Staff.Bass, 10, 2, 0, null),
                new NoteAttemptSummary(C4, Staff.Treble, 10, 10, 0, null),
                new NoteAttemptSummary(D4, Staff.Treble, 10, 7, 0, null),
                new NoteAttemptSummary(E4, Staff.Treble, 10, 9, 0, null),
            ]));

        IReadOnlyList<NoteMastery> weakNotes = SightReadingInsights.GetWeakNotes(history.ComputeNoteMasteryWeakestFirst());

        // C4 on bass (20% right) and D4 (70%) are weak; E4 at 90% is below the weakness threshold; treble C4 is perfect.
        Assert.Equal([(C4, Staff.Bass), (D4, Staff.Treble)], weakNotes.Select(note => (note.Pitch, note.Staff)));
    }

    [Fact]
    public void FindCommonestHabit_GroupsSimilarConfusionsAcrossDifferentNotesAndSessionsPerStaff()
    {
        // "A step higher than written" on the bass staff happens for three different notes across two sessions.
        SightReadingHistory history = History(
            Session(0, confusions:
            [
                new ConfusionSummary(C4, D4, Staff.Bass, 2),
                new ConfusionSummary(G3, A3, Staff.Bass, 1),
                new ConfusionSummary(C4, E4, Staff.Treble, 1),
            ]),
            Session(1, confusions: [new ConfusionSummary(A3, new Pitch(NoteLetter.B, 0, 3), Staff.Bass, 1)]));

        ConfusionHabit habit = Assert.IsType<ConfusionHabit>(SightReadingInsights.FindCommonestHabit(history.Entries));

        Assert.Equal(Staff.Bass, habit.Staff);
        Assert.Equal(PitchDifferenceKind.Interval, habit.Difference.Kind);
        Assert.True(habit.Difference.IsHigher);
        Assert.Equal(1, habit.Difference.DiatonicSteps);
        Assert.Equal(4, habit.Count);
    }

    [Fact]
    public void FindCommonestHabit_RareConfusions_AreNotHabits()
    {
        SightReadingHistory history = History(
            Session(0, confusions:
            [
                new ConfusionSummary(C4, D4, Staff.Treble, SightReadingInsights.MinimumHabitCount - 1),
            ]));

        Assert.Null(SightReadingInsights.FindCommonestHabit(history.Entries));
    }

    [Fact]
    public void FindCommonestHabit_SeveralHabits_IsTheMostFrequentOne()
    {
        SightReadingHistory history = History(
            Session(0, confusions:
            [
                new ConfusionSummary(C4, D4, Staff.Treble, 4),
                new ConfusionSummary(C4, E4, Staff.Treble, 9),
                new ConfusionSummary(D4, C4, Staff.Treble, 6),
            ]));

        Assert.Equal(9, SightReadingInsights.FindCommonestHabit(history.Entries)?.Count);
    }

    private static SightReadingHistory History(params SightReadingSessionSummary[] sessions)
    {
        SightReadingHistory history = SightReadingHistory.Empty;
        foreach (SightReadingSessionSummary session in sessions)
        {
            history = history.WithCompletedSession(session);
        }

        return history;
    }

    private static SightReadingSessionSummary Session(
        int index,
        IReadOnlyList<NoteAttemptSummary>? attempts = null,
        IReadOnlyList<ConfusionSummary>? confusions = null) =>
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
            PitchFirstTryCorrectCount = 8,
            TimingMistakeCount = 0,
            NoteAttempts = attempts ?? [],
            Confusions = confusions ?? [],
        };
}
