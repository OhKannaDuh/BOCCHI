using BOCCHI.Common.Data.Paths;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services;
using Ocelot.Extensions;
using System.Numerics;

namespace BOCCHI.Common.Data.Aethernet;

public static class AethernetNavigation
{
    public const float PathfindArrivalRadius = 0.5f;

    public const float PathfindArrivalSlack = 0.35f;

    public const float EdgeClearance = AethernetData.LifestreamEdgeClearance;

    public static Vector3 GetInteractPosition(this AethernetData data) => data.Destination != Vector3.Zero ? data.Destination : data.Position;

    public static float GetBodyRadius(this AethernetData data) => MathF.Max(2f, data.DeadRadius);

    public static float GetIdleOuterRadius(this AethernetData data) => data.GetBodyRadius() + EdgeClearance;

    public static float GetLifestreamApproachRadius(this AethernetData data) => data.GetBodyRadius();

    public static Vector3 GetCampStandOffPosition(this AethernetData data, Vector3? from = null)
        => GetRingPosition(data.Position, data.GetInteractPosition(), data.GetLifestreamApproachRadius(), from);

    private static Vector3 GetRingPosition(Vector3 crystal, Vector3 interactOrHint, float radius, Vector3? from = null)
    {
        Vector3 dir = FlatOffset(from ?? interactOrHint, crystal);
        if (dir.LengthSquared() < 0.25f)
        {
            dir = FlatOffset(interactOrHint, crystal);
        }

        if (dir.LengthSquared() < 0.25f)
        {
            dir = new Vector3(1f, 0f, 0f);
        }

        // Stay on your side of the ring, at the pad's height; a point inside the crystal snapped to the far pad.
        Vector3 onRing = crystal + Vector3.Normalize(dir) * MathF.Max(radius, 0.5f);
        float standY = interactOrHint != Vector3.Zero ? interactOrHint.Y : crystal.Y;
        return new Vector3(onRing.X, standY, onRing.Z);
    }

    private static Vector3 FlatOffset(Vector3 point, Vector3 origin)
    {
        Vector3 d = point - origin;
        d.Y = 0f;
        return d;
    }

    public static IEnumerable<AethernetData> EnumerateAetherytes(this IZone zone) => zone.GetAetherytes();

    public static bool IsUsableAethernetDestination(this IZone zone, uint placeNameId)
    {
        if (placeNameId == 0)
        {
            return false;
        }

        if (placeNameId == zone.GetMainAetheryte().Id)
        {
            return true;
        }

        return OccultCrescentHelper.IsAethernetUnlocked(placeNameId);
    }

    public static bool IsWithinIdleWait(this IZone zone, Vector3 position)
    {
        return zone.EnumerateAetherytes()
            .Any(aetheryte => position.Distance2D(aetheryte.Position) <= aetheryte.GetIdleOuterRadius());
    }

    public static IEnumerable<Vector3> GetIdleWaitCandidates(this IZone zone, Vector3 from)
    {
        AethernetData? nearest = NearestAetheryte(zone, from);
        if (nearest == null)
        {
            yield break;
        }

        float inner = nearest.GetBodyRadius() + 0.25f;
        float outer = nearest.GetIdleOuterRadius() - PathfindArrivalRadius;
        if (outer <= inner)
        {
            outer = inner + MathF.Max(0.5f, EdgeClearance - PathfindArrivalRadius);
        }

        Vector3 crystal = nearest.Position;
        Vector3 approach = FlatOffset(from, crystal);
        if (approach.LengthSquared() < 0.25f)
        {
            approach = new Vector3(1f, 0f, 0f);
        }

        float baseAngle = MathF.Atan2(approach.Z, approach.X)
                          + ((Random.Shared.NextSingle() * 2f - 1f) * (MathF.PI / 4f));
        const int steps = 5;
        for (int i = 0; i < steps; i++)
        {
            float bandT = ((i % 3) + 1) / 4f;
            float bandJitter = (Random.Shared.NextSingle() * 2f - 1f) * 0.08f;
            float radius = inner + ((outer - inner) * Math.Clamp(bandT + bandJitter, 0.05f, 1f));
            float angle = baseAngle
                          + ((i - (steps / 2)) * (MathF.PI / 6f))
                          + ((Random.Shared.NextSingle() * 2f - 1f) * (MathF.PI / 18f));
            // No height in this offset: adding the crystal's height twice (259 to 519) broke vnavmesh.
            yield return crystal + new Vector3(
                MathF.Cos(angle) * radius,
                0f,
                MathF.Sin(angle) * radius);
        }
    }

    private static AethernetData? NearestAetheryte(IZone zone, Vector3 from) =>
        zone.EnumerateAetherytes()
            .OrderBy(aetheryte => from.Distance2D(aetheryte.Position))
            .FirstOrDefault();
}
