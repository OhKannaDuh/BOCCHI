using BOCCHI.Common.Data.CriticalEncounters;
using BOCCHI.Common.Data.Fates;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.InstanceContent;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Ocelot.Services.Commands;
using Ocelot.Services.Translation;

namespace BOCCHI.Commands;

public class CmdCommand
(
    ICriticalEncounterRepository criticalEncounters,
    IFateRepository fates,
    IZoneProvider zones,
    IClientState client,
    IChatGui chat,
    ITranslator<CmdCommand> translator
) : OcelotCommand(translator)
{
    private readonly ITranslator<CmdCommand> translator = translator;

    public override string Command => "cmd";

    public override List<string> Aliases => [];

    public override unsafe void Execute(CommandContext context)
    {
        if (context.Args.Length == 0)
        {
            chat.PrintError(translator.T(".usage"));
            return;
        }

        AgentMap* map = AgentMap.Instance();
        if (map == null)
        {
            chat.PrintError(translator.T(".map_unavailable"));
            return;
        }

        switch (context.Args[0].ToLowerInvariant())
        {
            case "flag-active-ce":
                FlagActiveCe(map);
                break;
            case "flag-active-fate":
                FlagActiveFate(map, ignorePots: false);
                break;
            case "flag-active-non-pot-fate":
                FlagActiveFate(map, ignorePots: true);
                break;
            default:
                chat.PrintError(translator.T(".unknown_argument"));
                break;
        }
    }

    private unsafe void FlagActiveCe(AgentMap* map)
    {
        foreach (CriticalEncounter encounter in criticalEncounters.SnapshotWithoutForkedTower())
        {
            if (encounter.State != DynamicEventState.Register || float.IsNaN(encounter.Position.X))
            {
                continue;
            }

            map->FlagMarkerCount = 0;
            map->SetFlagMapMarker(client.TerritoryType, client.MapId, encounter.Position);
            chat.Print(translator.T(".flagged_ce", ("name", encounter.Name)));
            return;
        }

        chat.Print(translator.T(".no_ce"));
    }

    private unsafe void FlagActiveFate(AgentMap* map, bool ignorePots)
    {
        IZone zone = zones.GetZone();
        foreach (Fate fate in fates.Snapshot())
        {
            if (ignorePots && zone.IsPotFate(fate.Id.Value))
            {
                continue;
            }

            map->FlagMarkerCount = 0;
            map->SetFlagMapMarker(client.TerritoryType, client.MapId, fate.Position);
            chat.Print(translator.T(".flagged_fate", ("name", fate.Name)));
            return;
        }

        chat.Print(translator.T(ignorePots ? ".no_non_pot_fate" : ".no_fate"));
    }
}
