using BOCCHI.Common.Config;
using BOCCHI.Common.Data.EventDrops;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using Genesis;
using Lumina.Excel.Sheets;
using Ocelot.Services.Translation;
using Ocelot.Windows;
using System.Numerics;

namespace BOCCHI.Common.UI;

public class EventDropIconRenderer(
    IDataManager data,
    ITextureProvider textures,
    UIConfig config,
    ITranslator<MainWindow> translator)
{
    private readonly record struct Drop(uint Icon, string Tooltip, bool Wanted);

    public float Draw(EventDropInfo drops, Vector2 pos, float size)
    {
        ImDrawListPtr drawList = ImGui.GetWindowDrawList();
        float left = pos.X;
        foreach (Drop drop in Shown(drops))
        {
            Vector2 min = pos with { X = left };
            Vector2 max = min + new Vector2(size);
            drawList.AddImage(textures.GetFromGameIcon(new GameIconLookup(drop.Icon)).GetWrapOrEmpty().Handle, min, max);
            drawList.AddRect(min, max, ImGui.GetColorU32(drop.Wanted ? Theme.Colors.Accent.Main : Theme.Colors.Muted));
            if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(min, max))
            {
                ImGui.SetTooltip(drop.Tooltip);
            }

            left = max.X + (size * 0.2f);
        }

        return left - pos.X;
    }

    private IEnumerable<Drop> Shown(EventDropInfo drops)
    {
        if (drops.Demiatma is { } demiatma && config.ShowDemiatmaDrops && TryGetItem((uint)demiatma, out Item item))
        {
            int count = Count(item.RowId);
            int needed = Math.Max(0, 3 - count);
            string label = needed > 0
                ? translator.T(".event_drops.demiatma_needed", ("count", needed))
                : translator.T(".event_drops.demiatma_not_needed", ("count", count));
            yield return new Drop(item.Icon, $"{item.Name}: {label}", needed > 0);
        }

        if (drops.Notes is { } notes && config.ShowNoteDrops && TryGetItem((uint)notes, out Item note))
        {
            yield return new Drop(note.Icon, note.Name.ToString(), true);
        }

        if (drops.SoulShard is { } shard && config.ShowSoulShardDrops && TryGetItem((uint)shard, out Item soulShard))
        {
            yield return new Drop(soulShard.Icon, soulShard.Name.ToString(), true);
        }
    }

    private bool TryGetItem(uint itemId, out Item item) => data.GetExcelSheet<Item>().TryGetRow(itemId, out item);

    private static unsafe int Count(uint itemId) => InventoryManager.Instance()->GetInventoryItemCount(itemId);
}
