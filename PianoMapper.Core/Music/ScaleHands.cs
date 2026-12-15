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
}
