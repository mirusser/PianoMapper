using PianoMapper.Music;

namespace PianoMapper.Web.Components;

/// <summary>Heights on one staff of a staff picture, in diatonic steps above its bottom line: 0 to 8 are on the staff.</summary>
internal static class StaffSteps
{
    internal const int MiddleLine = 4;

    internal static int GetStep(Pitch pitch, Staff staff) => pitch.DiatonicIndex -
        (staff == Staff.Treble ? new Pitch(NoteLetter.E, 0, 4) : new Pitch(NoteLetter.G, 0, 2)).DiatonicIndex;

    /// <summary>The ledger lines a note at <paramref name="step"/> needs, from the staff outwards.</summary>
    internal static IEnumerable<int> GetLedgerLines(int step)
    {
        for (int below = -2; below >= step; below -= 2)
        {
            yield return below;
        }

        for (int above = 10; above <= step; above += 2)
        {
            yield return above;
        }
    }
}
