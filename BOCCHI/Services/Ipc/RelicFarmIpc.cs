using BOCCHI.Automator.Data;
using BOCCHI.Automator.Services;
using BOCCHI.Common.Data.Zones;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Lifecycle;

namespace BOCCHI.Services.Ipc;

public sealed class RelicFarmIpc
(
    IDalamudPluginInterface plugin,
    IAutomator automator,
    IAutomatorContext context,
    IZoneProvider zones,
    IMappingTheRealmIpc mtr
) : IOnStart, IOnStop
{
    public const int Version = 1;

    private ICallGateProvider<int>? apiVersion;
    private ICallGateProvider<bool>? isReady;
    private ICallGateProvider<uint[], uint[], bool>? start;
    private ICallGateProvider<object>? stop;
    private ICallGateProvider<bool>? isRunning;

    public void OnStart()
    {
        apiVersion = plugin.GetIpcProvider<int>("BOCCHI.ApiVersion");
        apiVersion.RegisterFunc(() => Version);
        isReady = plugin.GetIpcProvider<bool>("BOCCHI.RelicFarm.IsReady");
        isReady.RegisterFunc(IsReady);
        start = plugin.GetIpcProvider<uint[], uint[], bool>("BOCCHI.RelicFarm.Start");
        start.RegisterFunc(Start);
        stop = plugin.GetIpcProvider<object>("BOCCHI.RelicFarm.Stop");
        stop.RegisterAction(Stop);
        isRunning = plugin.GetIpcProvider<bool>("BOCCHI.RelicFarm.IsRunning");
        isRunning.RegisterFunc(IsRunning);
    }

    public void OnStop()
    {
        apiVersion?.UnregisterFunc();
        isReady?.UnregisterFunc();
        start?.UnregisterFunc();
        stop?.UnregisterAction();
        isRunning?.UnregisterFunc();
    }

    private bool IsReady() => zones.GetZone().IsOccultCrescentZone() && mtr.IsAvailable && !context.Enabled;

    private bool IsRunning() => context.IsIllegalMode && context.HasRelicTargets;

    private bool Start(uint[] fateIds, uint[] criticalEncounterIds)
    {
        if (!IsReady())
        {
            return false;
        }

        context.SetRelicTargets(fateIds, criticalEncounterIds, start?.GetContext()?.SourcePlugin?.Name);
        automator.Toggle();
        if (!IsRunning())
        {
            // Left set, the list would steer the player's own next Illegal Mode run.
            context.SetRunMode(AutomatorRunMode.Off);
        }

        return IsRunning();
    }

    // Only a run started here: an Illegal Mode run the player started has no relic targets.
    private void Stop()
    {
        if (IsRunning())
        {
            automator.Toggle();
        }
    }
}
