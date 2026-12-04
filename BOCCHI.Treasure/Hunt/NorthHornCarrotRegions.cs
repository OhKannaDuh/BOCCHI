using System.Numerics;
using BOCCHI.Common.Data.Zones;

namespace BOCCHI.Treasure.Hunt;

internal enum NorthHornCarrotRegion
{
    Middle = 0,
    West = 1,
    Northwest = 2,
    Northeast = 3,
}

internal static class NorthHornCarrotRegions
{
    // Compare regions through TourIndex, never raw enum values, or reordering this breaks the tour.
    public static readonly NorthHornCarrotRegion[] TourOrder =
    [
        NorthHornCarrotRegion.Middle,
        NorthHornCarrotRegion.West,
        NorthHornCarrotRegion.Northwest,
        NorthHornCarrotRegion.Northeast,
    ];

    public static bool AppliesTo(ZoneId zone) => zone == ZoneId.NorthHorn;

    public static int TourIndex(NorthHornCarrotRegion region)
    {
        int index = Array.IndexOf(TourOrder, region);
        return index < 0 ? int.MaxValue : index;
    }

    public static NorthHornCarrotRegion Classify(Vector3 position)
    {
        float x = position.X;
        float z = position.Z;

        // Must come first, or the far-west check below takes the northern spots.
        if (z < -300f)
        {
            return x < -200f
                ? NorthHornCarrotRegion.Northwest
                : NorthHornCarrotRegion.Northeast;
        }

        // Keep separate from Northwest; merged, the hunt wandered 1800 yalms.
        if (x < -400f)
        {
            return NorthHornCarrotRegion.West;
        }

        if (x > 500f && z < -200f)
        {
            return NorthHornCarrotRegion.Northeast;
        }

        return NorthHornCarrotRegion.Middle;
    }
}
