using BOCCHI.Common.Data.Aethernet;
using BOCCHI.Common.Data.CriticalEncounters;
using BOCCHI.Common.Data.KnowledgeCrystals;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Ocelot.Extensions;
using System.Numerics;

namespace BOCCHI.Common.Data.Zones;

public abstract class BaseZone
(
    IObjectTable objects,
    ZoneId zoneId
) : IZone
{
    protected abstract uint BasecampPlaceNameId { get; }

    public ZoneId ZoneId
    {
        get => zoneId;
    }

    public ushort TerritoryType => (ushort)ZoneId;

    public ushort ForkedTowerEventId => GetForkedTowerEventId();

    public Vector3? ForkedTowerEntrance => GetForkedTowerEntrance();

    public bool IsOccultCrescentZone() => true;

    public bool IsInBasecamp()
    {
        if (GetCurrentSubAreaPlaceNameId() == BasecampPlaceNameId)
        {
            return true;
        }

        if (objects.LocalPlayer is not { } player)
        {
            return false;
        }

        return player.Position.Distance2D(GetAetherytePosition()) <= NavigationConstants.CampRadius;
    }

    public abstract AethernetData GetMainAetheryte();

    public abstract Vector3 GetAetherytePosition();

    public abstract Vector3 GetStartingPosition();

    public virtual List<AethernetData> GetAetherytes() => [];

    public virtual List<AethernetData> GetAethernetShards() => [];

    public virtual List<ActivityData> GetNormalFateData() => [];

    public virtual List<ActivityData> GetPotFateData() => [];

    public virtual List<ActivityData> GetCriticalEncounterData() => [];

    public virtual List<TreasureData> GetTreasureData() => [];

    public virtual Dictionary<int, List<PotChestData>> GetPotChestData() => [];

    public virtual List<PotChestData> GetRerollPotChestData() => [];

    public virtual List<CarrotData> GetCarrotData() => [];

    public virtual BuffZone? GetBuffZone() => null;

    public virtual List<Vector3> GetAuthoredKnowledgeCrystalCenters() => [];

    public virtual TreasureRoutePolicy GetTreasureRoutePolicy() => new();

    private List<Vector3>? crystalAnchors;

    private List<KnowledgeCrystalData> nearbyCrystals = [];

    private long? nearbyCrystalsAtMs;

    // Called from several handlers' scoring every frame; the object scan is reused for 200 ms.
    public List<KnowledgeCrystalData> GetNearbyKnowledgeCrystals()
    {
        long now = Environment.TickCount64;
        if (nearbyCrystalsAtMs is not { } at || now - at >= 200)
        {
            nearbyCrystals = FindNearbyKnowledgeCrystals();
            nearbyCrystalsAtMs = now;
        }

        return [.. nearbyCrystals];
    }

    private List<KnowledgeCrystalData> FindNearbyKnowledgeCrystals()
    {
        if (objects.LocalPlayer is not { } player)
        {
            return [];
        }

        // SubArea often misses camp and some CE objects share this BaseId, so require being near an aetheryte or crystal.
        Vector3 playerPos = player.Position;
        const float playerRange = KnowledgeCrystalData.NearbySearchRange;
        const float aetheryteRange = 100f;
        float playerRangeSq = playerRange * playerRange;
        float aetheryteRangeSq = aetheryteRange * aetheryteRange;
        bool inForkedTower = IsInForkedTower();
        List<Vector3> anchors = crystalAnchors ?? BuildCrystalAnchors();

        List<KnowledgeCrystalData> crystals = objects
            .Where(o => o is { ObjectKind: ObjectKind.EventObj, BaseId: KnowledgeCrystalData.BaseId })
            .Where(o => Vector3.DistanceSquared(o.Position, playerPos) <= playerRangeSq)
            .Where(o => inForkedTower
                        || anchors.Any(a => Vector3.DistanceSquared(o.Position, a) <= aetheryteRangeSq))
            .OrderBy(o => Vector3.DistanceSquared(o.Position, playerPos))
            .Select(o => new KnowledgeCrystalData
            {
                Position = o.Position
            })
            .ToList();

        List<Vector3> authoredSites = [];
        if (GetBuffZone() is { } zone)
        {
            authoredSites.Add(zone.Center);
        }

        authoredSites.AddRange(GetAuthoredKnowledgeCrystalCenters());

        foreach (Vector3 site in authoredSites)
        {
            if (Vector3.DistanceSquared(playerPos, site) > playerRangeSq)
            {
                continue;
            }

            if (crystals.Any(c => Vector3.DistanceSquared(c.Position, site) <= 25f))
            {
                continue;
            }

            crystals.Add(new KnowledgeCrystalData
            {
                Position = site
            });
        }

        return crystals
            .OrderBy(c => Vector3.DistanceSquared(c.Position, playerPos))
            .ToList();
    }

    private List<Vector3> BuildCrystalAnchors()
    {
        List<Vector3> anchors = [];
        foreach (AethernetData aetheryte in GetAetherytes())
        {
            anchors.Add(aetheryte.Position);
        }

        foreach (AethernetData shard in GetAethernetShards())
        {
            if (anchors.All(a => Vector3.DistanceSquared(a, shard.Position) > 1f))
            {
                anchors.Add(shard.Position);
            }
        }

        if (anchors.Count == 0)
        {
            anchors.Add(GetAetherytePosition());
        }

        if (GetBuffZone() is { } buffZone)
        {
            anchors.Add(buffZone.Center);
        }

        foreach (Vector3 authored in GetAuthoredKnowledgeCrystalCenters())
        {
            if (anchors.All(a => Vector3.DistanceSquared(a, authored) > 1f))
            {
                anchors.Add(authored);
            }
        }

        // Only keep it once the zone's aetherytes are loaded; an early empty list would stick for the session.
        if (GetAetherytes().Count > 0)
        {
            crystalAnchors = anchors;
        }

        return anchors;
    }

    public virtual unsafe bool IsInForkedTower()
    {
        DynamicEventContainer* dec = DynamicEventContainer.GetInstance();

        return dec != null && dec->CurrentEventId == GetForkedTowerEventId();
    }

    public virtual bool IsInForkedTowerWithTraps() => IsInForkedTower();

    private unsafe uint GetCurrentSubAreaPlaceNameId()
    {
        TerritoryInfo* info = TerritoryInfo.Instance();
        return info == null ? 0 : info->SubAreaPlaceNameId;
    }

    protected abstract ushort GetForkedTowerEventId();

    protected abstract Vector3? GetForkedTowerEntrance();
}
