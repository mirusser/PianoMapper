namespace Pianoer.Music;

/// <param name="IsArpeggio">Whether the triads are played one note at a time, up and back, instead of all keys together.</param>
public sealed record ChordExerciseOptions(
    ChordExercisePattern Pattern,
    Scale Key,
    ChordExerciseHands Hands,
    bool IsArpeggio = false)
{
    public static ChordExerciseOptions Default { get; } = new(
        ChordExercisePattern.MajorCadence,
        ScaleCatalog.Scales[0],
        ChordExerciseHands.Right);

    public bool IsGrandStaff => Hands == ChordExerciseHands.Both;

    public Staff TriadStaff => Hands switch
    {
        ChordExerciseHands.Right or ChordExerciseHands.Both => Staff.Treble,
        ChordExerciseHands.Left => Staff.Bass,
        _ => throw new ArgumentOutOfRangeException(nameof(Hands)),
    };
}
