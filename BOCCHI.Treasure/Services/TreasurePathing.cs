using Ocelot.Extensions;
using Ocelot.Ipc.MappingTheRealm;
using System.Numerics;

namespace BOCCHI.Treasure.Services;

public static class TreasurePathing
{
    public const float UnloadAltitudeMax = -250f;

    private const float SnapExtentXZ = 8f;

    private const float SnapExtentY = 30f;

    private const float MaxSnapDeltaY = 25f;

    public static bool IsUnloadAltitude(float y) => y < UnloadAltitudeMax;

    public static bool IsUnloadAltitude(Vector3 position) => IsUnloadAltitude(position.Y);

    public static Vector3 PathablePosition(Vector3 position, float playerY)
    {
        if (IsUnloadAltitude(position.Y) || MathF.Abs(position.Y + 500f) < 0.5f)
        {
            return position with { Y = playerY };
        }

        return position;
    }

    public static bool TrySnapToNavmesh(
        Vector3 position,
        float playerY,
        IMappingTheRealmIpc mtr,
        out Vector3 pathable)
    {
        pathable = PathablePosition(position, playerY);
        if (!mtr.IsMeshReady())
        {
            return true;
        }

        if (TrySnap(mtr, pathable, out Vector3 snapped) && IsNearSeed(pathable, snapped))
        {
            pathable = snapped;
            return true;
        }

        // Same floor only: under an island this snapped the spot 50 y down and looped.
        if (MathF.Abs(pathable.Y - playerY) <= MaxSnapDeltaY)
        {
            Vector3 atPlayerAltitude = pathable with { Y = playerY };
            if (TrySnap(mtr, atPlayerAltitude, out snapped) && IsNearSeed(atPlayerAltitude, snapped))
            {
                pathable = snapped;
                return true;
            }
        }

        return false;
    }

    public static bool TryResolvePathable(
        Vector3 destination,
        float playerY,
        IMappingTheRealmIpc mtr,
        bool skipIfOffMesh,
        out Vector3 pathable)
    {
        if (TrySnapToNavmesh(destination, playerY, mtr, out pathable))
        {
            return true;
        }

        if (skipIfOffMesh)
        {
            return false;
        }

        pathable = PathablePosition(destination, playerY);
        return true;
    }

    private static bool IsNearSeed(Vector3 seed, Vector3 snapped) =>
        seed.Distance2D(snapped) <= SnapExtentXZ * 1.5f
        && MathF.Abs(seed.Y - snapped.Y) <= MaxSnapDeltaY;

    private static bool TrySnap(IMappingTheRealmIpc mtr, Vector3 seed, out Vector3 snapped)
    {
        Vector3? nearest = mtr.GetNearestPointOnMesh(seed, SnapExtentXZ, SnapExtentY);
        snapped = nearest ?? seed;
        return nearest != null;
    }
}
