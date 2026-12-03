using System.Numerics;
using BOCCHI.Common.Data;
using BOCCHI.Common.Data.Traps;

namespace BOCCHI.Common.Data.Traps.NorthHorn;

public static partial class NorthHornTrapData
{
    private static List<TrapGroup> LowerEastCorridor { get; } =
    [
        // North bridge
        new([
            new TrapDatum(new Vector3(763.5f, -690f, 660f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(770.5f, -690f, 660f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(763.5f, -690f, 672f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(770.5f, -690f, 672f), OccultObjectType.Trap),
        ]),

        // Upper nook
        new([
            new TrapDatum(new Vector3(717.5f, -680f, 732f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(723.5f, -680f, 728.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(723.5f, -680f, 735.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(730.5f, -680f, 728.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(730.5f, -680f, 735.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(736.5f, -680f, 732f), OccultObjectType.Trap),
        ]),

        // Lower nook big traps
        new([
            new TrapDatum(new Vector3(717.5f, -680f, 784f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(723.5f, -680f, 780.5f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(723.5f, -680f, 787.5f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(730.5f, -680f, 780.5f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(730.5f, -680f, 787.5f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(736.5f, -680f, 784f), OccultObjectType.BigTrap),
        ]),

        // Center big traps
        new([
            new TrapDatum(new Vector3(800f, -700f, 772f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(807f, -700f, 772f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(814f, -700f, 772f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(800f, -700f, 782f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(807f, -700f, 782f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(814f, -700f, 782f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(800f, -700f, 792f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(807f, -700f, 792f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(814f, -700f, 792f), OccultObjectType.BigTrap),
        ]),

        // East upper
        new([
            new TrapDatum(new Vector3(825f, -698f, 758.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(835f, -698f, 758.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(825f, -698f, 765.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(835f, -698f, 765.5f), OccultObjectType.Trap),
        ]),

        // East lower
        new([
            new TrapDatum(new Vector3(825f, -698f, 798.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(835f, -698f, 798.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(825f, -698f, 805.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(835f, -698f, 805.5f), OccultObjectType.Trap),
        ]),

        // South bridge
        new([
            new TrapDatum(new Vector3(678.5f, -680f, 849f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(685.5f, -680f, 849f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(678.5f, -680f, 861f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(685.5f, -680f, 861f), OccultObjectType.Trap),
        ]),
    ];
}
