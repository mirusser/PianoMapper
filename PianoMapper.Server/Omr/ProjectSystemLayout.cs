namespace PianoMapper.Server.Omr;

/// <summary>Staff coverage and measure identities in a single recognized system, even when its parts were split.</summary>
internal sealed record ProjectSystemLayout(
    IReadOnlyList<string> PartIds, IReadOnlyList<string> MeasureNumbers, int StaffCount, bool HasAlignedParts);
