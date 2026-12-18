using PianoMapper.Music;
using PianoMapper.Web.Practice;
using PianoMapper.Web.Rendering;

namespace PianoMapper.Tests.UnitTests;

public sealed class ShownWrongKeysTests
{
    private static readonly ScoreNote C4 = Note(NoteLetter.C, 0, 4);
    private static readonly ScoreNote G4 = Note(NoteLetter.G, 0, 4);

    [Fact]
    public void Add_WrongKeyInAChord_IsGradedAgainstTheNearestNoteAtTheChordsBeat()
    {
        var shown = new ShownWrongKeys();

        shown.Add(Held(NoteLetter.F, 1), Expected(C4, G4), onsetBeats: 4);

        Assert.Equal(new WrongKeyPress(new Pitch(NoteLetter.F, 1, 4), G4, 4), Assert.Single(shown.Presses));
    }

    [Fact]
    public void Add_NothingLeftToPlay_ShowsNothing()
    {
        var shown = new ShownWrongKeys();

        shown.Add(Held(NoteLetter.D, 1), Expected(), onsetBeats: null);

        Assert.Empty(shown.Presses);
    }

    [Fact]
    public void KeyDown_NextKey_EndsTheReleasedWrongKeysAndKeepsTheHeldOnes()
    {
        var shown = new ShownWrongKeys();
        shown.Add(Released(NoteLetter.D, 1), Expected(C4), onsetBeats: 0);
        shown.Add(Held(NoteLetter.E, 0), Expected(C4), onsetBeats: 0);

        shown.KeyDown();

        Assert.Equal(new Pitch(NoteLetter.E, 0, 4), Assert.Single(shown.Presses).Key);
    }

    [Fact]
    public void Presses_ReleasedWrongKey_StaysUntilTheNextKey()
    {
        var shown = new ShownWrongKeys();

        shown.Add(Released(NoteLetter.D, 1), Expected(C4), onsetBeats: 0);

        Assert.Single(shown.Presses);
    }

    [Fact]
    public void Clear_RemovesEveryWrongKey()
    {
        var shown = new ShownWrongKeys();
        shown.Add(Held(NoteLetter.D, 1), Expected(C4), onsetBeats: 0);

        shown.Clear();

        Assert.Empty(shown.Presses);
    }

    private static IReadOnlySet<ScoreNote> Expected(params ScoreNote[] notes) =>
        new HashSet<ScoreNote>(notes, ReferenceEqualityComparer.Instance);

    private static ScoreNote Note(NoteLetter letter, int alter, int octave) =>
        new(new Pitch(letter, alter, octave), new NoteValue(4), 0, 0, Staff.Treble);

    private static PerformedNote Held(NoteLetter letter, int alter) =>
        new() { Pitch = new Pitch(letter, alter, 4), StartTime = TimeSpan.Zero };

    private static PerformedNote Released(NoteLetter letter, int alter) =>
        PerformedNote.Completed(new Pitch(letter, alter, 4), TimeSpan.Zero, TimeSpan.FromSeconds(0.2));
}
