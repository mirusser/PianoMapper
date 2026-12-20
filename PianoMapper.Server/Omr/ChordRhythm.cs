namespace PianoMapper.Server.Omr;

/// <summary>When one chord or rest starts and how it is written.</summary>
/// <param name="Onset">Its start in the bar, in <see cref="BarRhythm.TicksPerQuarter"/>.</param>
/// <param name="TypeIndex">Its note type, as an index into <see cref="BarRhythm.Types"/>.</param>
/// <param name="ActualNotes">How many notes its tuplet has in the time of <paramref name="NormalNotes"/>; equal outside tuplets.</param>
internal readonly record struct ChordRhythm(long Onset, int TypeIndex, int Dots, int ActualNotes, int NormalNotes)
{
    internal bool IsTuplet => ActualNotes != NormalNotes;

    internal bool HasRatioOf(ChordRhythm other) =>
        (long)ActualNotes * other.NormalNotes == (long)other.ActualNotes * NormalNotes;
}
