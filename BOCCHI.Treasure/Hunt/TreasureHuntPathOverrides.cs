using BOCCHI.Common.Data.Zones;

namespace BOCCHI.Treasure.Hunt;

public static class TreasureHuntPathOverrides
{
    // Also remove a pad added here from treasure_route.json, or the route still walks to it.
    private static readonly HashSet<(ZoneId Zone, uint NodeId)> UnreachableNodes =
    [
        // Unhallowed Hamlet basement — vnav cannot finish the stair run reliably; high death risk.
        (ZoneId.NorthHorn, 2072u),
        // Wanderer's Haven ledge — the stuck-jump can't climb it; re-enable once an approach point is measured.
        (ZoneId.SouthHorn, 1842u),
    ];

    private static readonly HashSet<(ZoneId Zone, uint NodeId)> DensePackApproachNodes =
    [
        (ZoneId.NorthHorn, 2010u),
        (ZoneId.NorthHorn, 2054u),
        (ZoneId.NorthHorn, 2055u),
        (ZoneId.NorthHorn, 2057u),
    ];

    public const float DensePackHideEnterYalms = 25f;

    public static bool IsUnreachable(ZoneId zone, uint nodeId) => UnreachableNodes.Contains((zone, nodeId));

    public static bool IsDensePackApproach(ZoneId zone, uint nodeId) =>
        DensePackApproachNodes.Contains((zone, nodeId));
}
