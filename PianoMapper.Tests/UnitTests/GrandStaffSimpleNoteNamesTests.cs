using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

public class GrandStaffSimpleNoteNamesTests
{
    [Fact]
    public void BuildScore_SimpleNames_LeaveOutTheOctave()
    {
        Score score = Score([Note(NoteLetter.F, 0, alter: 1), Note(NoteLetter.B, 1, alter: -1), Note(NoteLetter.C, 2)]);

        Assert.Equal(["F#", "Bb", "C"], GetNames(BuildSimple(score)));
    }

    [Fact]
    public void BuildScore_SimpleNames_NameARepeatedNoteOnceInAMeasure()
    {
        Score score = Score(
            [Note(NoteLetter.C, 0), Note(NoteLetter.D, 1), Note(NoteLetter.C, 2), Note(NoteLetter.C, 3)],
            [Note(NoteLetter.C, 0, measure: 1), Note(NoteLetter.C, 1, measure: 1)]);

        GrandStaffScene scene = BuildSimple(score);

        Assert.Equal(["C", "D", "C"], GetNames(scene));
        Assert.Equal([true, true, false, false, true, false], scene.Notes.Select(note => note.LabelY is not null));
        Assert.Equal(6, GetNames(GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0)).Length);
    }

    [Fact]
    public void BuildScore_SimpleNames_NameEachOctaveAccidentalAndStaff()
    {
        Score score = Score(
        [
            Note(NoteLetter.C, 0),
            Note(NoteLetter.C, 1, octave: 5),
            Note(NoteLetter.C, 2, alter: 1),
            Note(NoteLetter.C, 0, octave: 3, staff: Staff.Bass),
            Note(NoteLetter.C, 1, octave: 3, staff: Staff.Bass),
        ]);

        Assert.Equal(["C", "C", "C#", "C"], GetNames(BuildSimple(score)));
    }

    [Fact]
    public void BuildScore_SimpleNames_NameTheEarliestNoteWhateverTheOrderInTheFile()
    {
        // A second voice comes after the whole of the first one.
        Score score = Score([Note(NoteLetter.G, 2), Note(NoteLetter.A, 3), Note(NoteLetter.G, 0), Note(NoteLetter.G, 0)]);

        Assert.Equal([false, true, true, false], BuildSimple(score).Notes.Select(note => note.LabelY is not null));
    }

    [Fact]
    public void BuildScore_SimpleNames_GiveTheRoomOfALeftOutNameToTheOthers()
    {
        Score score = Score(
        [
            Note(NoteLetter.C, 0), Note(NoteLetter.E, 0), Note(NoteLetter.G, 0),
            Note(NoteLetter.C, 1), Note(NoteLetter.E, 1), Note(NoteLetter.G, 1),
            Note(NoteLetter.C, 2), Note(NoteLetter.F, 2), Note(NoteLetter.A, 2),
            Note(NoteLetter.D, 3), Note(NoteLetter.G, 3),
        ]);

        GrandStaffScene scene = BuildSimple(score);

        double?[] firstChord = [.. scene.Notes.Take(3).Select(note => note.LabelY)];
        Assert.All(scene.Notes.Skip(3).Take(3), note => Assert.Null(note.LabelY));
        Assert.Null(scene.Notes[6].LabelY);
        Assert.Equal(firstChord[1], scene.Notes[7].LabelY);
        Assert.Equal(firstChord[2], scene.Notes[8].LabelY);
        // The G over it is left out, so the D goes to the top row.
        Assert.Equal(firstChord[2], scene.Notes[9].LabelY);
    }

    [Fact]
    public void BuildScore_NamesOff_SimpleNamesShowNothing()
    {
        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(
            Score([Note(NoteLetter.C, 0)]), firstVisibleMeasure: 0, showNoteLabels: false, simpleNoteLabels: true);

        Assert.Empty(GetNames(scene));
    }

    [Theory]
    [InlineData(NoteLetter.D, 1, "D")]
    [InlineData(NoteLetter.C, 0, "C")]
    [InlineData(NoteLetter.C, 2, null)]
    public void BuildScore_HeldKeyWithSimpleNames_IsNamedUnlessTheMeasureHasNamedIt(
        NoteLetter key,
        double beats,
        string? expectedName)
    {
        var timeline = new NoteTimeline();
        PerformedNote heldNote = timeline.Start(new Pitch(key, 0, 4), TimeSpan.FromSeconds(1));

        GrandStaffScene scene = GrandStaffSceneBuilder.BuildScore(
            Score([Note(NoteLetter.C, 0), Note(NoteLetter.E, 1), Note(NoteLetter.C, 2)]),
            firstVisibleMeasure: 0,
            performedNotes: [heldNote],
            performedNoteBeats: beats,
            simpleNoteLabels: true);

        GrandStaffNote held = Assert.Single(scene.Notes, note => note.Address is null);
        Assert.Equal(expectedName, held.LabelY is null ? null : held.Label);
    }

    [Fact]
    public void Build_FreePlayWithSimpleNames_NamesARepeatedNoteOnceInAMeasure()
    {
        // Two seconds a measure at 120 in 4/4. The last C is held from the first measure into the second one.
        GrandStaffScene scene = GrandStaffSceneBuilder.Build(
            [
                Played(NoteLetter.C, 0, 0.4),
                Played(NoteLetter.F, 0.5, 0.9, alter: 1),
                Played(NoteLetter.C, 1, 1.4),
                Played(NoteLetter.C, 1.5, 2.9),
                Played(NoteLetter.C, 3, 3.4),
            ],
            TimeSpan.FromSeconds(3.5),
            simpleNoteLabels: true);

        Assert.Equal(["C", "F#", "C"], GetNames(scene));
        Assert.Equal([true, true, false, false, true, false], scene.Notes.Select(note => note.LabelY is not null));
    }

    private static GrandStaffScene BuildSimple(Score score) =>
        GrandStaffSceneBuilder.BuildScore(score, firstVisibleMeasure: 0, simpleNoteLabels: true);

    private static string[] GetNames(GrandStaffScene scene) =>
        [.. scene.Notes.Where(note => note.LabelY is not null).Select(note => note.Label)];

    private static PerformedNote Played(NoteLetter letter, double startSeconds, double endSeconds, int alter = 0) =>
        new()
        {
            Pitch = new Pitch(letter, alter, 4),
            StartTime = TimeSpan.FromSeconds(startSeconds),
            ReleaseTime = TimeSpan.FromSeconds(endSeconds),
        };

    private static ScoreNote Note(
        NoteLetter letter,
        double beat,
        int alter = 0,
        int octave = 4,
        int measure = 0,
        Staff staff = Staff.Treble) =>
        new(new Pitch(letter, alter, octave), new NoteValue(4), measure, beat, staff);

    private static Score Score(params ScoreNote[][] measures) =>
        new(
            "test",
            new TimeSignature(4, new NoteValue(4)),
            new Tempo(120),
            0,
            [.. measures.Select(notes => new ScoreMeasure(notes, []))]);
}
