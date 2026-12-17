namespace PianoMapper.Music;

/// <summary>Writes one simultaneous triad per measure. A progression uses the key signature of its tonic.</summary>
public static class ChordExerciseComposer
{
    private static readonly NoteValue WholeNote = new(1);
    private static readonly TimeSignature Meter = new(4, new NoteValue(4));
    private static readonly IReadOnlyList<Scale> MajorKeys = Array.AsReadOnly(
        ScaleCatalog.Scales.Where(scale => scale.Type == ScaleType.Major).ToArray());
    private static readonly IReadOnlyList<Scale> MinorKeys = Array.AsReadOnly(
        ScaleCatalog.Scales.Where(scale => scale.Type == ScaleType.HarmonicMinor).ToArray());

    public static IReadOnlyList<Scale> GetKeys(ChordExercisePattern pattern) =>
        pattern == ChordExercisePattern.MinorCadence ? MinorKeys : MajorKeys;

    public static string DescribeChords(ChordExerciseOptions options)
    {
        int keyFifths = GetKeyFifths(options);
        int octave = GetOctave(options.TriadStaff);
        return string.Join(" → ", GetSteps(options.Pattern).Select(step =>
        {
            Pitch root = GetRoot(options.Key, step.Degree, octave, keyFifths);
            return $"{FormatRoot(root)} {step.Quality.ToString().ToLowerInvariant()}";
        }));
    }

    public static string GetTitle(ChordExerciseOptions options) => options.Pattern switch
    {
        ChordExercisePattern.MajorCadence => $"{options.Key.TonicName} major · I–IV–V–I",
        ChordExercisePattern.MinorCadence => $"{options.Key.TonicName} minor · i–iv–V–i",
        ChordExercisePattern.PopProgression => $"{options.Key.TonicName} major · I–V–vi–IV",
        _ => $"{DescribeChords(options)} triad",
    };

    public static Score Compose(ChordExerciseOptions options, int tempoQuarterNotesPerMinute)
    {
        int keyFifths = GetKeyFifths(options);
        int octave = GetOctave(options.TriadStaff);
        ScoreMeasure[] measures = GetSteps(options.Pattern)
            .Select((step, index) => CreateMeasure(options, step, index, octave, keyFifths))
            .ToArray();
        return new Score(GetTitle(options), Meter, new Tempo(tempoQuarterNotesPerMinute), keyFifths, measures)
        {
            KeepsWrittenStaves = true,
        };
    }

    private static ScoreMeasure CreateMeasure(
        ChordExerciseOptions options,
        ChordStep step,
        int measureIndex,
        int octave,
        int keyFifths)
    {
        Pitch root = GetRoot(options.Key, step.Degree, octave, keyFifths);
        (int third, int fifth) = step.Quality switch
        {
            ChordQuality.Major => (4, 7),
            ChordQuality.Minor => (3, 7),
            ChordQuality.Diminished => (3, 6),
            ChordQuality.Augmented => (4, 8),
            _ => throw new ArgumentOutOfRangeException(nameof(step)),
        };
        Pitch[] pitches = [root, SpellAbove(root, 2, third), SpellAbove(root, 4, fifth)];
        if (options.FitsOneOctave && !options.IsGrandStaff)
        {
            // Fold across the C boundaries by sounding pitch. B♯ and C♭ can sound outside their written octave.
            int lowerMidi = new Pitch(NoteLetter.C, 0, octave).MidiNumber;
            pitches = pitches.Select(pitch => MoveIntoOctave(pitch, lowerMidi)).OrderBy(pitch => pitch.MidiNumber).ToArray();
        }

        ScoreNote CreateNote(Pitch pitch, Staff staff, bool continuesChord = false) => new(
            pitch,
            WholeNote,
            measureIndex,
            BeatOffset: 0,
            staff,
            IsChordContinuation: continuesChord,
            Accidental: SightReadingExerciseComposer.GetPrintedAccidental(pitch, keyFifths));

        IEnumerable<ScoreNote> notes = pitches.Select((pitch, index) => CreateNote(pitch, options.TriadStaff, index > 0));
        if (options.IsGrandStaff)
        {
            var bassRoot = new Pitch(root.Letter, root.Alter, GetOctave(Staff.Bass));
            notes = notes.Append(CreateNote(bassRoot, Staff.Bass));
        }

        return new ScoreMeasure(notes.ToArray(), []);
    }

    private static Pitch GetRoot(Scale key, int degree, int octave, int keyFifths)
    {
        var letter = (NoteLetter)(((int)key.TonicLetter + degree - 1) % 7);
        int alter = degree == 1 ? key.TonicAlter : SightReadingExerciseComposer.GetKeySignatureAlter(letter, keyFifths);
        return new Pitch(letter, alter, octave);
    }

    private static Pitch SpellAbove(Pitch root, int letterSteps, int semitones)
    {
        int index = root.DiatonicIndex + letterSteps;
        var natural = new Pitch((NoteLetter)(index % 7), 0, index / 7);
        return new Pitch(natural.Letter, root.MidiNumber + semitones - natural.MidiNumber, natural.Octave);
    }

    private static Pitch MoveIntoOctave(Pitch pitch, int lowerMidi)
    {
        int shift = pitch.MidiNumber < lowerMidi ? 1 : pitch.MidiNumber >= lowerMidi + 12 ? -1 : 0;
        return new Pitch(pitch.Letter, pitch.Alter, pitch.Octave + shift);
    }

    private static string FormatRoot(Pitch pitch) => $"{pitch.Letter}{pitch.Alter switch
    {
        -1 => "♭",
        1 => "♯",
        _ => string.Empty,
    }}";

    private static int GetKeyFifths(ChordExerciseOptions options) => options.Pattern switch
    {
        ChordExercisePattern.MajorCadence or ChordExercisePattern.MinorCadence or ChordExercisePattern.PopProgression =>
            options.Key.KeyFifths,
        _ => 0,
    };

    private static int GetOctave(Staff staff) => staff switch
    {
        Staff.Treble => 4,
        Staff.Bass => 3,
        _ => throw new ArgumentOutOfRangeException(nameof(staff)),
    };

    // Triad qualities follow Open Music Theory. The major and minor cadences follow Multimodal Musicianship,
    // "Harmonic function and cadences". The pop pattern is Open Music Theory's singer/songwriter schema.
    private static ChordStep[] GetSteps(ChordExercisePattern pattern) => pattern switch
    {
        ChordExercisePattern.MajorTriad => [new(1, ChordQuality.Major)],
        ChordExercisePattern.MinorTriad => [new(1, ChordQuality.Minor)],
        ChordExercisePattern.DiminishedTriad => [new(1, ChordQuality.Diminished)],
        ChordExercisePattern.AugmentedTriad => [new(1, ChordQuality.Augmented)],
        ChordExercisePattern.MajorCadence =>
            [new(1, ChordQuality.Major), new(4, ChordQuality.Major), new(5, ChordQuality.Major), new(1, ChordQuality.Major)],
        ChordExercisePattern.MinorCadence =>
            [new(1, ChordQuality.Minor), new(4, ChordQuality.Minor), new(5, ChordQuality.Major), new(1, ChordQuality.Minor)],
        ChordExercisePattern.PopProgression =>
            [new(1, ChordQuality.Major), new(5, ChordQuality.Major), new(6, ChordQuality.Minor), new(4, ChordQuality.Major)],
        _ => throw new ArgumentOutOfRangeException(nameof(pattern)),
    };

    private enum ChordQuality { Major, Minor, Diminished, Augmented }

    private readonly record struct ChordStep(int Degree, ChordQuality Quality);
}
