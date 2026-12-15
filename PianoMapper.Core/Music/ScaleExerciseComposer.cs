namespace PianoMapper.Music;

/// <summary>
/// Writes a <see cref="Scale"/> as an exercise for one hand or both: one octave up and back down in even quarter notes,
/// without repeating the top note, the last note held to fill its measure. Nothing is random, so the same scale is always
/// the same score.
/// </summary>
public static class ScaleExerciseComposer
{
    private const int BeatsPerMeasure = 4;

    /// <summary>The index of the top note, the tonic an octave above the first one.</summary>
    private const int TopDegree = 7;

    private const int SeventhDegree = 6;

    private static readonly NoteValue QuarterNote = new(4);

    private static readonly NoteValue HalfNote = new(2);

    private static readonly int LettersPerOctave = Enum.GetValues<NoteLetter>().Length;

    public static Score Compose(Scale scale, ScaleHands hands, int tempoQuarterNotesPerMinute)
    {
        ArgumentNullException.ThrowIfNull(scale);

        Staff[] staves = hands switch
        {
            ScaleHands.Right => [Staff.Treble],
            ScaleHands.Left => [Staff.Bass],
            ScaleHands.Together => [Staff.Treble, Staff.Bass],
            _ => throw new ArgumentOutOfRangeException(nameof(hands), hands, "Unsupported hands."),
        };
        int[] degrees = [.. Enumerable.Range(0, TopDegree + 1), .. Enumerable.Range(0, TopDegree).Reverse()];
        IEnumerable<ScoreNote> notes = degrees.SelectMany((degree, index) => staves.Select(staff => CreateNote(
            scale,
            staff,
            GetLowestOctave(scale, staff, hands),
            degree,
            index,
            index == degrees.Length - 1 ? HalfNote : QuarterNote)));
        return new Score(
            $"{scale.Name} scale",
            new TimeSignature(BeatsPerMeasure, QuarterNote),
            new Tempo(tempoQuarterNotesPerMinute),
            scale.KeyFifths,
            notes
                .GroupBy(note => note.MeasureIndex)
                .Select(measure => new ScoreMeasure(measure.ToArray(), []))
                .ToArray())
        {
            KeepsWrittenStaves = true,
        };
    }

    private static ScoreNote CreateNote(
        Scale scale,
        Staff staff,
        int lowestOctave,
        int degree,
        int index,
        NoteValue noteValue)
    {
        Pitch pitch = GetPitch(scale, lowestOctave, degree);
        string fingering = staff == Staff.Treble ? scale.RightHandFingering : scale.LeftHandFingering;
        return new ScoreNote(
            pitch,
            noteValue,
            index / BeatsPerMeasure,
            index % BeatsPerMeasure,
            staff,
            Fingering: new ScoreFingering(fingering[degree] - '0'),
            Accidental: SightReadingExerciseComposer.GetPrintedAccidental(pitch, scale.KeyFifths));
    }

    private static Pitch GetPitch(Scale scale, int lowestOctave, int degree)
    {
        int letterIndex = (int)scale.TonicLetter + degree;
        var letter = (NoteLetter)(letterIndex % LettersPerOctave);
        bool isRaised = scale.Type == ScaleType.HarmonicMinor && degree == SeventhDegree;
        return new Pitch(
            letter,
            SightReadingExerciseComposer.GetKeySignatureAlter(letter, scale.KeyFifths) + (isRaised ? 1 : 0),
            lowestOctave + (letterIndex / LettersPerOctave));
    }

    /// <summary>
    /// The octave of the first note. One hand alone stays within one ledger line of its staff. Both hands play an octave
    /// apart, as the ABRSM piano syllabus asks, which takes up to two: the right hand starts between G3 and F♯4.
    /// </summary>
    private static int GetLowestOctave(Scale scale, Staff staff, ScaleHands hands)
    {
        if (hands == ScaleHands.Together)
        {
            int rightHandOctave = scale.TonicLetter is NoteLetter.G or NoteLetter.A or NoteLetter.B ? 3 : 4;
            return staff == Staff.Treble ? rightHandOctave : rightHandOctave - 1;
        }

        return staff == Staff.Treble ? 4 : scale.TonicLetter is NoteLetter.C or NoteLetter.D ? 3 : 2;
    }
}
