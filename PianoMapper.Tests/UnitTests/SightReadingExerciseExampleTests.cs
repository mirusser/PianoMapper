using PianoMapper.Music;
using PianoMapper.Practice;

namespace PianoMapper.Tests.UnitTests;

/// <summary>What <see cref="SightReadingExerciseComposer.ComposeExample"/> shows for each level of the guided path.</summary>
public sealed class SightReadingExerciseExampleTests
{
    public static TheoryData<int> LevelNumbers => [.. ExerciseLevelCatalog.NoteReadingLevels.Select(level => level.Number)];

    /// <summary>At the learner's own pace a level is its notes: the range from low to high, or what the range is about.</summary>
    [Theory]
    [InlineData(1, "C4 D4 E4 F4 G4")]
    [InlineData(2, "C3 D3 E3 F3 G3")]
    [InlineData(3, "C4 C3 D4 D3 E4 E3 F4 F3 G4 G3")]
    [InlineData(4, "C4 D4 E4 F4 G4 A4 B4 C5")]
    [InlineData(5, "C3 D3 E3 F3 G3 A3 B3 C4")]
    [InlineData(12, "G4 A4 B4 C5 D5 E5 F#5 G5")]
    [InlineData(14, "F4 G4 A4 Bb4 C5 D5 E5 F5")]
    [InlineData(25, "A3 C4 A5 C6")]
    [InlineData(31, "C4,E4,G4 A4,C5,F5 D4,G4,B4")]
    [InlineData(6, "C4 C3 D4 D3 E4 E3 F4 F3 G4 G3 A4 A3 B4 B3 C5 C4")]
    [InlineData(22, "C4,C3 D4,D3 E4,E3 F4,F3 G4,G3")]
    [InlineData(26, "C2 E2 C4 E4")]
    [InlineData(30, "C#3 Eb3 F#3 Bb3")]
    [InlineData(20, "D4 E4 F#4 G4 A4 B4 C#5 D5")]
    [InlineData(23, "Bb4 C5 D5 Eb5 F5 G5 A5 Bb5")]
    [InlineData(16, "A4 B4 C5 D5 E5 F5 G5 A5")]
    [InlineData(29, "C#4 Eb4 F#4 Bb4")]
    public void ComposeExample_LevelAtYourOwnPace_ShowsItsNotes(int number, string expected)
    {
        Assert.Equal(expected, string.Join(' ', GetPrompts(ComposeExample(number)).Select(Name)));
    }

    /// <summary>On the beat a level is one measure of its rhythm, on the notes it is played on.</summary>
    [Theory]
    [InlineData(7, "4/4", "B4:4 B4:4 B4:4 B4:4")]
    [InlineData(8, "4/4", "B4:8[ B4:8] B4:4 B4:4 B4:4")]
    [InlineData(10, "4/4", "C4:8[ D4:8] E4:4 F4:4 G4:4")]
    [InlineData(27, "6/8", "B4:8[ B4:8- B4:8] B4:4.")]
    [InlineData(28, "6/8", "C4:8[ D4:8- E4:8] F4:4.")]
    [InlineData(18, "4/4", "C4:2 D4:4 E4:4")]
    [InlineData(19, "4/4", "B4:4. B4:8 B4:2")]
    [InlineData(11, "3/4", "B4:8[ B4:8] B4:4 B4:4")]
    [InlineData(9, "2/4", "B4:8[ B4:8] B4:4")]
    [InlineData(33, "4/4", "B4:8 B4:4 B4:8 B4:4 B4:4")]
    public void ComposeExample_LevelOnTheBeat_ShowsOneMeasureOfItsRhythm(int number, string expectedMeter, string expected)
    {
        Score example = ComposeExample(number);

        Assert.Equal(expectedMeter, $"{example.TimeSignature.Numerator}/{example.TimeSignature.BeatNoteValue.Denominator}");
        Assert.Equal(expected, string.Join(' ', Assert.Single(example.Measures).Notes.Select(NameWithLength)));
    }

