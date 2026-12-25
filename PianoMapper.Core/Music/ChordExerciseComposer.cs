namespace PianoMapper.Music;

/// <summary>
/// Writes one simultaneous triad per measure. A progression, and a triad with its inversions, uses the key signature of its
/// tonic.
/// </summary>
public static class ChordExerciseComposer
{
    private static readonly NoteValue WholeNote = new(1);
    private static readonly TimeSignature Meter = new(4, new NoteValue(4));
    private static readonly IReadOnlyList<Scale> MajorKeys = Array.AsReadOnly(
        ScaleCatalog.Scales.Where(scale => scale.Type == ScaleType.Major).ToArray());
    private static readonly IReadOnlyList<Scale> MinorKeys = Array.AsReadOnly(
        ScaleCatalog.Scales.Where(scale => scale.Type == ScaleType.HarmonicMinor).ToArray());

    /// <summary>
    /// The keys, or the roots, of a pattern. A chord with a minor third stands on the tonic of a minor key: C♯ minor, not
    /// D♭ minor, which no key signature belongs to.
    /// </summary>
    public static IReadOnlyList<Scale> GetKeys(ChordExercisePattern pattern) => pattern switch
    {
        ChordExercisePattern.MinorTriad or ChordExercisePattern.DiminishedTriad or
            ChordExercisePattern.MinorCadence or ChordExercisePattern.MinorInversions => MinorKeys,
        _ => MajorKeys,
    };

    /// <summary>The key of <paramref name="pattern"/> with the same sounding tonic as <paramref name="key"/>, e.g. C♯ for D♭.</summary>
    public static Scale GetKey(ChordExercisePattern pattern, Scale key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return GetKeys(pattern).Single(candidate => GetTonicKey(candidate) == GetTonicKey(key));

        static int GetTonicKey(Scale scale) => new Pitch(scale.TonicLetter, scale.TonicAlter, 4).MidiNumber;
    }

    /// <summary>
    /// The chords in order, e.g. "C major → F major". Inversions are chord symbols, "C → C/E → C/G": the note after the
    /// slash is the lowest one.
    /// </summary>
    public static string DescribeChords(ChordExerciseOptions options)
    {
        int keyFifths = GetKeyFifths(options);
        int octave = GetOctave(options);
        return string.Join(" → ", GetSteps(options.Pattern).Select(step =>
        {
            Pitch root = GetRoot(options.Key, step.Degree, octave, keyFifths);
            if (!IsInversions(options.Pattern))
            {
                return $"{FormatPitchClass(root)} {step.Quality.ToString().ToLowerInvariant()}";
            }

            string symbol = $"{FormatPitchClass(root)}{(step.Quality == ChordQuality.Minor ? "m" : string.Empty)}";
            return step.Inversion == 0 ? symbol : $"{symbol}/{FormatPitchClass(SpellTriad(root, step)[0])}";
        }));
    }

    public static string GetTitle(ChordExerciseOptions options) => options.Pattern switch
    {
        ChordExercisePattern.MajorCadence => $"{options.Key.TonicName} major · I–IV–V–I",
        ChordExercisePattern.MinorCadence => $"{options.Key.TonicName} minor · i–iv–V–i",
        ChordExercisePattern.PopProgression => $"{options.Key.TonicName} major · I–V–vi–IV",
        ChordExercisePattern.MajorInversions => $"{options.Key.TonicName} major · Inversions",
        ChordExercisePattern.MinorInversions => $"{options.Key.TonicName} minor · Inversions",
        _ => $"{DescribeChords(options)} triad",
    };

    public static Score Compose(ChordExerciseOptions options, int tempoQuarterNotesPerMinute)
    {
        int keyFifths = GetKeyFifths(options);
        int octave = GetOctave(options);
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
        Pitch[] pitches = SpellTriad(GetRoot(options.Key, step.Degree, octave, keyFifths), step);
        if (options.FitsOneOctave && options.CanFitOneOctave)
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
            // The lowest note of all decides the inversion, so the left hand doubles the lowest one of the triad.
            notes = notes.Append(CreateNote(ShiftOctaves(pitches[0], -1), Staff.Bass));
        }

        return new ScoreMeasure(notes.ToArray(), []);
    }

    /// <summary>The triad from its lowest note up. Each inversion moves the lowest note an octave up.</summary>
    private static Pitch[] SpellTriad(Pitch root, ChordStep step)
    {
        (int third, int fifth) = step.Quality switch
        {
            ChordQuality.Major => (4, 7),
            ChordQuality.Minor => (3, 7),
            ChordQuality.Diminished => (3, 6),
            ChordQuality.Augmented => (4, 8),
            _ => throw new ArgumentOutOfRangeException(nameof(step)),
        };
        Pitch[] pitches = [root, SpellAbove(root, 2, third), SpellAbove(root, 4, fifth)];
        return [.. pitches[step.Inversion..], .. pitches[..step.Inversion].Select(pitch => ShiftOctaves(pitch, 1))];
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
        return ShiftOctaves(pitch, shift);
    }

    private static Pitch ShiftOctaves(Pitch pitch, int octaves) => new(pitch.Letter, pitch.Alter, pitch.Octave + octaves);

    private static string FormatPitchClass(Pitch pitch) => $"{pitch.Letter}{pitch.Alter switch
    {
        -1 => "♭",
        1 => "♯",
        _ => string.Empty,
    }}";

    private static int GetKeyFifths(ChordExerciseOptions options) => options.Pattern switch
    {
        ChordExercisePattern.MajorCadence or ChordExercisePattern.MinorCadence or ChordExercisePattern.PopProgression or
            ChordExercisePattern.MajorInversions or ChordExercisePattern.MinorInversions => options.Key.KeyFifths,
        _ => 0,
    };

    /// <summary>
    /// The octave of the roots. The second inversion reaches a tenth above the root, so the left hand starts most
    /// inversions an octave lower than its other chords, where they need at most two ledger lines.
    /// </summary>
    private static int GetOctave(ChordExerciseOptions options) => options.TriadStaff switch
    {
        Staff.Treble => 4,
        Staff.Bass => IsInversions(options.Pattern) && options.Key.TonicLetter is not (NoteLetter.C or NoteLetter.D) ? 2 : 3,
        _ => throw new ArgumentOutOfRangeException(nameof(options)),
    };

    private static bool IsInversions(ChordExercisePattern pattern) =>
        pattern is ChordExercisePattern.MajorInversions or ChordExercisePattern.MinorInversions;

    // Triad qualities follow Open Music Theory. The major and minor cadences follow Multimodal Musicianship,
    // "Harmonic function and cadences". The pop pattern is Open Music Theory's singer/songwriter schema. The inversions
    // are the tonic triads of the Royal Conservatory's piano syllabus (2022), which it asks for from Preparatory B on.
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
        ChordExercisePattern.MajorInversions => CreateInversions(ChordQuality.Major),
        ChordExercisePattern.MinorInversions => CreateInversions(ChordQuality.Minor),
        _ => throw new ArgumentOutOfRangeException(nameof(pattern)),
    };

    private static ChordStep[] CreateInversions(ChordQuality quality) =>
        [new(1, quality), new(1, quality, 1), new(1, quality, 2), new(1, quality, 1), new(1, quality)];

    private enum ChordQuality { Major, Minor, Diminished, Augmented }

    private readonly record struct ChordStep(int Degree, ChordQuality Quality, int Inversion = 0);
}
