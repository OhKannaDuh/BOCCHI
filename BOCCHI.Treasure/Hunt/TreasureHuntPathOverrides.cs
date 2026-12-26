using BOCCHI.Common.Data.Zones;

namespace BOCCHI.Treasure.Hunt;

public static class TreasureHuntPathOverrides
{
    // Also remove a pad added here from treasure_route.json, or the route still walks to it.
    private static readonly HashSet<(ZoneId Zone, uint NodeId)> UnreachableNodes =
    [
        // Unhallowed Hamlet basement: the stairs often fail and it is deadly.
        (ZoneId.NorthHorn, 2072u),
        // Wanderer's Haven ledge: can't be climbed.
        (ZoneId.SouthHorn, 1842u),
    ];

    public static bool IsUnreachable(ZoneId zone, uint nodeId) => UnreachableNodes.Contains((zone, nodeId));
}
