using BOCCHI.Common.Data.Aethernet;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Treasure.Hunt;
using BOCCHI.Treasure.Services;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Genesis;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Services.UI;
using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BOCCHI.Debug.Panels;

public sealed class TreasureHuntPrecomputePanel
(
    IZoneProvider zones,
    IDataManager data,
    IDalamudPluginInterface plugin,
    IMappingTheRealmIpc mtr,
    IPluginLog log,
    IBrandingService branding,
    IUIService ui
) : IDebugPanel
{
    private readonly List<TreasureSpot> treasures = [];

    private readonly Stopwatch stopwatch = new();

    private CancellationTokenSource? runCts;

    private bool running;

    private bool finished;

    private string? lastError;

    private string? lastOutputPath;

    private uint progress;

    private uint maxProgress;

    private bool includeFullPaths;

    private int failedPaths;

    public string Name => "Treasure Hunt Bake";

    public void Render()
    {
        IZone zone = zones.GetZone();
        if (!zone.IsOccultCrescentZone())
        {
            ui.Text("Enter South Horn or North Horn first.");
            return;
        }

        if (!mtr.IsMeshReady())
        {
            ui.Text("MappingTheRealm not ready.", branding.DalamudRed);
        }

        if (ImGui.Button("Refresh layout treasures"))
        {
            RefreshTreasures(zone);
        }

        ImGui.SameLine();
        ui.LabelledValue("Spots", treasures.Count);
        ui.LabelledValue("Bronze", treasures.Count(t => t.SgbId == TreasureCoffer.BronzeSgbId));
        ui.LabelledValue("Silver", treasures.Count(t => t.SgbId == TreasureCoffer.SilverSgbId));
        ui.LabelledValue("Aethernets", zone.GetAetherytes().Count);

        if (lastError != null)
        {
            ui.Text(lastError, branding.DalamudRed);
        }

        if (running)
        {
            float pct = maxProgress == 0 ? 0f : progress / (float)maxProgress * 100f;
            ui.LabelledValue("Progress", $"{pct:0.00}%  ({progress}/{maxProgress})");
            ui.LabelledValue("Elapsed", stopwatch.Elapsed.ToString(@"mm\:ss"));
            if (ImGui.Button("Cancel"))
            {
                runCts?.Cancel();
            }

            return;
        }

        if (finished && lastOutputPath != null)
        {
            ui.Text($"Wrote {lastOutputPath}", new(Theme.Colors.Accent.Heading));
            ui.LabelledValue("Elapsed", stopwatch.Elapsed.ToString(@"mm\:ss"));
        }

        ui.Text("Bakes node↔node and node↔aethernet walk distances via MappingTheRealm.", branding.DalamudGrey);
        ui.Text("Stay in the zone with navmesh loaded. Can take a long time (~5k pathfinds).", branding.DalamudGrey);

        ImGui.Checkbox("Include full walk paths (huge, unused by routing)", ref includeFullPaths);

        if (ImGui.Button("Run bake"))
        {
            if (!mtr.IsMeshReady())
            {
                lastError = "MappingTheRealm not ready; wait for the navmesh to load.";
                return;
            }

            RefreshTreasures(zone);
            if (treasures.Count == 0)
            {
                lastError = "No layout treasures found. Are you in the zone?";
                return;
            }

            _ = RunBakeAsync(zone);
        }
    }

    private async Task RunBakeAsync(IZone zone)
    {
        running = true;
        finished = false;
        lastError = null;
        lastOutputPath = null;
        progress = 0;
        failedPaths = 0;
        runCts = new CancellationTokenSource();
        CancellationToken ct = runCts.Token;
        stopwatch.Restart();

        try
        {
            List<AethernetData> aethernets = zone.GetAetherytes();
            List<(HuntAethernet Hunt, Vector3 Destination)> shards = [];
            foreach(AethernetData aetheryte in aethernets)
            {
                if (!Enum.IsDefined(typeof(HuntAethernet), aetheryte.Id))
                {
                    continue;
                }

                shards.Add(((HuntAethernet)aetheryte.Id, aetheryte.GetInteractPosition()));
            }

            if (shards.Count == 0)
            {
                throw new InvalidOperationException("No HuntAethernet mappings for this zone's PlaceName IDs.");
            }

            int t = treasures.Count;
            int a = shards.Count;
            maxProgress = (uint)(t * (t - 1 + 2 * a));

            HuntNodeBakeSchema schema = new();
            foreach((HuntAethernet hunt, Vector3 _) in shards)
            {
                schema.AethernetToNodeDistances[hunt] = [];
            }

            foreach(TreasureSpot treasure in treasures)
            {
                ct.ThrowIfCancellationRequested();
                schema.NodeToNodeDistances[treasure.Id] = [];
                schema.NodeToAethernetDistances[treasure.Id] = [];

                foreach(TreasureSpot other in treasures)
                {
                    if (other.Id == treasure.Id)
                    {
                        continue;
                    }

                    ct.ThrowIfCancellationRequested();
                    Vector3[] path = await mtr.CalculatePath(treasure.Position, other.Position, ct);
                    if (IsFound(path))
                    {
                        schema.NodeToNodeDistances[treasure.Id].Add(new(other.Id, PathLength(path), ToHuntPath(path)));
                    }

                    progress++;
                }

                foreach((HuntAethernet hunt, Vector3 destination) in shards)
                {
                    ct.ThrowIfCancellationRequested();

                    Vector3[] fromShard = await mtr.CalculatePath(destination, treasure.Position, ct);
                    if (IsFound(fromShard))
                    {
                        schema.AethernetToNodeDistances[hunt].Add(new(treasure.Id, PathLength(fromShard), ToHuntPath(fromShard)));
                    }

                    progress++;

                    Vector3[] toShard = await mtr.CalculatePath(treasure.Position, destination, ct);
                    if (IsFound(toShard))
                    {
                        schema.NodeToAethernetDistances[treasure.Id].Add(new(hunt, PathLength(toShard), ToHuntPath(toShard)));
                    }

                    progress++;
                }
            }

            if (failedPaths > 0)
            {
                log.Warning("[TreasureHuntBake] {Failed} path(s) not found; left out instead of written as distance 0", failedPaths);
            }

            if (zones.GetZone().ZoneId != zone.ZoneId)
            {
                throw new InvalidOperationException("Left the zone during the bake; nothing written.");
            }

            string json = JsonSerializer.Serialize(
                schema,
                new JsonSerializerOptions
                {
                    WriteIndented = false,
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                });
            List<string> written = WriteOutputs(zone.ZoneId, json);
            lastOutputPath = string.Join(" | ", written);
            finished = true;
            log.Information("[TreasureHuntBake] Wrote {Paths}", lastOutputPath);
        }
        catch (OperationCanceledException)
        {
            lastError = "Cancelled.";
            log.Warning("[TreasureHuntBake] Cancelled");
        }
        catch (Exception ex)
        {
            lastError = ex.Message;
            log.Error(ex, "[TreasureHuntBake] Failed");
        }
        finally
        {
            stopwatch.Stop();
            running = false;
            runCts?.Dispose();
            runCts = null;
        }
    }

    // A failed query returns an empty path; written as distance 0 the planner would treat it as free.
    private bool IsFound(Vector3[] path)
    {
        if (path.Length >= 2)
        {
            return true;
        }

        failedPaths++;
        return false;
    }

    private void RefreshTreasures(IZone zone)
    {
        treasures.Clear();
        foreach (LayoutTreasureScan.Spot spot in LayoutTreasureScan.CollectBronzeSilver(zone, data))
        {
            treasures.Add(new TreasureSpot(spot.DataId, spot.Position, spot.SgbId));
        }
    }

    private List<string> WriteOutputs(ZoneId zoneId, string json)
    {
        List<string> written = TreasureDataPaths.WriteZoneDataFile(
            plugin.AssemblyLocation.DirectoryName,
            zoneId.TreasureDataFolder(),
            "precomputed_treasure_hunt_data.json",
            json);

        HuntRoutePlanner.InvalidateCaches();
        return written;
    }

    private static float PathLength(Vector3[] path)
    {
        float length = 0f;
        for(int i = 1; i < path.Length; i++)
        {
            length += Vector3.Distance(path[i - 1], path[i]);
        }

        return length;
    }

    private List<HuntPosition>? ToHuntPath(Vector3[] path) =>
        includeFullPaths
            ? path.Select(p => new HuntPosition { X = p.X, Y = p.Y, Z = p.Z }).ToList()
            : null;

    private readonly record struct TreasureSpot(uint Id, Vector3 Position, uint SgbId);
}
