namespace PianoMapper.Server.Omr;

/// <summary>The operation kinds of the version 2 correction contract (docs/ai-score-import-contract.md).</summary>
internal static class ScoreCorrectionKinds
{
    internal const string Pitch = "pitch";
    internal const string Rhythm = "rhythm";
    internal const string Fingering = "fingering";
    internal const string RemoveTuplet = "removeTuplet";
    internal const string Insert = "insert";
    internal const string Delete = "delete";
    internal const string Swap = "swap";
    internal const string RemoveMark = "removeMark";
    internal const string Ornament = "ornament";
    internal const string MeasureTiming = "measureTiming";
    internal const string Regroup = "regroup";
    internal const string OpeningTempo = "openingTempo";
    internal const string OpeningPedal = "openingPedal";
    internal const string Ending = "ending";

    internal const string Before = "before";
    internal const string After = "after";

    /// <summary>The mark a <see cref="RemoveMark"/> takes off together with its other end.</summary>
    internal const string Slur = "slur";

    internal static IReadOnlyList<string> All { get; } =
        [Pitch, Rhythm, Fingering, RemoveTuplet, Insert, Delete, Swap, RemoveMark, Ornament, MeasureTiming, Regroup, OpeningTempo, OpeningPedal, Ending];

    internal static IReadOnlyList<string> Positions { get; } = [Before, After];

    /// <summary>The <c>articulations</c> children a <see cref="RemoveMark"/> may take off a single note.</summary>
    internal static IReadOnlyList<string> ArticulationMarks { get; } =
        ["staccato", "staccatissimo", "tenuto", "accent", "strong-accent"];

    internal static IReadOnlyList<string> OrnamentMarks { get; } =
        ["trill-mark", "turn", "inverted-turn", "mordent", "inverted-mordent", "shake"];
}
