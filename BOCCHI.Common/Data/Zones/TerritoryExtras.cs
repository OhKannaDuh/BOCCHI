using System.Numerics;

namespace BOCCHI.Common.Data.Zones;

public readonly record struct BuffZone(Vector3 Center, float RadiusMin, float RadiusMax)
{
    public bool IsWithinCastRadius2D(Vector3 position) => Distance2D(position) <= RadiusMax;

    private float Distance2D(Vector3 position)
    {
        float dx = position.X - Center.X;
        float dz = position.Z - Center.Z;
        return MathF.Sqrt((dx * dx) + (dz * dz));
    }
}

public sealed class TreasureRoutePolicy
{
    public IReadOnlyList<uint> UnsafeWeatherIds { get; init; } = [];

    public int AshkinStartEorzeaMinute { get; init; } = -1;

    public int AshkinEndEorzeaMinute { get; init; } = -1;

    public bool HasAshkinWindow => AshkinStartEorzeaMinute >= 0 && AshkinEndEorzeaMinute >= 0;

    public bool IsUnsafeWeather(uint weatherId) => UnsafeWeatherIds.Contains(weatherId);

    public bool IsAshkinPeriod(int eorzeaMinuteOfDay)
    {
        if (!HasAshkinWindow)
        {
            return false;
        }

        if (AshkinStartEorzeaMinute <= AshkinEndEorzeaMinute)
        {
            return eorzeaMinuteOfDay >= AshkinStartEorzeaMinute && eorzeaMinuteOfDay < AshkinEndEorzeaMinute;
        }

        return eorzeaMinuteOfDay >= AshkinStartEorzeaMinute || eorzeaMinuteOfDay < AshkinEndEorzeaMinute;
    }

    public static int GetEorzeaMinuteOfDay(DateTimeOffset utc)
    {
        long eorzeaSeconds = utc.ToUnixTimeSeconds() * 3600L / 175L;
        return (int)((eorzeaSeconds % 86400L) / 60L);
    }
}