    /// <summary>
    /// No level asks for these, but Practice shows them. A measure has too few notes for an octave, so on the beat it comes
    /// down from the top: from the bottom it would look like the five notes there.
    /// </summary>
    [Theory]
    [InlineData(Staff.Treble, NoteReadingMode.PitchAndRhythm, "C5:8[ B4:8] A4:4 G4:4 F4:4")]
    [InlineData(Staff.Bass, NoteReadingMode.PitchHoldAndRhythm, "C4:2 B3:4 A3:4")]
    public void ComposeExample_OneOctaveOnTheBeat_ComesDownFromTheTop(Staff staff, NoteReadingMode mode, string expected)
    {
        Score example = SightReadingExerciseComposer.ComposeExample(new SightReadingExerciseOptions(
            staff,
            SightReadingPresetId.OneOctave,
            PromptCount: 8,
            mode,
            RhythmPreset: SightReadingRhythmPreset.Basic));

        Assert.Equal(expected, string.Join(' ', Assert.Single(example.Measures).Notes.Select(NameWithLength)));
    }

    [Theory]
    [InlineData(Staff.Treble, SightReadingRhythmPreset.Fixed, "C#4 Eb4 F#4 Bb4")]
    [InlineData(Staff.Treble, SightReadingRhythmPreset.Basic, "C#4 Eb4 F#4 Bb4 G4")]
    [InlineData(Staff.Bass, SightReadingRhythmPreset.Basic, "C#3 Eb3 F#3 Bb3 G3")]
    public void ComposeExample_TimedAccidentals_ShowsSharpsAndFlatsWithUnambiguousSpelling(
        Staff staff, SightReadingRhythmPreset rhythm, string expected)
    {
        Score example = SightReadingExerciseComposer.ComposeExample(new SightReadingExerciseOptions(
            staff, SightReadingPresetId.Accidentals, 8, NoteReadingMode.PitchAndRhythm, RhythmPreset: rhythm));

        ScoreNote[] notes = Assert.Single(example.Measures).Notes.ToArray();
        Assert.Equal(expected, string.Join(' ', notes.Select(note => note.Pitch)));
        Assert.All(notes, note => Assert.Equal(SightReadingExerciseComposer.GetPrintedAccidental(note.Pitch, 0), note.Accidental));
        Assert.All(notes.Zip(notes.Skip(1)), pair => Assert.InRange(
            Math.Abs(pair.First.Pitch.DiatonicIndex - pair.Second.Pitch.DiatonicIndex), 1, 4));
        Assert.All(notes.GroupBy(note => note.Pitch.Letter), group => Assert.Single(group.Select(note => note.Pitch.Alter).Distinct()));
    }

    [Theory]
    [InlineData(Staff.Treble, NoteReadingMode.PitchAndRhythm, SightReadingRhythmPreset.Fixed, "A3 C6")]
    [InlineData(Staff.Treble, NoteReadingMode.PitchHoldAndRhythm, SightReadingRhythmPreset.Basic, "B3 B5")]
    [InlineData(Staff.Treble, NoteReadingMode.PitchHoldAndRhythm, SightReadingRhythmPreset.Extended, "B3 B5")]
    [InlineData(Staff.Bass, NoteReadingMode.PitchAndRhythm, SightReadingRhythmPreset.TwoFour, "D2 D4")]
    public void ComposeExample_TimedLedgerLines_ReachesBothEndsOfTheStaff(
        Staff staff, NoteReadingMode mode, SightReadingRhythmPreset rhythm, string expectedEnds)
    {
        Score example = SightReadingExerciseComposer.ComposeExample(new SightReadingExerciseOptions(
            staff, SightReadingPresetId.LedgerLines, 8, mode, RhythmPreset: rhythm));

        ScoreNote[] notes = Assert.Single(example.Measures).Notes.ToArray();
        Assert.Equal(expectedEnds, $"{notes[0].Pitch} {notes[^1].Pitch}");
        Assert.All(notes.Zip(notes.Skip(1)), pair => Assert.InRange(
            Math.Abs(pair.First.Pitch.DiatonicIndex - pair.Second.Pitch.DiatonicIndex), 1, 7));
    }

    [Theory]
    [InlineData(false, NoteReadingMode.PitchAndOrder, "C4 C3 D4 D3 E4 E3 F4 F3 G4 G3")]
    [InlineData(true, NoteReadingMode.PitchAndOrder, "C4,C3 D4,D3 E4,E3 F4,F3 G4,G3")]
    [InlineData(false, NoteReadingMode.PitchAndRhythm, "C4 C3 D4 D3")]
    [InlineData(true, NoteReadingMode.PitchAndRhythm, "C4,C3 D4,D3 E4,E3 F4,F3")]
    public void ComposeExample_GrandStaff_ReflectsWhetherHandsPlayTogether(bool handsTogether, NoteReadingMode mode, string expected)
    {
        Score example = SightReadingExerciseComposer.ComposeExample(new SightReadingExerciseOptions(
            Staff.Treble, SightReadingPresetId.FiveNote, 8, mode, IsGrandStaff: true, IsHandsTogether: handsTogether));

        Assert.Equal(expected, string.Join(' ', GetPrompts(example).Select(Name)));
    }

