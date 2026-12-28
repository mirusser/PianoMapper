namespace PianoMapper.Web.Rendering;

/// <summary>One engraved head and the input press whose tie may continue in an adjacent measure.</summary>
internal readonly record struct LiveGrandStaffTieHead(
    int InputIndex,
    GrandStaffTieNotehead Head,
    bool HasIncomingTie,
    bool HasOutgoingTie);
