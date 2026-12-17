namespace PianoMapper.Music;

public sealed record ChordExerciseOptions(ChordExercisePattern Pattern, Scale Key, ChordExerciseHands Hands, bool FitsOneOctave)
{
    public static ChordExerciseOptions Default { get; } = new(
        ChordExercisePattern.MajorCadence,
        ScaleCatalog.Scales[0],
        ChordExerciseHands.Right,
        FitsOneOctave: false);

    public bool IsGrandStaff => Hands == ChordExerciseHands.Both;

    public Staff TriadStaff => Hands switch
    {
        ChordExerciseHands.Right or ChordExerciseHands.Both => Staff.Treble,
        ChordExerciseHands.Left => Staff.Bass,
        _ => throw new ArgumentOutOfRangeException(nameof(Hands)),
    };
}
