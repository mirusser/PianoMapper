namespace PianoMapper.Music;

/// <summary>Which hands play a guided scale.</summary>
public enum ScaleHands
{
    Right,

    Left,

    /// <summary>
    /// Both hands play the same notes at the same time, the left hand an octave below the right (the ABRSM spacing) or two
    /// octaves below, as <see cref="ScaleExerciseComposer.Compose"/> is asked.
    /// </summary>
    Together,

    /// <summary>
    /// Contrary motion out from one key: both hands start on the same tonic, in unison as in ABRSM's contrary-motion
    /// scales, the right hand climbs while the left hand descends, and both come back to it.
    /// </summary>
    Divergent,

    /// <summary>
    /// Contrary motion in to one key: the hands start on the tonics the chosen number of octaves above and below it, come
    /// together to it in unison and go back out.
    /// </summary>
    Convergent,
}