    [Fact]
    public void ComposeExample_AlternatingTimedLedgerLines_ShowsOuterLedgerLinesOnBothStaves()
    {
        Score example = SightReadingExerciseComposer.ComposeExample(new SightReadingExerciseOptions(
            Staff.Treble, SightReadingPresetId.LedgerLines, 8, NoteReadingMode.PitchAndRhythm, IsGrandStaff: true));

        Assert.Equal("A5 C2 C6 E2", string.Join(' ', GetPrompts(example).Select(Name)));
    }

    [Fact]
    public void ComposeExample_TimedChords_ShowsAllThreeChordsAndBothInversions()
    {
        Score example = SightReadingExerciseComposer.ComposeExample(new SightReadingExerciseOptions(
            Staff.Treble, SightReadingPresetId.Chords, 8, NoteReadingMode.PitchAndRhythm));

        Assert.Equal("C4,E4,G4 A4,C5,F5 D4,G4,B4 E4,G4,C5", string.Join(' ', GetPrompts(example).Select(Name)));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(12, 1)]
    [InlineData(14, -1)]
    [InlineData(20, 2)]
    [InlineData(23, -2)]
    [InlineData(16, 0)]
    [InlineData(29, 0)]
    public void ComposeExample_HasTheKeyOfTheLevel(int number, int expectedKeyFifths)
    {
        Assert.Equal(expectedKeyFifths, ComposeExample(number).KeyFifths);
    }

    /// <summary>
    /// Guards levels added later: their example is not in the lists above, but it still has to come from the exercise. On the
    /// beat the whole measure must turn up in one the composer writes for the level, at your own pace each note or chord must.
    /// </summary>
    [Theory]
    [MemberData(nameof(LevelNumbers))]
    public void ComposeExample_EveryLevel_ShowsWhatItsExercisesReallyContain(int number)
    {
        const int MostExercises = 20_000;
        SightReadingExerciseOptions options = ExerciseLevelCatalog.NoteReadingLevels.Single(level => level.Number == number).CreateOptions();
        Score example = ComposeExample(number);
        Func<Score, IEnumerable<string>> split = options.Mode.IsTimingGraded()
            ? score => score.Measures.Select(measure => string.Join(' ', measure.Notes.Select(NameWithLength)))
            : score => GetPrompts(score).SelectMany(prompt => prompt.GroupBy(note => note.Staff)).Select(Name);
        HashSet<string> unseen = [.. split(example)];

        Assert.NotEmpty(unseen);
        for (int seed = 0; seed < MostExercises && unseen.Count > 0; seed++)
        {
            Score exercise = SightReadingExerciseComposer.Compose(options, new Random(seed));
            unseen.ExceptWith(split(exercise));
            Assert.Equal((exercise.KeyFifths, exercise.TimeSignature), (example.KeyFifths, example.TimeSignature));
        }

        Assert.Empty(unseen);
    }

    private static Score ComposeExample(int number) => SightReadingExerciseComposer.ComposeExample(
        ExerciseLevelCatalog.NoteReadingLevels.Single(level => level.Number == number).CreateOptions());

    private static IEnumerable<IGrouping<(int, double), ScoreNote>> GetPrompts(Score score) =>
        score.Measures.SelectMany(measure => measure.Notes).GroupBy(note => (note.MeasureIndex, note.BeatOffset));

    private static string Name(IEnumerable<ScoreNote> prompt) => string.Join(',', prompt.Select(note => note.Pitch));

    private static string NameWithLength(ScoreNote note) =>
        $"{note.Pitch}:{note.NoteValue.Denominator}{new string('.', note.NoteValue.Dots)}{note.BeamState switch
        {
            BeamState.Begin => "[",
            BeamState.Continue => "-",
            BeamState.End => "]",
            _ => string.Empty,
        }}{(note.TiesToNext ? "~" : string.Empty)}";
}
