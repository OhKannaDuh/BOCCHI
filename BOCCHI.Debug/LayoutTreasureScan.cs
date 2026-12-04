using BOCCHI.Common.Data.Zones;
using BOCCHI.Treasure.Services;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine;
using FFXIVClientStructs.FFXIV.Client.LayoutEngine.Layer;
using FFXIVClientStructs.Interop;
using FFXIVClientStructs.STD;
using System.Numerics;
using TreasureSheet = Lumina.Excel.Sheets.Treasure;

namespace BOCCHI.Debug;

public static class LayoutTreasureScan
{
    public readonly record struct Spot(uint DataId, Vector3 Position, uint SgbId);

    public static unsafe List<Spot> CollectBronzeSilver(IZone zone, IDataManager data)
    {
        List<Spot> spots = [];
        LayoutManager* layout = LayoutWorld.Instance()->ActiveLayout;
        if (layout == null)
        {
            return spots;
        }

        if (!layout->InstancesByType.TryGetValue(
                InstanceType.Treasure,
                out Pointer<StdMap<ulong, Pointer<ILayoutInstance>>> mapPtr,
                false))
        {
            return spots;
        }

        List<TreasureData> authored = zone.GetTreasureData();
        var sheet = data.GetExcelSheet<TreasureSheet>();

        foreach (ILayoutInstance* instance in mapPtr.Value->Values)
        {
            Transform* transform = instance->GetTransformImpl();
            Vector3 position = transform->Translation;
            if (position.Y <= -10f && authored.Count == 0)
            {
                continue;
            }

            uint treasureRowId = ((TreasureLayoutInstance*)instance)->BaseId;
            if (!sheet.TryGetRow(treasureRowId, out TreasureSheet row))
            {
                continue;
            }

            uint sgbId = row.SGB.RowId;
            if (!TreasureCoffer.IsBronzeOrSilverSgb(sgbId))
            {
                continue;
            }

            if (authored.Count > 0 && !authored.Exists(d => d.Id == treasureRowId))
            {
                continue;
            }

            spots.Add(new Spot(treasureRowId, position, sgbId));
        }

        spots.Sort((a, b) => a.DataId.CompareTo(b.DataId));
        return spots;
    }
}
