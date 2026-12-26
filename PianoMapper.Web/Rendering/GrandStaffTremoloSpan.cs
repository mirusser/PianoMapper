namespace PianoMapper.Web.Rendering;

/// <summary>What the strokes of a two-note tremolo stand between, clear of it on both sides.</summary>
public enum GrandStaffTremoloSpan
{
    /// <summary>A beam, which joins its stems.</summary>
    None,
    BetweenStems,

    /// <summary>Whole notes have no stems.</summary>
    BetweenHeads,
}
