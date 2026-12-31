using Pianoer.Music;

namespace Pianoer.Practice;

/// <summary>
/// The levels of the guided paths, each path easiest first. The history does not store which level a run belonged to: a
/// level finds its runs by their settings (<see cref="ExerciseLevel.Matches"/>), so a level can be added anywhere in its path,
/// moved or renamed, and the learner's passes stay. Data only: a catalog test composes every level through the exercise
/// composer, so an invalid combination cannot be added.
/// </summary>
public static class ExerciseLevelCatalog
{
    private const int PromptCount = 8;

    /// <summary>
    /// Every range comes on the treble staff and then on the bass staff. The keys, meters and rhythms come in the order of the
    /// sight-reading parameters of the ABRSM piano syllabus 2025 and 2026: C major, 4/4 and 2/4 (Initial), G and F major,
    /// A minor and 3/4 (Grade 1), D major, whole notes, dotted quarter notes and hands together (Grade 2), B♭ major (Grade 3),
    /// 6/8 and chromatic notes (Grade 4), chords and syncopation (Grade 5). It says nothing about ledger lines, which come
    /// before 6/8 here.
    /// </summary>
    public static IReadOnlyList<NoteReadingLevel> NoteReadingLevels { get; } =
    [
        Untimed(1, "Five notes · Treble · Pitch only", Staff.Treble, SightReadingPresetId.FiveNote),
        Untimed(2, "Five notes · Bass · Pitch only", Staff.Bass, SightReadingPresetId.FiveNote),
        Untimed(3, "Five notes · Grand staff · Pitch only", Staff.Treble, SightReadingPresetId.FiveNote, isGrandStaff: true),
        Untimed(4, "One octave · Treble · Pitch only", Staff.Treble, SightReadingPresetId.OneOctave),
        Untimed(5, "One octave · Bass · Pitch only", Staff.Bass, SightReadingPresetId.OneOctave),
        Untimed(6, "One octave · Grand staff · Pitch only", Staff.Treble, SightReadingPresetId.OneOctave, isGrandStaff: true),
        Timed(7, "Rhythm only · Quarter notes", NoteReadingMode.RhythmOnly, SightReadingRhythmPreset.Fixed, start: 60, maximum: 100),
        Timed(8, "Rhythm only · Basic 4/4", NoteReadingMode.RhythmOnly, SightReadingRhythmPreset.Basic, start: 60, maximum: 100),
        Timed(9, "Rhythm only · 2/4 time", NoteReadingMode.RhythmOnly, SightReadingRhythmPreset.TwoFour, start: 60, maximum: 100),
        Timed(
            10,
            "Five notes · Pitch + rhythm · Basic 4/4",
            NoteReadingMode.PitchAndRhythm,
            SightReadingRhythmPreset.Basic,
            start: 60,
            maximum: 100),
        Timed(11, "Rhythm only · 3/4 time", NoteReadingMode.RhythmOnly, SightReadingRhythmPreset.ThreeFour, start: 60, maximum: 100),
        Untimed(12, "G major · Treble · Pitch only", Staff.Treble, SightReadingPresetId.GMajor),
        Untimed(13, "G major · Bass · Pitch only", Staff.Bass, SightReadingPresetId.GMajor),
        Untimed(14, "F major · Treble · Pitch only", Staff.Treble, SightReadingPresetId.FMajor),
        Untimed(15, "F major · Bass · Pitch only", Staff.Bass, SightReadingPresetId.FMajor),
        Untimed(16, "A minor · Treble · Pitch only", Staff.Treble, SightReadingPresetId.AMinor),
        Untimed(17, "A minor · Bass · Pitch only", Staff.Bass, SightReadingPresetId.AMinor),
        Timed(
            18,
            "Five notes · Pitch + hold + rhythm · Basic 4/4",
            NoteReadingMode.PitchHoldAndRhythm,
            SightReadingRhythmPreset.Basic,
            start: 70,
            maximum: 110),
        Timed(19, "Rhythm only · Extended 4/4", NoteReadingMode.RhythmOnly, SightReadingRhythmPreset.Extended, start: 60, maximum: 100),
        Untimed(20, "D major · Treble · Pitch only", Staff.Treble, SightReadingPresetId.DMajor),
        Untimed(21, "D major · Bass · Pitch only", Staff.Bass, SightReadingPresetId.DMajor),
        Untimed(
            22,
            "Five notes · Grand staff · Hands together · Pitch only",
            Staff.Treble,
            SightReadingPresetId.FiveNote,
            isGrandStaff: true,
            isHandsTogether: true),
        Untimed(23, "B♭ major · Treble · Pitch only", Staff.Treble, SightReadingPresetId.BFlatMajor),
        Untimed(24, "B♭ major · Bass · Pitch only", Staff.Bass, SightReadingPresetId.BFlatMajor),
        Untimed(25, "Ledger lines · Treble · Pitch only", Staff.Treble, SightReadingPresetId.LedgerLines),
        Untimed(26, "Ledger lines · Bass · Pitch only", Staff.Bass, SightReadingPresetId.LedgerLines),
        Timed(27, "Rhythm only · 6/8", NoteReadingMode.RhythmOnly, SightReadingRhythmPreset.Compound, start: 40, maximum: 70),
        Timed(
            28,
            "Five notes · Pitch + rhythm · 6/8",
            NoteReadingMode.PitchAndRhythm,
            SightReadingRhythmPreset.Compound,
            start: 40,
            maximum: 70),
        Untimed(29, "Accidentals · Treble · Pitch only", Staff.Treble, SightReadingPresetId.Accidentals),
        Untimed(30, "Accidentals · Bass · Pitch only", Staff.Bass, SightReadingPresetId.Accidentals),
        Untimed(31, "Chords · Treble · Pitch only", Staff.Treble, SightReadingPresetId.Chords),
        Untimed(32, "Chords · Bass · Pitch only", Staff.Bass, SightReadingPresetId.Chords),
        Timed(33, "Rhythm only · Syncopated 4/4", NoteReadingMode.RhythmOnly, SightReadingRhythmPreset.Syncopated, start: 60, maximum: 90),
    ];

