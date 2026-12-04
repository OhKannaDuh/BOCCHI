using BOCCHI.Common.Data.CriticalEncounters;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services;
using BOCCHI.Common.Services.Data;
using BOCCHI.CriticalEncounters.Data;
using Dalamud.Plugin.Services;
using ECommons;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;
using Ocelot.Lifecycle;
using Ocelot.Services.Data;
using Ocelot.Services.Logger;

namespace BOCCHI.CriticalEncounters.Services;

public class CriticalEncounterRepository
(
    IDataRepository<CriticalEncounterId, CriticalEncounter> data,
    ICriticalEncounterFactory factory,
    IZoneProvider zones,
    CriticalEncounterGeometry geometry,
    IObjectTable objects,
    ILogger<CriticalEncounterRepository> logger
) : ICriticalEncounterRepository, IOnUpdate
{
    public UpdateLimit UpdateLimit =>
        new()
        {
            Mode = UpdateLimitMode.Milliseconds,
            Limit = 500
        };

    public event Action<CriticalEncounter>? CriticalEncounterAdded;

    public event Action<CriticalEncounterId>? CriticalEncounterRemoved;

    private IReadOnlyList<CriticalEncounter> snapshot = [];

    private IReadOnlyList<CriticalEncounter> snapshotWithoutForkedTower = [];

    private string lastParticipation = string.Empty;

    public IReadOnlyList<CriticalEncounter> Snapshot()
    {
        EnsureSnapshots();
        return snapshot;
    }

    public IReadOnlyList<CriticalEncounter> SnapshotWithoutForkedTower()
    {
        EnsureSnapshots();
        return snapshotWithoutForkedTower;
    }

    private void EnsureSnapshots()
    {
        if (snapshot.Count > 0 || !data.GetAll().Any())
        {
            return;
        }

        BuildSnapshots(data.GetAll().ToList());
    }

    private void BuildSnapshots(List<CriticalEncounter> tracked)
    {
        snapshot = tracked;

        ushort forkedTowerId = zones.GetZone().ForkedTowerEventId;
        snapshotWithoutForkedTower = forkedTowerId == 0
            ? tracked
            : tracked.Where(e => e.Id.Value != forkedTowerId).ToList();
    }

    public CriticalEncounter? TryGetForkedTower()
    {
        ushort forkedTowerId = zones.GetZone().ForkedTowerEventId;
        if (forkedTowerId == 0)
        {
            return null;
        }

        return data.GetAll().FirstOrDefault(e => e.Id.Value == forkedTowerId);
    }

    public bool HasCriticalEncounter(CriticalEncounterId id) => data.ContainsKey(id);

    public unsafe void Update()
    {
        PublicContentOccultCrescent* oc = PublicContentOccultCrescent.GetInstance();
        if (oc == null)
        {
            foreach(CriticalEncounterId id in data.GetKeys().ToList())
            {
                data.Remove(id);
            }

            snapshot = [];
            snapshotWithoutForkedTower = [];
            return;
        }

        LogParticipation(&oc->DynamicEventContainer);

        DynamicEvent[] events = oc->DynamicEventContainer.Events.ToArray();
        Dictionary<uint, DynamicEvent> live = [];
        Dictionary<CriticalEncounterId, CriticalEncounter> current = [];
        foreach (DynamicEvent ev in events)
        {
            live[ev.DynamicEventId] = ev;

            if (ev.State == DynamicEventState.Inactive)
            {
                continue;
            }

            CriticalEncounter created = factory.Create(ev);
            current[created.Id] = created;
        }

        RepositorySync.ApplySnapshot(data, current, CriticalEncounterAdded, CriticalEncounterRemoved);

        List<CriticalEncounter> tracked = data.GetAll().ToList();
        IZone zone = zones.GetZone();
        foreach (CriticalEncounter criticalEncounter in tracked)
        {
            if (live.TryGetValue(criticalEncounter.Id.Value, out DynamicEvent ev))
            {
                criticalEncounter.Update(ev);
            }

            if (geometry.TryGet(criticalEncounter.Id.Value, out _) is not { } area)
            {
                continue;
            }

            ActivityData? authored = zone.GetCriticalEncounterData()
                .FirstOrDefault(a => a.Id == criticalEncounter.Id.Value);
            ActivityAreaShape shape = NavigationConstants.ResolveCriticalEncounterShape(
                zone,
                criticalEncounter.Id.Value,
                area.IsSquare);
            criticalEncounter.ApplyCombatGeometry(area.Radius, shape, area.Center, authored?.CombatRadius);
        }

        BuildSnapshots(tracked);
    }

    private unsafe void LogParticipation(DynamicEventContainer* container)
    {
        EventId own = objects.LocalPlayer is { } player ? ((BattleChara*)player.Address)->EventId : default;
        List<string> parts = [];
        foreach (ref DynamicEvent ev in container->Events)
        {
            if (ev.State == DynamicEventState.Inactive)
            {
                continue;
            }

            fixed (DynamicEvent* pointer = &ev)
            {
                string match = own.EntryId == ev.DynamicEventId ? $" (own event id, {own.ContentId})" : string.Empty;
                parts.Add($"{ev.DynamicEventId} {ev.State} status {CriticalEncounter.ReadMyStatus(pointer)}{match}");
            }
        }

        string participation = $"current {container->CurrentEventId}; {string.Join(", ", parts)}";
        if (participation == lastParticipation)
        {
            return;
        }

        lastParticipation = participation;
        logger.Debug("CE participation: {Participation}", participation);
    }
}
