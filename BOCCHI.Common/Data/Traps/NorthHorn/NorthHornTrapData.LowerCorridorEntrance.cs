using System.Numerics;
using BOCCHI.Common.Data;
using BOCCHI.Common.Data.Traps;

namespace BOCCHI.Common.Data.Traps.NorthHorn;

public static partial class NorthHornTrapData
{
    private static List<TrapGroup> LowerCorridorEntrance { get; } =
    [
        // Horizontal hallways
        new([
            new TrapDatum(new Vector3(554.5f, -700f, 922.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(561.5f, -700f, 922.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(568.5f, -700f, 922.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(554.5f, -700f, 929.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(561.5f, -700f, 929.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(568.5f, -700f, 929.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(631.5f, -700f, 922.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(638.5f, -700f, 922.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(645.5f, -700f, 922.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(631.5f, -700f, 929.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(638.5f, -700f, 929.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(645.5f, -700f, 929.5f), OccultObjectType.Trap),
        ]),

        // South hallway
        new([
            new TrapDatum(new Vector3(596.5f, -700f, 943f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(603.5f, -700f, 943f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(596.5f, -700f, 950f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(603.5f, -700f, 950f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(596.5f, -700f, 957f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(603.5f, -700f, 957f), OccultObjectType.Trap),
        ]),
    ];
}