    /// <summary>
    /// One octave each: C major with either hand, then divergent, which is the easier way to put the hands together. A minor
    /// comes in all three forms, so the raised notes are the only new thing in the second and third.
    /// </summary>
    public static IReadOnlyList<ScaleLevel> ScaleLevels { get; } =
    [
        Scale(1, "C major · Right hand", ScaleType.Major, NoteLetter.C, ScaleHands.Right),
        Scale(2, "C major · Left hand", ScaleType.Major, NoteLetter.C, ScaleHands.Left),
        Scale(3, "C major · Both hands, divergent", ScaleType.Major, NoteLetter.C, ScaleHands.Divergent),
        Scale(4, "G major · Right hand", ScaleType.Major, NoteLetter.G, ScaleHands.Right),
        Scale(5, "G major · Left hand", ScaleType.Major, NoteLetter.G, ScaleHands.Left),
        Scale(6, "A natural minor · Right hand", ScaleType.NaturalMinor, NoteLetter.A, ScaleHands.Right),
        Scale(7, "A natural minor · Left hand", ScaleType.NaturalMinor, NoteLetter.A, ScaleHands.Left),
        Scale(8, "C major · Both hands", ScaleType.Major, NoteLetter.C, ScaleHands.Together),
        Scale(9, "F major · Right hand", ScaleType.Major, NoteLetter.F, ScaleHands.Right),
        Scale(10, "F major · Left hand", ScaleType.Major, NoteLetter.F, ScaleHands.Left),
        Scale(11, "A harmonic minor · Right hand", ScaleType.HarmonicMinor, NoteLetter.A, ScaleHands.Right),
        Scale(12, "A harmonic minor · Left hand", ScaleType.HarmonicMinor, NoteLetter.A, ScaleHands.Left),
        Scale(13, "D harmonic minor · Right hand", ScaleType.HarmonicMinor, NoteLetter.D, ScaleHands.Right),
        Scale(14, "D harmonic minor · Left hand", ScaleType.HarmonicMinor, NoteLetter.D, ScaleHands.Left),
        Scale(15, "D major · Right hand", ScaleType.Major, NoteLetter.D, ScaleHands.Right),
        Scale(16, "D major · Left hand", ScaleType.Major, NoteLetter.D, ScaleHands.Left),
        Scale(17, "A melodic minor · Right hand", ScaleType.MelodicMinor, NoteLetter.A, ScaleHands.Right),
        Scale(18, "A melodic minor · Left hand", ScaleType.MelodicMinor, NoteLetter.A, ScaleHands.Left),
        Scale(19, "G major · Both hands", ScaleType.Major, NoteLetter.G, ScaleHands.Together),
    ];

