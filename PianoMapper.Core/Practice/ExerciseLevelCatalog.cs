using PianoMapper.Music;

namespace PianoMapper.Practice;

/// <summary>
/// The levels of the guided paths, each path in order. New note reading presets and rhythms append levels here when they
/// ship (levels 1-15 are the original ladder; later ones follow it in the order their presets shipped). Data only: a
/// catalog test composes every level through the exercise composer, so an invalid combination cannot be added.
/// </summary>
public static class ExerciseLevelCatalog
{
    private const int PromptCount = 8;

    public static IReadOnlyList<NoteReadingLevel> NoteReadingLevels { get; } =
    [
        Untimed(1, "Five notes · Treble · Pitch only", Staff.Treble, SightReadingPresetId.FiveNote),
        Untimed(2, "Five notes · Bass · Pitch only", Staff.Bass, SightReadingPresetId.FiveNote),
        Untimed(3, "Five notes · Grand staff · Pitch only", Staff.Treble, SightReadingPresetId.FiveNote, isGrandStaff: true),
        Untimed(4, "One octave · Treble · Pitch only", Staff.Treble, SightReadingPresetId.OneOctave),
        Untimed(5, "One octave · Bass · Pitch only", Staff.Bass, SightReadingPresetId.OneOctave),
        Timed(
            6,
            "Rhythm only · Quarter notes",
            SightReadingPresetId.FiveNote,
            NoteReadingMode.RhythmOnly,
            SightReadingRhythmPreset.Fixed,
            start: 60,
            maximum: 100),
        Timed(
            7,
            "Rhythm only · Basic 4/4",
            SightReadingPresetId.FiveNote,
            NoteReadingMode.RhythmOnly,
            SightReadingRhythmPreset.Basic,
            start: 60,
            maximum: 100),
        Timed(
            8,
            "Five notes · Pitch + rhythm · Basic 4/4",
            SightReadingPresetId.FiveNote,
            NoteReadingMode.PitchAndRhythm,
            SightReadingRhythmPreset.Basic,
            start: 60,
            maximum: 100),
        Untimed(9, "G major · Treble · Pitch only", Staff.Treble, SightReadingPresetId.GMajor),
        Untimed(10, "F major · Treble · Pitch only", Staff.Treble, SightReadingPresetId.FMajor),
        Untimed(11, "Ledger lines · Treble · Pitch only", Staff.Treble, SightReadingPresetId.LedgerLines),
        Untimed(12, "Chords · Treble · Pitch only", Staff.Treble, SightReadingPresetId.Chords),
        Timed(
            13,
            "Rhythm only · 6/8",
            SightReadingPresetId.FiveNote,
            NoteReadingMode.RhythmOnly,
            SightReadingRhythmPreset.Compound,
            start: 40,
            maximum: 70),
        Timed(
            14,
            "Five notes · Pitch + rhythm · 6/8",
            SightReadingPresetId.FiveNote,
            NoteReadingMode.PitchAndRhythm,
            SightReadingRhythmPreset.Compound,
            start: 40,
            maximum: 70),
        Timed(
            15,
            "Five notes · Pitch + hold + rhythm · Basic 4/4",
            SightReadingPresetId.FiveNote,
            NoteReadingMode.PitchHoldAndRhythm,
            SightReadingRhythmPreset.Basic,
            start: 70,
            maximum: 110),
        Untimed(16, "D major · Treble · Pitch only", Staff.Treble, SightReadingPresetId.DMajor),
        Untimed(17, "B♭ major · Treble · Pitch only", Staff.Treble, SightReadingPresetId.BFlatMajor),
        Untimed(18, "A minor · Treble · Pitch only", Staff.Treble, SightReadingPresetId.AMinor),
        Untimed(19, "Accidentals · Treble · Pitch only", Staff.Treble, SightReadingPresetId.Accidentals),
        Timed(
            20,
            "Rhythm only · Extended 4/4",
            SightReadingPresetId.FiveNote,
            NoteReadingMode.RhythmOnly,
            SightReadingRhythmPreset.Extended,
            start: 60,
            maximum: 100),
        Timed(
            21,
            "Rhythm only · 3/4 time",
            SightReadingPresetId.FiveNote,
            NoteReadingMode.RhythmOnly,
            SightReadingRhythmPreset.ThreeFour,
            start: 60,
            maximum: 100),
        Timed(
            22,
            "Rhythm only · 2/4 time",
            SightReadingPresetId.FiveNote,
            NoteReadingMode.RhythmOnly,
            SightReadingRhythmPreset.TwoFour,
            start: 60,
            maximum: 100),
        Timed(
            23,
            "Rhythm only · Syncopated 4/4",
            SightReadingPresetId.FiveNote,
            NoteReadingMode.RhythmOnly,
            SightReadingRhythmPreset.Syncopated,
            start: 60,
            maximum: 90),
    ];

