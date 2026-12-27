namespace PianoMapper.Music;

/// <summary>What a mark says about where the playing order jumps.</summary>
public enum ScoreJumpKind
{
    /// <summary>Back to the beginning ("D.C.").</summary>
    DaCapo,
    /// <summary>Back to the segno ("D.S.").</summary>
    DalSegno,
    /// <summary>After a jump back: leave here for the coda.</summary>
    ToCoda,
    /// <summary>After a jump back: the end.</summary>
    Fine,
    /// <summary>Where a D.S. goes back to.</summary>
    Segno,
    /// <summary>Where a To Coda leads to.</summary>
    Coda,
}
