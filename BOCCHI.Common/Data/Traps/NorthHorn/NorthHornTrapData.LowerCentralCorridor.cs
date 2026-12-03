using System.Numerics;
using BOCCHI.Common.Data;
using BOCCHI.Common.Data.Traps;

namespace BOCCHI.Common.Data.Traps.NorthHorn;

public static partial class NorthHornTrapData
{
    private static List<TrapGroup> LowerCentralCorridor { get; } =
    [
        // Central pair (one big, one small)
        new([
            new TrapDatum(new Vector3(596.5f, -684f, 776f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(603.5f, -684f, 776f), OccultObjectType.BigTrap),
        ]),

        // West and east side connectors
        new([
            new TrapDatum(new Vector3(561f, -680f, 825.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(561f, -680f, 832.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(639f, -680f, 825.5f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(639f, -680f, 832.5f), OccultObjectType.Trap),
        ]),
    ];
}
