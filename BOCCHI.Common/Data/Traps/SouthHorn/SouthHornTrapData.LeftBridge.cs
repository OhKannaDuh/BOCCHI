using System.Numerics;

namespace BOCCHI.Common.Data.Traps.SouthHorn;

public static partial class SouthHornTrapData
{
    private static List<TrapGroup> LeftBridge { get; } =
    [
        // Set 1
        new([
            new TrapDatum(new Vector3(-566f, -852f, 292f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(-566f, -852f, 299f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(-566f, -852f, 306f), OccultObjectType.Trap),
        ]),

        // Set 2
        new([
            new TrapDatum(new Vector3(-538f, -852.00006f, 292f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(-538f, -852f, 299f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(-538f, -852f, 306f), OccultObjectType.Trap),
        ]),

        // Set 3
        new([
            new TrapDatum(new Vector3(-503f, -852f, 292f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(-503f, -852f, 299f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(-503f, -852f, 306f), OccultObjectType.Trap),
        ]),

        // Set 4
        new([
            new TrapDatum(new Vector3(-469.9653f, -852f, 292f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(-469.9653f, -852f, 306f), OccultObjectType.Trap),
            new TrapDatum(new Vector3(-469.9653f, -852f, 306f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(-469.9653f, -852f, 292f), OccultObjectType.BigTrap),
        ]),

        // Set 5
        new([
            new TrapDatum(new Vector3(-434f, -852f, 292f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(-434f, -852f, 299f), OccultObjectType.BigTrap),
            new TrapDatum(new Vector3(-434f, -852f, 306f), OccultObjectType.BigTrap),
        ]),
    ];
}


