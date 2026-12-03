using System.Numerics;
using BOCCHI.Common.Data;
using BOCCHI.Common.Data.Traps;

namespace BOCCHI.Common.Data.Traps.NorthHorn;

public static partial class NorthHornTrapData
{
    private static List<TrapGroup> LowerWestCorridor { get; } =
    [
        // North bridge
        new([
            new TrapDatum(new Vector3(429.5f, -690f, 660f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(436.5f, -690f, 660f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(429.5f, -690f, 672f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(436.5f, -690f, 672f), OccultObjectType.Trap),
        ]),

        // Upper nook
        new([
            new TrapDatum(new Vector3(463.5f, -680f, 732f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(469.5f, -680f, 728.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(469.5f, -680f, 735.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(476.5f, -680f, 728.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(476.5f, -680f, 735.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(482.5f, -680f, 732f), OccultObjectType.Trap),
        ]),

        // Lower nook big traps
        new([
            new TrapDatum(new Vector3(463.5f, -680f, 784f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(469.5f, -680f, 780.5f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(469.5f, -680f, 787.5f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(476.5f, -680f, 780.5f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(476.5f, -680f, 787.5f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(482.5f, -680f, 784f), OccultObjectType.BigTrap),
        ]),

        // Center big traps
        new([
            new TrapDatum(new Vector3(386f, -700f, 772f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(393f, -700f, 772f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(400f, -700f, 772f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(386f, -700f, 782f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(393f, -700f, 782f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(400f, -700f, 782f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(386f, -700f, 792f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(393f, -700f, 792f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(400f, -700f, 792f), OccultObjectType.BigTrap),
        ]),

        // West upper
        new([
            new TrapDatum(new Vector3(365f, -698f, 758.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(375f, -698f, 758.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(365f, -698f, 765.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(375f, -698f, 765.5f), OccultObjectType.Trap),
        ]),

        // West lower
        new([
            new TrapDatum(new Vector3(365f, -698f, 798.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(375f, -698f, 798.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(365f, -698f, 805.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(375f, -698f, 805.5f), OccultObjectType.Trap),
        ]),

        // South bridge
        new([
            new TrapDatum(new Vector3(514.5f, -680f, 849f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(521.5f, -680f, 849f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(514.5f, -680f, 861f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(521.5f, -680f, 861f), OccultObjectType.Trap),
        ]),
    ];
}
