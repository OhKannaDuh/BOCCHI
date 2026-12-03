using BOCCHI.Common.Data.Traps;

namespace BOCCHI.Common.Data.Traps.NorthHorn;

public static partial class NorthHornTrapData
{
    private static IReadOnlyList<TrapGroup>? groups;

    public static IReadOnlyList<TrapGroup> Groups =>
        groups ??=
        [
            ..LowerCorridorEntrance,
            ..LowerWestCorridor,
            ..LowerEastCorridor,
            ..LowerCentralCorridor,
            ..MiddleCorridor,
            ..PinnacleOfKnowledge,
        ];
}
