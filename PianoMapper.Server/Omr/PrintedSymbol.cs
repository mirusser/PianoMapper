namespace PianoMapper.Server.Omr;

/// <summary>A symbol printed on a page.</summary>
/// <param name="Shape">What it is, in the words of Audiveris, or null when nothing tells.</param>
internal sealed record PrintedSymbol(string? Shape, PageBox Box)
{
    internal const string BlackNotehead = "NOTEHEAD_BLACK";
    internal const string VoidNotehead = "NOTEHEAD_VOID";
    internal const string WholeNotehead = "WHOLE_NOTE";
    private const string SmallSuffix = "_SMALL";

    /// <summary>What a notehead, accidental or clef adds to a note; a clef change is the same clef, printed smaller.</summary>
    internal string? Role => Shape?.EndsWith(SmallSuffix, StringComparison.Ordinal) == true ? Shape[..^SmallSuffix.Length] : Shape;

    internal bool IsNotehead => Role is BlackNotehead or VoidNotehead or WholeNotehead;

    internal bool IsClef => Shape?.Contains("CLEF", StringComparison.Ordinal) == true;

    /// <summary>What it does to the pitch of its note in semitones, or null when it is no accidental.</summary>
    internal int? Alteration => Role switch
    {
        "SHARP" => 1,
        "FLAT" => -1,
        "NATURAL" => 0,
        "DOUBLE_SHARP" => 2,
        "DOUBLE_FLAT" => -2,
        _ => null,
    };

    /// <summary>The number of the note on the bottom line under this clef, counted in white keys from C0, or null when it is no known clef.</summary>
    internal int? BottomLineNote => Role switch
    {
        "G_CLEF" => 30,
        "F_CLEF" => 18,
        _ => null,
    };
}
