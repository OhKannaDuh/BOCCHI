using System.Numerics;

namespace BOCCHI.Common.Data.Zones;

public enum ActivityAreaShape
{
    Circle = 0,

    Square = 1,
}

public record ActivityData(
    int Id,
    Vector3 Position,
    ActivityAreaShape AreaShape = ActivityAreaShape.Circle,
    float? StandRadius = null,
    float? CombatRadius = null);

public record CarrotData(int Id, Vector3 Position, int Level);

public record TreasureData(int Id, int Level, Vector3 Position);

public record PotChestData(Vector3 Position, int Level);
