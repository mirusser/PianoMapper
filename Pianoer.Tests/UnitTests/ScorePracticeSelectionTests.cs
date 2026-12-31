using Pianoer.Music;
using Pianoer.Practice;
using Pianoer.Web.Playback;
using Pianoer.Web.Practice;

namespace Pianoer.Tests.UnitTests;

public sealed class ScorePracticeSelectionTests
{
    [Theory]
    [InlineData(null, 2)]
    [InlineData(Staff.Treble, 1)]
    [InlineData(Staff.Bass, 1)]
    public void FilterStaff_SelectedStaff_PreservesOriginalNotesAndMeasures(Staff? staff, int expectedCount)
    {
        var treble = new ScoreNote(new Pitch(NoteLetter.C, 0, 4), new NoteValue(4), 0, 0, Staff.Treble);
        var bass = new ScoreNote(new Pitch(NoteLetter.C, 0, 3), new NoteValue(4), 0, 0, Staff.Bass);
        var score = new Score("Test", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0,
            [new ScoreMeasure([treble, bass], []), new ScoreMeasure([], [])]);

        Score filtered = ScorePracticeSelection.FilterStaff(score, staff);

        Assert.Equal(2, filtered.Measures.Count);
        Assert.Equal(expectedCount, filtered.Measures[0].Notes.Count);
        Assert.All(filtered.Measures[0].Notes, note => Assert.Contains(note, new[] { treble, bass }, ReferenceEqualityComparer.Instance));
        if (staff.HasValue)
        {
            Assert.All(filtered.Measures[0].Notes, note => Assert.Equal(staff, note.Staff));
        }
    }

    /// <summary>A grace note of the other staff is not the learner's to play, so its key is a wrong one.</summary>
    [Theory]
    [InlineData(null, new[] { Staff.Treble, Staff.Bass })]
    [InlineData(Staff.Treble, new[] { Staff.Treble })]
    [InlineData(Staff.Bass, new[] { Staff.Bass })]
    public void FilterStaff_SelectedStaff_KeepsOnlyItsGraceNotes(Staff? staff, Staff[] expected)
    {
        ScoreGraceNote CreateGraceNote(Staff graceStaff) =>
            new(new Pitch(NoteLetter.D, 0, 4), new NoteValue(8), 0, graceStaff, HasSlash: true);
        var score = new Score("Test", new TimeSignature(4, new NoteValue(4)), new Tempo(120), 0,
            [new ScoreMeasure([], []) { GraceNotes = [CreateGraceNote(Staff.Treble), CreateGraceNote(Staff.Bass)] }]);

        Assert.Equal(expected, ScorePracticeSelection.FilterStaff(score, staff).Measures[0].GraceNotes.Select(note => note.Staff));
    }

    [Theory]
    [InlineData(Staff.Treble, true, Staff.Bass)]
    [InlineData(Staff.Bass, true, Staff.Treble)]
    [InlineData(null, true, null)]
    [InlineData(Staff.Treble, false, null)]
    [InlineData(Staff.Bass, false, null)]
    public void GetAccompanimentStaff_PracticeStaffAndChoice_IsTheOtherStaffOnlyWhenOneIsPractised(
        Staff? practiceStaff,
        bool playOtherStaff,
        Staff? expected)
    {
        Assert.Equal(expected, ScorePracticeSelection.GetAccompanimentStaff(practiceStaff, playOtherStaff));
    }

    [Fact]
    public void FilterStaff_RepeatedMeasures_KeepsTheStaffInEveryPass()
    {
        Score written = RepeatTestScores.Parse("m |:m m:| m m");
        Score range = ScoreMeasureRange.Create(written, 1, 2);
        ScorePerformance performance = ScorePerformance.Create(written, range, 1, 2);
        var session = new NoteReadingSession();

        session.Reset(ScorePracticeSelection.FilterStaff(performance.Played, Staff.Treble));

        Assert.Equal(16, session.PromptCount);
    }
}