    /// <summary>One octave each: C major with either hand, then divergent, which is the easier way to put the hands together.</summary>
    public static IReadOnlyList<ScaleLevel> ScaleLevels { get; } =
    [
        Scale(1, "C major · Right hand", ScaleType.Major, NoteLetter.C, ScaleHands.Right),
        Scale(2, "C major · Left hand", ScaleType.Major, NoteLetter.C, ScaleHands.Left),
        Scale(3, "C major · Both hands, divergent", ScaleType.Major, NoteLetter.C, ScaleHands.Divergent),
        Scale(4, "G major · Right hand", ScaleType.Major, NoteLetter.G, ScaleHands.Right),
        Scale(5, "G major · Left hand", ScaleType.Major, NoteLetter.G, ScaleHands.Left),
        Scale(6, "A minor · Right hand", ScaleType.NaturalMinor, NoteLetter.A, ScaleHands.Right),
        Scale(7, "A minor · Left hand", ScaleType.NaturalMinor, NoteLetter.A, ScaleHands.Left),
        Scale(8, "C major · Both hands", ScaleType.Major, NoteLetter.C, ScaleHands.Together),
        Scale(9, "F major · Right hand", ScaleType.Major, NoteLetter.F, ScaleHands.Right),
        Scale(10, "F major · Left hand", ScaleType.Major, NoteLetter.F, ScaleHands.Left),
        Scale(11, "D harmonic minor · Right hand", ScaleType.HarmonicMinor, NoteLetter.D, ScaleHands.Right),
        Scale(12, "D harmonic minor · Left hand", ScaleType.HarmonicMinor, NoteLetter.D, ScaleHands.Left),
    ];

    public static IReadOnlyList<ChordLevel> ChordLevels { get; } =
    [
        Chords(1, "Right hand", ChordExercisePattern.MajorCadence, NoteLetter.C, ChordExerciseHands.Right),
        Chords(2, "Left hand", ChordExercisePattern.MajorCadence, NoteLetter.C, ChordExerciseHands.Left),
        Chords(3, "Both hands", ChordExercisePattern.MajorCadence, NoteLetter.C, ChordExerciseHands.Both),
        Chords(4, "Both hands", ChordExercisePattern.MajorCadence, NoteLetter.G, ChordExerciseHands.Both),
        Chords(5, "Both hands", ChordExercisePattern.MinorCadence, NoteLetter.A, ChordExerciseHands.Both),
        Chords(6, "Both hands", ChordExercisePattern.MajorCadence, NoteLetter.F, ChordExerciseHands.Both),
        Chords(7, "Both hands", ChordExercisePattern.PopProgression, NoteLetter.C, ChordExerciseHands.Both),
        Chords(8, "Both hands", ChordExercisePattern.PopProgression, NoteLetter.G, ChordExerciseHands.Both),
    ];

    /// <summary>The levels of one path.</summary>
    public static IReadOnlyList<ExerciseLevel> GetLevels(PracticeExerciseKind path) => path switch
    {
        PracticeExerciseKind.NoteReading => NoteReadingLevels,
        PracticeExerciseKind.Scales => ScaleLevels,
        PracticeExerciseKind.Chords => ChordLevels,
        _ => throw new ArgumentOutOfRangeException(nameof(path)),
    };

    private static NoteReadingLevel Untimed(
        int number,
        string name,
        Staff staff,
        SightReadingPresetId presetId,
        bool isGrandStaff = false) =>
        new(
            number,
            name,
            staff,
            isGrandStaff,
            presetId,
            NoteReadingMode.PitchAndOrder,
            SightReadingRhythmPreset.Fixed,
            PromptCount,
            StartTempoPulsesPerMinute: null,
            MaximumTempoPulsesPerMinute: null);

    private static NoteReadingLevel Timed(
        int number,
        string name,
        SightReadingPresetId presetId,
        NoteReadingMode mode,
        SightReadingRhythmPreset rhythmPreset,
        int start,
        int maximum) =>
        new(number, name, Staff.Treble, false, presetId, mode, rhythmPreset, PromptCount, start, maximum);

    private static ScaleLevel Scale(int number, string name, ScaleType type, NoteLetter tonic, ScaleHands hands) =>
        new(number, name, FindKey(ScaleCatalog.Scales.Where(scale => scale.Type == type), tonic), hands);

    private static ChordLevel Chords(
        int number,
        string handsName,
        ChordExercisePattern pattern,
        NoteLetter tonic,
        ChordExerciseHands hands)
    {
        var exercise = new ChordExerciseOptions(
            pattern,
            FindKey(ChordExerciseComposer.GetKeys(pattern), tonic),
            hands,
            FitsOneOctave: false);
        return new ChordLevel(number, $"{ChordExerciseComposer.GetTitle(exercise)} · {handsName}", exercise);
    }

    private static Scale FindKey(IEnumerable<Scale> keys, NoteLetter tonic) =>
        keys.Single(key => key.TonicLetter == tonic && key.TonicAlter == 0);
}
