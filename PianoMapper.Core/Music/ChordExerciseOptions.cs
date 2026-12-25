namespace PianoMapper.Music;

public sealed record ChordExerciseOptions(ChordExercisePattern Pattern, Scale Key, ChordExerciseHands Hands, bool FitsOneOctave)
{
    public static ChordExerciseOptions Default { get; } = new(
        ChordExercisePattern.MajorCadence,
        ScaleCatalog.Scales[0],
        ChordExerciseHands.Right,
        FitsOneOctave: false);

    public bool IsGrandStaff => Hands == ChordExerciseHands.Both;

    /// <summary>Whether <see cref="FitsOneOctave"/> applies: folded into one octave, the inversions would all be the same chord.</summary>
    public bool CanFitOneOctave =>
        !IsGrandStaff && Pattern is not (ChordExercisePattern.MajorInversions or ChordExercisePattern.MinorInversions);

    public Staff TriadStaff => Hands switch
    {
        ChordExerciseHands.Right or ChordExerciseHands.Both => Staff.Treble,
        ChordExerciseHands.Left => Staff.Bass,
        _ => throw new ArgumentOutOfRangeException(nameof(Hands)),
    };
}
