namespace PianoMapper.Web.Rendering;

public enum GrandStaffDirectionKind
{
    /// <summary>Upright text whose left edge stands at its onset: a tempo word or mark, a chord symbol, a segno or coda.</summary>
    Text,
    /// <summary>A word about expression ("cresc.", "dolce"), in italics like the dynamics it stands among.</summary>
    Expression,
    /// <summary>A rehearsal mark: text in a box.</summary>
    BoxedText,
    /// <summary>A dynamic's letters, centered on its onset.</summary>
    Dynamics,
    /// <summary>A pedal sign of the music font, centered on its onset.</summary>
    Pedal,
    Hairpin,
}
