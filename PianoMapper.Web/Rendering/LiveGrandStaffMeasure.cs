using PianoMapper.Music;

namespace PianoMapper.Web.Rendering;

/// <summary>Notation engraved independently for one live measure, before the common vertical fit.</summary>
internal sealed record LiveGrandStaffMeasure(GrandStaffScene Scene, IReadOnlyList<LiveGrandStaffTieHead> TieHeads)
{
    internal IReadOnlyList<LiveGrandStaffTieHead> TiedHeads { get; } =
        [.. TieHeads.Where(head => head.HasIncomingTie || head.HasOutgoingTie)];

    private readonly Dictionary<(Staff Staff, double Onset), GrandStaffTieNotehead[]> nearbyHeads = [];

    /// <summary>Only heads at a tie endpoint's own onset can affect its curve or stem clearance.</summary>
    internal GrandStaffTieNotehead[] GetNearbyHeads(GrandStaffTieNotehead endpoint)
    {
        var key = (endpoint.Staff, endpoint.OnsetX);
        if (!nearbyHeads.TryGetValue(key, out GrandStaffTieNotehead[]? heads))
        {
            heads = TieHeads.Select(head => head.Head).Where(head => IsNearby(endpoint, head)).ToArray();
            nearbyHeads.Add(key, heads);
        }
        return heads;
    }

    internal GrandStaffTieNotehead[] GetNearbyHeads(GrandStaffTieNotehead first, GrandStaffTieNotehead second) =>
        TieHeads.Select(head => head.Head).Where(head => IsNearby(first, head) || IsNearby(second, head)).ToArray();

    private static bool IsNearby(GrandStaffTieNotehead endpoint, GrandStaffTieNotehead head) =>
        head.Staff == endpoint.Staff && Math.Abs(head.OnsetX - endpoint.OnsetX) <= GrandStaffTiePlacement.OnsetTolerance;
}