    /// <summary>
    /// The inversions of a key follow its cadence, whose first chord they turn over. The arpeggios come last and take the
    /// chords and the order of the first three levels, so that playing a chord one note at a time is the only new thing.
    /// </summary>
    public static IReadOnlyList<ChordLevel> ChordLevels { get; } =
    [
        Chords(1, "Right hand", ChordExercisePattern.MajorCadence, NoteLetter.C, ChordExerciseHands.Right),
        Chords(2, "Left hand", ChordExercisePattern.MajorCadence, NoteLetter.C, ChordExerciseHands.Left),
        Chords(3, "Both hands", ChordExercisePattern.MajorCadence, NoteLetter.C, ChordExerciseHands.Both),
        Chords(4, "Right hand", ChordExercisePattern.MajorInversions, NoteLetter.C, ChordExerciseHands.Right),
        Chords(5, "Left hand", ChordExercisePattern.MajorInversions, NoteLetter.C, ChordExerciseHands.Left),
        Chords(6, "Both hands", ChordExercisePattern.MajorCadence, NoteLetter.G, ChordExerciseHands.Both),
        Chords(7, "Both hands", ChordExercisePattern.MinorCadence, NoteLetter.A, ChordExerciseHands.Both),
        Chords(8, "Right hand", ChordExercisePattern.MinorInversions, NoteLetter.A, ChordExerciseHands.Right),
        Chords(9, "Left hand", ChordExercisePattern.MinorInversions, NoteLetter.A, ChordExerciseHands.Left),
        Chords(10, "Both hands", ChordExercisePattern.MajorCadence, NoteLetter.F, ChordExerciseHands.Both),
        Chords(11, "Both hands", ChordExercisePattern.PopProgression, NoteLetter.C, ChordExerciseHands.Both),
        Chords(12, "Both hands", ChordExercisePattern.PopProgression, NoteLetter.G, ChordExerciseHands.Both),
        Chords(13, "Right hand", ChordExercisePattern.MajorCadence, NoteLetter.C, ChordExerciseHands.Right, isArpeggio: true),
        Chords(14, "Left hand", ChordExercisePattern.MajorCadence, NoteLetter.C, ChordExerciseHands.Left, isArpeggio: true),
        Chords(15, "Both hands", ChordExercisePattern.MajorCadence, NoteLetter.C, ChordExerciseHands.Both, isArpeggio: true),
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
        bool isGrandStaff = false,
        bool isHandsTogether = false) =>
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
            MaximumTempoPulsesPerMinute: null,
            isHandsTogether);

    /// <summary>A rhythm level plays the five notes, or none of them when it is rhythm only: the beat is what it is about.</summary>
    private static NoteReadingLevel Timed(
        int number,
        string name,
        NoteReadingMode mode,
        SightReadingRhythmPreset rhythmPreset,
        int start,
        int maximum) =>
        new(number, name, Staff.Treble, false, SightReadingPresetId.FiveNote, mode, rhythmPreset, PromptCount, start, maximum);

    private static ScaleLevel Scale(int number, string name, ScaleType type, NoteLetter tonic, ScaleHands hands) =>
        new(number, name, FindKey(ScaleCatalog.Scales.Where(scale => scale.Type == type), tonic), hands);

    private static ChordLevel Chords(
        int number,
        string handsName,
        ChordExercisePattern pattern,
        NoteLetter tonic,
        ChordExerciseHands hands,
        bool isArpeggio = false)
    {
        var exercise = new ChordExerciseOptions(
            pattern,
            FindKey(ChordExerciseComposer.GetKeys(pattern), tonic),
            hands,
            isArpeggio);
        return new ChordLevel(number, $"{ChordExerciseComposer.GetTitle(exercise)} · {handsName}", exercise);
    }

    private static Scale FindKey(IEnumerable<Scale> keys, NoteLetter tonic) =>
        keys.Single(key => key.TonicLetter == tonic && key.TonicAlter == 0);
}
