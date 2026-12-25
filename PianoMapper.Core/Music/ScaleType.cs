namespace PianoMapper.Music;

/// <summary>The kinds of scale the guided scale exercises offer. Names are part of <see cref="Scale.Id"/>, so add members, never rename.</summary>
public enum ScaleType
{
    /// <summary>Whole and half steps W-W-H-W-W-W-H, exactly the notes of the key signature.</summary>
    Major,

    /// <summary>Whole and half steps W-H-W-W-H-W-W, exactly the notes of the key signature.</summary>
    NaturalMinor,

    /// <summary>The natural minor with its seventh note raised a half step, written as an accidental beside the note.</summary>
    HarmonicMinor,

    /// <summary>
    /// The natural minor with its sixth and seventh notes raised a half step on the way up. The way down is the natural minor.
    /// </summary>
    MelodicMinor,
}
