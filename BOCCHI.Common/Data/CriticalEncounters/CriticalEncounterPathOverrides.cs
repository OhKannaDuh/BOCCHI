using System.Numerics;
using BOCCHI.Common.Data.Zones;

namespace BOCCHI.Common.Data.CriticalEncounters;

public static class CriticalEncounterPathOverrides
{
    private const float VerticalDisconnectThreshold = 25f;

    private static readonly Dictionary<(ZoneId Zone, int CeId), Vector3[]> ApproachVias = new()
    {
        // Eternal Watch — Eldergrowth-side approach before the platform stand.
        [(ZoneId.SouthHorn, 46)] =
        [
            new(606.4641f, 108.07402f, 184.8517f),
        ],
    };

    public static bool TryGetApproachVias(
        ZoneId zone,
        int ceId,
        Vector3 player,
        Vector3 ceStaging,
        out IReadOnlyList<Vector3> vias)
    {
        if (MathF.Abs(player.Y - ceStaging.Y) <= VerticalDisconnectThreshold
            || !ApproachVias.TryGetValue((zone, ceId), out Vector3[]? points))
        {
            vias = [];
            return false;
        }

        vias = points;
        return true;
    }
}
