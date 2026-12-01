using BOCCHI.Common.Data.Zones;
using System.Numerics;

namespace BOCCHI.Treasure.Services;

public static class PotChestPadCatalog
{
    public const float MergeRadius = 3f;

    public const float MergeRadiusSq = MergeRadius * MergeRadius;

    public static List<PotChestData> Merge(
        IReadOnlyList<PotChestData> baked,
        IReadOnlyList<AcceptedPotChestLocation> remote)
    {
        if (remote.Count == 0)
        {
            return baked.ToList();
        }

        if (baked.Count == 0)
        {
            return remote
                .Where(r => !TreasurePathing.IsUnloadAltitude(r.Position))
                .Select(r => new PotChestData(r.Position, 99))
                .ToList();
        }

        List<PotChestData> merged = CrowdsourcedPadCorrection.CorrectBaked(
            baked,
            remote.Select(r => r.Position).ToList(),
            MergeRadiusSq,
            b => b.Position,
            (b, position) => b with { Position = position });
        foreach (AcceptedPotChestLocation location in remote)
        {
            if (TreasurePathing.IsUnloadAltitude(location.Position)
                || merged.Any(b => Vector3.DistanceSquared(b.Position, location.Position) <= MergeRadiusSq))
            {
                continue;
            }

            merged.Add(new PotChestData(location.Position, 99));
        }

        return merged;
    }

}

public readonly record struct AcceptedPotChestLocation(
    int CandidateId,
    ushort TerritoryId,
    int PotFateId,
    bool IsReroll,
    Vector3 Position);
