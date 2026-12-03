using System.Numerics;
using BOCCHI.Common.Data;
using BOCCHI.Common.Data.Traps;

namespace BOCCHI.Common.Data.Traps.NorthHorn;

public static partial class NorthHornTrapData
{
    private static List<TrapGroup> MiddleCorridor { get; } =
    [
        // West small traps
        new([
            new TrapDatum(new Vector3(491.5f, -700f, 120.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(498.5f, -700f, 120.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(491.5f, -700f, 127.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(498.5f, -700f, 127.5f), OccultObjectType.Trap),
        ]),

        // North small traps
        new([
            new TrapDatum(new Vector3(530.5f, -700f, 81.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(537.5f, -700f, 81.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(530.5f, -700f, 88.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(537.5f, -700f, 88.5f), OccultObjectType.Trap),
        ]),

        // West big traps
        new([
            new TrapDatum(new Vector3(528.343f, -700f, 118.343f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(539.657f, -700f, 118.343f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(534f, -700f, 124f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(528.343f, -700f, 129.657f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(539.657f, -700f, 129.657f), OccultObjectType.BigTrap),
        ]),

        // South small traps
        new([
            new TrapDatum(new Vector3(530.5f, -700f, 159.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(537.5f, -700f, 159.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(530.5f, -700f, 166.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(537.5f, -700f, 166.5f), OccultObjectType.Trap),
        ]),

        // East small traps
        new([
            new TrapDatum(new Vector3(560f, -700f, 120.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(568f, -700f, 120.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(560f, -700f, 127.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(568f, -700f, 127.5f), OccultObjectType.Trap),
        ]),

        // Center circular platform
        new([
            new TrapDatum(new Vector3(582f, -700f, 124f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(585f, -700f, 117f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(585f, -700f, 131f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(589f, -699.95f, 124f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(592f, -699.95f, 116f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(592f, -699.95f, 132f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(593f, -700f, 109f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(593f, -700f, 139f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(600f, -699.956f, 107f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(600f, -699.95f, 113f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(600f, -699.95f, 135f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(600f, -699.956f, 141f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(607f, -700f, 109f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(607f, -700f, 139f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(608f, -699.95f, 116f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(608f, -699.95f, 132f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(611f, -699.95f, 124f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(615f, -700f, 117f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(615f, -700f, 131f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(618f, -700f, 124f), OccultObjectType.Trap),
        ]),

        // East big traps
        new([
            new TrapDatum(new Vector3(634.5f, -700f, 117f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(642.5f, -700f, 117f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(634.5f, -700f, 124f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(642.5f, -700f, 124f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(634.5f, -700f, 131f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(642.5f, -700f, 131f), OccultObjectType.BigTrap),
        ]),

        // Far east big traps
        new([
            new TrapDatum(new Vector3(669.5f, -700f, 117f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(677.5f, -700f, 117f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(669.5f, -700f, 124f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(677.5f, -700f, 124f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(669.5f, -700f, 131f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(677.5f, -700f, 131f), OccultObjectType.BigTrap),
        ]),
    ];
}
