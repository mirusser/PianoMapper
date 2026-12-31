namespace Pianoer.Music;

/// <summary>What the guided chord exercises play. The names are kept in the browser, so add members, never rename.</summary>
public enum ChordExercisePattern
{
    MajorTriad,
    MinorTriad,
    DiminishedTriad,
    AugmentedTriad,
    MajorCadence,
    MinorCadence,
    PopProgression,

    /// <summary>One major triad in root position, first and second inversion, and back.</summary>
    MajorInversions,

    /// <summary>One minor triad in root position, first and second inversion, and back.</summary>
    MinorInversions,

    /// <summary>
    /// I–IV–V–I in which each chord is played in the inversion nearest to the one before, as Hutchinson leads the upper voices
    /// (p. 379-380): C-E-G, C-F-A, B-D-G, C-E-G.
    /// </summary>
    MajorCadenceNearestKeys,
}
