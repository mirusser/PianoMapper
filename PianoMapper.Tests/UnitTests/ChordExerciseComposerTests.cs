using PianoMapper.Music;

namespace PianoMapper.Tests.UnitTests;

public sealed class ChordExerciseComposerTests
{
    [Theory]
    [InlineData(ChordExercisePattern.MajorTriad, "C", "C4 E4 G4")]
    [InlineData(ChordExercisePattern.MinorTriad, "C", "C4 Eb4 G4")]
    [InlineData(ChordExercisePattern.DiminishedTriad, "B", "B4 D5 F5")]
    [InlineData(ChordExercisePattern.AugmentedTriad, "F♯", "F#4 A#4 Cx5")]
    [InlineData(ChordExercisePattern.MajorCadence, "C", "C4 E4 G4|F4 A4 C5|G4 B4 D5|C4 E4 G4")]
    [InlineData(ChordExercisePattern.MinorCadence, "A", "A4 C5 E5|D4 F4 A4|E4 G#4 B4|A4 C5 E5")]
    [InlineData(ChordExercisePattern.PopProgression, "F", "F4 A4 C5|C4 E4 G4|D4 F4 A4|Bb4 D5 F5")]
    public void Compose_PatternAndKey_WritesTheSpelledTriadsInOrder(
        ChordExercisePattern pattern,
        string tonic,
        string expected)
    {
        Scale selectedKey = ChordExerciseComposer.GetKeys(pattern).Single(scale => scale.TonicName == tonic);
        var options = new ChordExerciseOptions(pattern, selectedKey, ChordExerciseHands.Right, FitsOneOctave: false);

        Score score = ChordExerciseComposer.Compose(options, 84);

        Assert.Equal(84, score.Tempo.BeatsPerMinute);
        Assert.Equal(
            expected.Split('|'),
            score.Measures.Select(measure => string.Join(' ', measure.Notes.Select(note => note.Pitch))));
        Assert.Equal(new TimeSignature(4, new NoteValue(4)), score.TimeSignature);
        Assert.All(score.Measures, measure =>
        {
            Assert.Equal([false, true, true], measure.Notes.Select(note => note.IsChordContinuation));
            Assert.All(measure.Notes, note =>
            {
                Assert.Equal(0, note.BeatOffset);
                Assert.Equal(new NoteValue(1), note.NoteValue);
            });
        });
    }

    [Fact]
    public void Compose_MinorDominant_PrintsTheRaisedLeadingToneAgainstTheKeySignature()
    {
        Scale eFlatMinor = ScaleCatalog.Scales.Single(scale => scale is
            { TonicLetter: NoteLetter.E, TonicAlter: -1, Type: ScaleType.HarmonicMinor });
        var options = new ChordExerciseOptions(
            ChordExercisePattern.MinorCadence, eFlatMinor, ChordExerciseHands.Left, FitsOneOctave: false);

        Score score = ChordExerciseComposer.Compose(options, 60);

        Assert.Equal(-6, score.KeyFifths);
        ScoreNote leadingTone = score.Measures[2].Notes[1];
        Assert.Equal(new Pitch(NoteLetter.D, 0, 4), leadingTone.Pitch);
        Assert.Equal(ScoreAccidental.Natural, leadingTone.Accidental);
        Assert.True(score.KeepsWrittenStaves);
    }

    [Fact]
    public void Compose_BothHands_WritesEachRootBelowItsTrebleTriadAtTheSameOnset()
    {
        ChordExerciseOptions options = ChordExerciseOptions.Default with
        {
            Hands = ChordExerciseHands.Both,
            FitsOneOctave = true,
        };

        Score score = ChordExerciseComposer.Compose(options, 60);

        Assert.True(score.KeepsWrittenStaves);
        Assert.Equal([48, 53, 55, 48], score.Measures.Select(measure =>
            Assert.Single(measure.Notes, note => note.Staff == Staff.Bass).Pitch.MidiNumber));
        Assert.Equal(["C4 E4 G4", "F4 A4 C5", "G4 B4 D5", "C4 E4 G4"], score.Measures.Select(measure =>
            string.Join(' ', measure.Notes.Where(note => note.Staff == Staff.Treble).Select(note => note.Pitch))));
        Assert.All(score.Measures, measure => Assert.All(measure.Notes, note =>
        {
            Assert.Equal(0, note.BeatOffset);
            Assert.Equal(new NoteValue(1), note.NoteValue);
        }));
    }

    [Theory]
    [InlineData(ChordExerciseHands.Right, Staff.Treble, 60)]
    [InlineData(ChordExerciseHands.Left, Staff.Bass, 48)]
    public void Compose_OneOctaveVoicing_FitsEveryKeyAndPatternWithoutChangingChordTones(
        ChordExerciseHands hands,
        Staff staff,
        int lowestMidi)
    {
        foreach (ChordExercisePattern pattern in Enum.GetValues<ChordExercisePattern>())
        {
            Assert.Equal(12, ChordExerciseComposer.GetKeys(pattern).Count);
            foreach (Scale key in ChordExerciseComposer.GetKeys(pattern))
            {
                var options = new ChordExerciseOptions(pattern, key, hands, FitsOneOctave: false);
                Score rootPosition = ChordExerciseComposer.Compose(options, 60);
                Score compact = ChordExerciseComposer.Compose(options with { FitsOneOctave = true }, 60);

                Assert.Equal(rootPosition.Measures.Count, compact.Measures.Count);
                for (int measure = 0; measure < compact.Measures.Count; measure++)
                {
                    IReadOnlyList<ScoreNote> notes = compact.Measures[measure].Notes;
                    Assert.All(notes, note =>
                    {
                        Assert.Equal(staff, note.Staff);
                        Assert.InRange(note.Pitch.MidiNumber, lowestMidi, lowestMidi + 11);
                    });
                    Assert.Equal(
                        rootPosition.Measures[measure].Notes.Select(note => note.Pitch.MidiNumber % 12).Order(),
                        notes.Select(note => note.Pitch.MidiNumber % 12));
                }
            }
        }
    }
}
