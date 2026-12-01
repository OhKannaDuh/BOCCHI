using BOCCHI.Common.Services.Paths;
using System.Numerics;

namespace BOCCHI.Treasure.Hunt;

public static class HuntDistances
{
    public const float SpotArrivalRadius = 25f;

    public static float ArrivalRadius(uint? baseId) =>
        baseId != null ? ChainRecipes.OpenTreasureCofferChain.PreferredOpenDistance : SpotArrivalRadius;

    public const float MatchRadius = 120f;

    public const float MatchRadiusSq = MatchRadius * MatchRadius;

    public const float LayoutProximityRadius = 25f;

    public const float LayoutProximityRadiusSq = LayoutProximityRadius * LayoutProximityRadius;

    public const float SamePadRecheckRadiusSq = 20f * 20f;

    public const float EmptyPadSkipRadius = 100f;

    public const float EmptyPadEarlySkipRadius = 60f;

    public const float SameFloorVerticalTolerance = MappingTheRealmTrip.SameFloorHeight;

    public static bool IsSameFloor(Vector3 a, Vector3 b) =>
        MathF.Abs(a.Y - b.Y) <= SameFloorVerticalTolerance;

    public const float EmptyPadRegionTrustRadiusSq = LayoutProximityRadius * LayoutProximityRadius;

    public static readonly TimeSpan EmptyPadConfirmDelay = TimeSpan.FromMilliseconds(600);

    public const float UseRadius = 2.0f;

    public const float BunnyInteractRadius = UseRadius;

    public const float DismountRadius = 15f;

    public const float NearbyLiveDivertRange = MatchRadius;

    public const float NearbyLiveDivertMinCurrentDistance = 25f;

    public const float NearbyLiveDivertClearAdvantage = 5f;

    public const float LocalClusterRadius = 90f;
}
