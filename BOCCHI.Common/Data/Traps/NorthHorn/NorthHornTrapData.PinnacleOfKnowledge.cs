using System.Numerics;
using BOCCHI.Common.Data;
using BOCCHI.Common.Data.Traps;

namespace BOCCHI.Common.Data.Traps.NorthHorn;

public static partial class NorthHornTrapData
{
    private static List<TrapGroup> PinnacleOfKnowledge { get; } =
    [
        // North platform
        new([
            new TrapDatum(new Vector3(-9f, -707.95f, -430f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(-4f, -707.95f, -430f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(4f, -707.95f, -430f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(10f, -708f, -430f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(0f, -707.95f, -439f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(0f, -707.95f, -433f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(0f, -707.95f, -427f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(0f, -707.95f, -421f), OccultObjectType.Trap),
        ]),

        // Southeast platform
        new([
            new TrapDatum(new Vector3(27f, -715.95f, -394f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(32f, -715.95f, -394f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(40f, -715.95f, -394f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(46f, -716f, -394f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(36f, -715.95f, -403f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(36f, -715.95f, -397f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(36f, -715.95f, -391f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(36f, -715.95f, -385f), OccultObjectType.Trap),
        ]),
    ];
}
