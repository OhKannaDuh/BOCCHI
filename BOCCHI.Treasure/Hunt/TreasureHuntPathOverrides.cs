using BOCCHI.Common.Data.Zones;
using System.Numerics;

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

    private static readonly Dictionary<(ZoneId Zone, uint NodeId), Vector3[]> ApproachByNode = new()
    {
        // Suspended Masonry_9, map ~5.4, 34.1: the plain path cuts through the wind; via map 3.4, 34.2.
        [(ZoneId.NorthHorn, 2061)] =
        [
            new(-904f, 157.8f, 636f),
        ],
        // Suspended Masonry lower pad, map ~8.6, 35.8: only the near-island via is on the mesh.
        [(ZoneId.NorthHorn, 2058)] =
        [
            new(-640f, 160.1f, 780f),
        ],
    };

    private static readonly Dictionary<(ZoneId Zone, uint NodeId), Vector3[]> DepartureByNode = new()
    {
        // Map 3.1, 34.3 safe exit.
        [(ZoneId.NorthHorn, 2061)] =
        [
            new(-919f, 157.8f, 641f),
        ],
        [(ZoneId.NorthHorn, 2058)] =
        [
            new(-640f, 160.1f, 780f),
        ],
    };

    public static bool TryGetApproach(ZoneId zone, uint nodeId, out IReadOnlyList<Vector3> vias)
    {
        if (ApproachByNode.TryGetValue((zone, nodeId), out Vector3[]? points))
        {
            vias = points;
            return true;
        }

        vias = Array.Empty<Vector3>();
        return false;
    }

    public static bool TryGetDeparture(ZoneId zone, uint nodeId, out IReadOnlyList<Vector3> vias)
    {
        if (DepartureByNode.TryGetValue((zone, nodeId), out Vector3[]? points))
        {
            vias = points;
            return true;
        }

        vias = Array.Empty<Vector3>();
        return false;
    }
}
