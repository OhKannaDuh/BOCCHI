using BOCCHI.Common.Data.CriticalEncounters;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;
using Lumina.Data.Files;
using Lumina.Data.Parsing.Layer;
using Lumina.Excel.Sheets;
using Ocelot.Extensions;
using Ocelot.Services.Logger;
using System.Numerics;
using GameDynamicEvent = FFXIVClientStructs.FFXIV.Client.Game.InstanceContent.DynamicEvent;

namespace BOCCHI.Common.Services;

public readonly record struct CriticalEncounterArea(Vector3 Center, float Radius, bool IsSquare);

public sealed class CriticalEncounterGeometry(
    IDataManager data,
    IClientState clientState,
    ILogger<CriticalEncounterGeometry> logger)
{
    private const float MarkerSearchRadius = 40f;

    private readonly Dictionary<uint, (CriticalEncounterArea? Area, string Detail)> cache = [];

    private ushort cachedTerritory;

    public CriticalEncounterArea? TryGet(ushort dynamicEventId, out string detail)
    {
        if (cachedTerritory != (ushort)clientState.TerritoryType)
        {
            cache.Clear();
            cachedTerritory = (ushort)clientState.TerritoryType;
        }

        if (!cache.TryGetValue(dynamicEventId, out (CriticalEncounterArea? Area, string Detail) found))
        {
            if (ReadMarker(dynamicEventId) is not { } marker)
            {
                detail = "no live marker";
                return null;
            }

            found = FindNearestRange(marker);
            cache[dynamicEventId] = found;
            logger.Debug("CE {Id}: {Detail}", dynamicEventId, found.Detail);
        }

        detail = found.Detail;
        return found.Area;
    }

    private static unsafe Vector3? ReadMarker(ushort dynamicEventId)
    {
        PublicContentOccultCrescent* content = PublicContentOccultCrescent.GetInstance();
        if (content == null)
        {
            return null;
        }

        foreach (ref GameDynamicEvent evt in content->DynamicEventContainer.Events)
        {
            if (evt.DynamicEventId == dynamicEventId)
            {
                Vector3 marker = evt.MapMarker.Position;
                return marker.X != 0f || marker.Z != 0f ? marker : null;
            }
        }

        return null;
    }

    private (CriticalEncounterArea? Area, string Detail) FindNearestRange(Vector3 marker)
    {
        List<(CriticalEncounterArea Area, uint Id)> near = LoadMapRanges()
            // Eternal Watch also has a 560 y range in the same spot.
            .Where(r => r.Area.Radius is > 0f and <= CriticalEncounter.MaxRegistrationRadius
                        && r.Area.Center.Distance2D(marker) <= MarkerSearchRadius)
            .OrderBy(r => r.Area.Center.Distance2D(marker))
            .ToList();
        if (near.Count == 0)
        {
            return (null, $"no MapRange within {MarkerSearchRadius:0}y of the marker");
        }

        CriticalEncounterArea area = near[0].Area;
        return (area, $"MapRange {near[0].Id} centre {area.Center:F0} radius {area.Radius:F1}y ({(area.IsSquare ? "square" : "circle")})");
    }

    private IEnumerable<(CriticalEncounterArea Area, uint Id)> LoadMapRanges()
    {
        if (!data.GetExcelSheet<TerritoryType>().TryGetRow(clientState.TerritoryType, out TerritoryType territory))
        {
            yield break;
        }

        string bg = territory.Bg.ExtractText();
        LgbFile? lgb = data.GetFile<LgbFile>($"bg/{bg[..(bg.LastIndexOf('/') + 1)]}planmap.lgb");
        foreach (LayerCommon.InstanceObject instance in lgb?.Layers.SelectMany(l => l.InstanceObjects) ?? [])
        {
            if (instance.Object is LayerCommon.MapRangeInstanceObject range)
            {
                yield return (Build(instance, range), instance.InstanceId);
            }
        }
    }

    private static CriticalEncounterArea Build(
        LayerCommon.InstanceObject instance,
        LayerCommon.MapRangeInstanceObject range)
    {
        Vector3 center = new(instance.Transform.Translation.X, instance.Transform.Translation.Y, instance.Transform.Translation.Z);
        Vector3 scale = new(instance.Transform.Scale.X, instance.Transform.Scale.Y, instance.Transform.Scale.Z);

        bool square = range.ParentData.TriggerBoxShape == TriggerBoxShape.TriggerBoxShapeBox
                      || range.ParentData.TriggerBoxShape == TriggerBoxShape.TriggerBoxShapeBoard;

        float radius = MathF.Max(scale.X, scale.Z);
        return new CriticalEncounterArea(center, radius, square);
    }
}
