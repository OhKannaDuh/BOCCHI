using BOCCHI.Common.Data.Aethernet;
using BOCCHI.Common.Data.Paths;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services.Paths;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Ocelot.Chain;
using Ocelot.Chain.Extensions;
using Ocelot.Chain.Recipes;
using Ocelot.Extensions;
using Ocelot.Ipc.MappingTheRealm;
using Ocelot.Ipc.VNavmesh;
using Ocelot.Services.Logger;
using Ocelot.Services.Pathfinding;

namespace BOCCHI.Automator.Services.Paths;

public class PathStepExecutor
(
    IChainFactory chains,
    IChainManager manager,
    ICondition conditions,
    IZoneProvider zones,
    IGameGui gui,
    IPathfinder pathfinder,
    IVNavmeshIpc vnav,
    IMappingTheRealmIpc mtr,
    ILogger<PathStepExecutor> logger
) : IPathStepExecutor
{
    public Task<ChainResult> Execute(IPathStep step)
    {
        IChain chain = step.PathStepData switch
        {
            Pathfind travel => BuildPathfindChain(travel.destination, travel.range, travel.RetryRange),

            Return _ => ReturnToBaseCamp.Append(
                chains.Create($"{PathStepSoftStop.Prefix}Return"),
                zones,
                conditions,
                gui,
                pathfinder,
                vnav),

            var _ => throw new ArgumentOutOfRangeException()
        };

        return manager.Manage(chain);
    }

    private IChain BuildPathfindChain(System.Numerics.Vector3 destination, float range, float? retryRange) =>
        MappingTheRealmRoute.Build(
            chains.Create(FormattableString.Invariant($"{PathStepSoftStop.Prefix}Pathfind({destination.X:f0}, {destination.Y:f0}, {destination.Z:f0}; range {range:f1})")),
            mtr,
            pathfinder,
            vnav,
            logger,
            zones.GetZone().TerritoryType,
            destination,
            range,
            retryRadius: retryRange);
}
