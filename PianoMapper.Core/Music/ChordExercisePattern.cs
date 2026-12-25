namespace PianoMapper.Music;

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
}
