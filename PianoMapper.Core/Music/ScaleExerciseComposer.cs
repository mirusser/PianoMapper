namespace PianoMapper.Music;

/// <summary>
/// Writes a <see cref="Scale"/> as an exercise for one hand or both: one or two octaves up and back down in even quarter
/// notes, without repeating the top note, the last note held to fill its measure. In contrary motion one hand goes down
/// and back up instead. Nothing is random, so the same scale is always the same score.
/// </summary>
public static class ScaleExerciseComposer
{
    /// <summary>
    /// The most octaves a scale runs over. Two octaves already need three ledger lines for some keys; more would need
    /// octave lines or clef changes to stay readable.
    /// </summary>
    public const int MaximumOctaves = 2;

    /// <summary>The most octaves the left hand plays below the right with both hands.</summary>
    public const int MaximumOctavesApart = 2;

    private const int BeatsPerMeasure = 4;

    private const int SixthDegree = 5;

    private const int SeventhDegree = 6;

    private static readonly NoteValue QuarterNote = new(4);

    private static readonly NoteValue HalfNote = new(2);

    private static readonly NoteValue WholeNote = new(1);

    private static readonly int LettersPerOctave = Enum.GetValues<NoteLetter>().Length;

    /// <param name="octavesApart">
    /// With both hands in similar motion, how many octaves the left hand plays below the right: one, as the ABRSM piano
    /// syllabus asks, or two. One hand alone and contrary motion, where the hands meet in unison, ignore it.
    /// </param>
    public static Score Compose(
        Scale scale,
        ScaleHands hands,
        int tempoQuarterNotesPerMinute,
        int octaves = 1,
        int octavesApart = 1)
    {
        ArgumentNullException.ThrowIfNull(scale);
        ArgumentOutOfRangeException.ThrowIfLessThan(octaves, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(octaves, MaximumOctaves);
        ArgumentOutOfRangeException.ThrowIfLessThan(octavesApart, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(octavesApart, MaximumOctavesApart);

        Staff[] staves = hands switch
        {
            ScaleHands.Right => [Staff.Treble],
            ScaleHands.Left => [Staff.Bass],
            ScaleHands.Together or ScaleHands.Divergent or ScaleHands.Convergent => [Staff.Treble, Staff.Bass],
            _ => throw new ArgumentOutOfRangeException(nameof(hands), hands, "Unsupported hands."),
        };

        // The index of the top note, the tonic the given number of octaves above the first one.
        int topDegree = LettersPerOctave * octaves;
        int[] degrees = [.. Enumerable.Range(0, topDegree + 1), .. Enumerable.Range(0, topDegree).Reverse()];
        // Fourteen notes to an octave leave the last one either two beats of its measure or all four.
        NoteValue lastNoteValue = (degrees.Length - 1) % BeatsPerMeasure == 0 ? WholeNote : HalfNote;
        // A left hand that climbs more octaves than it is below the right would run up into the treble staff, so its top
        // octave, from the middle tonic up and back down to it, is written an octave lower under an 8va line.
        bool writesLeftHandsTopOctaveLower = hands == ScaleHands.Together && octaves > octavesApart;
        Scale wayDown = ScaleCatalog.GetWayDown(scale);
        IEnumerable<ScoreNote> notes = staves.SelectMany(staff => CancelAccidentals(degrees.Select((degree, index) => CreateNote(
            // A note where the hand turns round belongs to the way it leaves.
            GoesDown(hands, staff, index, topDegree) ? wayDown : scale,
            staff,
            GetLowestOctave(scale, staff, hands, octaves, octavesApart),
            StartsAtTheTop(hands, staff) ? topDegree - degree : degree,
            topDegree,
            index,
            index == degrees.Length - 1 ? lastNoteValue : QuarterNote,
            soundingOctavesAboveNotated: writesLeftHandsTopOctaveLower && staff == Staff.Bass && degree >= LettersPerOctave
                ? 1
                : 0)))).OrderBy(note => (note.MeasureIndex, note.BeatOffset));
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

    /// <summary>
    /// In contrary motion one hand runs down while the other runs up: the left hand out from the unison, the right hand in
    /// to it.
    /// </summary>
    private static bool StartsAtTheTop(ScaleHands hands, Staff staff) =>
        (hands == ScaleHands.Divergent && staff == Staff.Bass) || (hands == ScaleHands.Convergent && staff == Staff.Treble);

    /// <summary>Whether the hand moves down from the note at <paramref name="index"/>, or to it when it is the last one.</summary>
    private static bool GoesDown(ScaleHands hands, Staff staff, int index, int topDegree) =>
        (index >= topDegree) != StartsAtTheTop(hands, staff);

    /// <summary>
    /// Writes an accidental on a note without one that follows the same line or space with another alteration, in its own
    /// measure or the one before. Only a melodic minor has such notes: it lowers on the way down what it raised on the way up.
    /// </summary>
    private static IEnumerable<ScoreNote> CancelAccidentals(IEnumerable<ScoreNote> notes)
    {
        var lastByPosition = new Dictionary<int, ScoreNote>();
        foreach (ScoreNote note in notes)
        {
            int position = note.Pitch.DiatonicIndex - (LettersPerOctave * note.SoundingOctavesAboveNotated);
            bool isChanged = lastByPosition.TryGetValue(position, out ScoreNote? last) &&
                last.Pitch.Alter != note.Pitch.Alter &&
                note.MeasureIndex - last.MeasureIndex <= 1;
            lastByPosition[position] = note;
            yield return isChanged && note.Accidental is null
                ? note with { Accidental = SightReadingExerciseComposer.GetAccidental(note.Pitch) }
                : note;
        }
    }

    private static ScoreNote CreateNote(
        Scale scale,
        Staff staff,
        int lowestOctave,
        int degree,
        int topDegree,
        int index,
        NoteValue noteValue,
        int soundingOctavesAboveNotated)
    {
        Pitch pitch = GetPitch(scale, lowestOctave, degree);
        return new ScoreNote(
            pitch,
            noteValue,
            index / BeatsPerMeasure,
            index % BeatsPerMeasure,
            staff,
            Fingering: new ScoreFingering(GetFinger(scale, staff, degree, topDegree)),
            Accidental: SightReadingExerciseComposer.GetPrintedAccidental(pitch, scale.KeyFifths),
            SoundingOctavesAboveNotated: soundingOctavesAboveNotated);
    }

    /// <summary>
    /// Every octave repeats the fingering of the first one, as the two-octave charts do. The right hand begins each octave
    /// on the first finger of the pattern and ends the scale on its own last finger; the left hand, read from the bottom,
    /// begins the scale on its own first finger and ends each octave on the last finger of the pattern.
    /// </summary>
    private static int GetFinger(Scale scale, Staff staff, int degree, int topDegree)
    {
        int patternIndex = staff == Staff.Treble
            ? degree == topDegree ? LettersPerOctave : degree % LettersPerOctave
            : degree == 0 ? 0 : ((degree - 1) % LettersPerOctave) + 1;
        string fingering = staff == Staff.Treble ? scale.RightHandFingering : scale.LeftHandFingering;
        return fingering[patternIndex] - '0';
    }

    private static Pitch GetPitch(Scale scale, int lowestOctave, int degree)
    {
        int letterIndex = (int)scale.TonicLetter + degree;
        var letter = (NoteLetter)(letterIndex % LettersPerOctave);
        bool isRaised = scale.Type switch
        {
            ScaleType.HarmonicMinor => degree % LettersPerOctave == SeventhDegree,
            ScaleType.MelodicMinor => degree % LettersPerOctave is SixthDegree or SeventhDegree,
            _ => false,
        };
        return new Pitch(
            letter,
            SightReadingExerciseComposer.GetKeySignatureAlter(letter, scale.KeyFifths) + (isRaised ? 1 : 0),
            lowestOctave + (letterIndex / LettersPerOctave));
    }

    /// <summary>
    /// The octave of the lowest note. One hand alone over one octave stays within one ledger line of its staff. With both
    /// hands the right hand starts between G3 and F♯4, which takes up to two, and the left hand the given number of octaves
    /// below it. In contrary motion the hands meet on that tonic, so the left hand's lowest note is as many octaves below it
    /// as the scale runs over. Two octaves need up to three, with the right hand starting there too and the left hand alone
    /// two octaves below it.
    /// </summary>
    private static int GetLowestOctave(Scale scale, Staff staff, ScaleHands hands, int octaves, int octavesApart)
    {
        int lowRightHandOctave = scale.TonicLetter is NoteLetter.G or NoteLetter.A or NoteLetter.B ? 3 : 4;
        if (hands == ScaleHands.Together)
        {
            return staff == Staff.Treble ? lowRightHandOctave : lowRightHandOctave - octavesApart;
        }

        if (hands is ScaleHands.Divergent or ScaleHands.Convergent)
        {
            return staff == Staff.Treble ? lowRightHandOctave : lowRightHandOctave - octaves;
        }

        if (octaves > 1)
        {
            return staff == Staff.Treble ? lowRightHandOctave : lowRightHandOctave - 2;
        }

        return staff == Staff.Treble ? 4 : scale.TonicLetter is NoteLetter.C or NoteLetter.D ? 3 : 2;
    }
}
