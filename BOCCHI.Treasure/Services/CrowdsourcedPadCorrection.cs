using System.Numerics;

namespace BOCCHI.Treasure.Services;

public static class CrowdsourcedPadCorrection
{
    public const float MaxCorrection = 50f;

    public const float MaxCorrectionSq = MaxCorrection * MaxCorrection;

    // A shared spot replaces the built-in one only when that built-in spot is the closest to it, so two nearby spots never collapse into one.
    public static List<T> CorrectBaked<T>(
        IReadOnlyList<T> baked,
        IReadOnlyList<Vector3> remote,
        float mergeRadiusSq,
        Func<T, Vector3> position,
        Func<T, Vector3, T> moved)
    {
        List<T> result = new(baked.Count);
        for (int bi = 0; bi < baked.Count; bi++)
        {
            T bake = baked[bi];
            Vector3 bakePos = position(bake);
            int bestRemote = -1;
            float bestSq = float.MaxValue;
            for (int ri = 0; ri < remote.Count; ri++)
            {
                if (TreasurePathing.IsUnloadAltitude(remote[ri]))
                {
                    continue;
                }

                float distSq = Vector3.DistanceSquared(bakePos, remote[ri]);
                if (distSq < bestSq)
                {
                    bestSq = distSq;
                    bestRemote = ri;
                }
            }

            if (bestRemote < 0 || bestSq <= mergeRadiusSq || bestSq > MaxCorrectionSq)
            {
                result.Add(bake);
                continue;
            }

            Vector3 chosen = remote[bestRemote];
            float nearestBakeSq = float.MaxValue;
            int nearestBake = -1;
            for (int bj = 0; bj < baked.Count; bj++)
            {
                float distSq = Vector3.DistanceSquared(position(baked[bj]), chosen);
                if (distSq < nearestBakeSq)
                {
                    nearestBakeSq = distSq;
                    nearestBake = bj;
                }
            }

            result.Add(nearestBake == bi ? moved(bake, chosen) : bake);
        }

        return result;
    }

    public static Vector3 CorrectCofferPosition(
        uint dataId,
        Vector3 current,
        IReadOnlyList<CrowdsourcedCofferCandidate> crowd)
    {
        Vector3? best = null;
        float bestDistSq = float.MaxValue;
        foreach (CrowdsourcedCofferCandidate candidate in crowd)
        {
            if (candidate.DataId != dataId || TreasurePathing.IsUnloadAltitude(candidate.Position))
            {
                continue;
            }

            float distSq = Vector3.DistanceSquared(candidate.Position, current);
            if (distSq >= bestDistSq)
            {
                continue;
            }

            bestDistSq = distSq;
            best = candidate.Position;
        }

        if (best is { } corrected
            && bestDistSq > CofferLocationSyncService.MatchRadiusSq
            && bestDistSq <= MaxCorrectionSq)
        {
            return corrected;
        }

        return current;
    }

    public static bool IsCofferCorrection(Vector3 before, Vector3 after) =>
        Vector3.DistanceSquared(before, after) > CofferLocationSyncService.MatchRadiusSq;
}
