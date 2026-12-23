using PianoMapper.Music;
using PianoMapper.Practice;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

public sealed class PianoKeyRangeTests
{
    [Fact]
    public void MiddleC_IsTheOneKey()
    {
        Assert.Equal((60, 60), Midi(PianoKeyRange.MiddleC));
    }

    [Theory]
    [InlineData(SightReadingPresetId.FiveNote, Staff.Treble, false, "C4", "G4")]
    [InlineData(SightReadingPresetId.FiveNote, Staff.Bass, false, "C3", "G3")]
    [InlineData(SightReadingPresetId.FiveNote, Staff.Bass, true, "C3", "G4")]
    [InlineData(SightReadingPresetId.LedgerLines, Staff.Treble, false, "A3", "C6")]
    [InlineData(SightReadingPresetId.LedgerLines, Staff.Treble, true, "C2", "C6")]
    [InlineData(SightReadingPresetId.DMajor, Staff.Bass, false, "D2", "D3")]
    // B flat 4 is the lowest and highest letter's own flat, not the plain B.
    [InlineData(SightReadingPresetId.BFlatMajor, Staff.Treble, false, "Bb4", "Bb5")]
    public void ForExercise_SingleNotes_SpansTheWholeRangeOfTheStaves(
        SightReadingPresetId preset,
        Staff staff,
        bool isGrandStaff,
        string lowest,
        string highest)
    {
        PianoKeyRange range = PianoKeyRange.ForExercise(
            new SightReadingExerciseOptions(staff, preset, PromptCount: 4, NoteReadingMode.PitchAndOrder, isGrandStaff));

        Assert.Equal((MidiOf(lowest), MidiOf(highest)), Midi(range));
    }

    [Fact]
    public void ForExercise_RhythmOnly_IsTheOneNoteItRepeats()
    {
        PianoKeyRange range = PianoKeyRange.ForExercise(
            new SightReadingExerciseOptions(Staff.Bass, SightReadingPresetId.FiveNote, PromptCount: 4, NoteReadingMode.RhythmOnly));

        Assert.Equal((MidiOf("D3"), MidiOf("D3")), Midi(range));
    }

    [Fact]
    public void ForScore_SpansTheNotesOfBothStaves()
    {
        PianoKeyRange? range = PianoKeyRange.ForScore(CreateScore((NoteLetter.G, 4, Staff.Treble), (NoteLetter.E, 2, Staff.Bass)));

        Assert.Equal((MidiOf("E2"), MidiOf("G4")), Midi(range!));
    }

    [Fact]
    public void ForScore_NoNotes_IsNull()
    {
        Assert.Null(PianoKeyRange.ForScore(CreateScore()));
    }

    [Fact]
    public void ForScore_NotesThePianoDoesNotHave_StopsAtItsLastKeys()
    {
        PianoKeyRange? range = PianoKeyRange.ForScore(CreateScore((NoteLetter.C, 0, Staff.Bass), (NoteLetter.G, 8, Staff.Treble)));

        Assert.Equal((MidiOf("A0"), MidiOf("C8")), Midi(range!));
    }

    private static (int Lowest, int Highest) Midi(PianoKeyRange range) => (range.LowestMidiNumber, range.HighestMidiNumber);

    private static int MidiOf(string pitch) =>
        Pitch.TryParse(pitch, out Pitch parsed) ? parsed.MidiNumber : throw new ArgumentException("Not a pitch.", nameof(pitch));

    private static Score CreateScore(params (NoteLetter Letter, int Octave, Staff Staff)[] notes) => new(
        "Test",
        new TimeSignature(4, new NoteValue(4)),
        new Tempo(60),
        KeyFifths: 0,
        [
            new ScoreMeasure(
                [.. notes.Select(note => new ScoreNote(
                    new Pitch(note.Letter, 0, note.Octave),
                    new NoteValue(4),
                    MeasureIndex: 0,
                    BeatOffset: 0,
                    note.Staff))],
                []),
        ]);
}
