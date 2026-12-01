using BOCCHI.Common.Data.Zones;
using System.Numerics;

namespace BOCCHI.Treasure.Services;

public static class CarrotPadCatalog
{
    public const float MergeRadius = 3f;

    public const float MergeRadiusSq = MergeRadius * MergeRadius;

    public const int RemoteIdOffset = 1000;

    public static List<CarrotData> Merge(
        IReadOnlyList<CarrotData> baked,
        IReadOnlyList<AcceptedCarrotLocation> remote)
    {
        if (baked.Count == 0)
        {
            return [];
        }

        if (remote.Count == 0)
        {
            return baked.ToList();
        }

        List<CarrotData> merged = CrowdsourcedPadCorrection.CorrectBaked(
            baked,
            remote.Select(r => r.Position).ToList(),
            MergeRadiusSq,
            b => b.Position,
            (b, position) => b with { Position = position });
        HashSet<int> usedIds = merged.Select(b => b.Id).ToHashSet();

        foreach (AcceptedCarrotLocation location in remote)
        {
            if (TreasurePathing.IsUnloadAltitude(location.Position)
                || merged.Any(b => Vector3.DistanceSquared(b.Position, location.Position) <= MergeRadiusSq))
            {
                continue;
            }

            int id = RemoteIdOffset + location.CandidateId;
            if (!usedIds.Add(id))
            {
                continue;
            }

            merged.Add(new CarrotData(id, location.Position, 0));
        }

        return merged;
    }

}

public readonly record struct AcceptedCarrotLocation(int CandidateId, ushort TerritoryId, Vector3 Position);
