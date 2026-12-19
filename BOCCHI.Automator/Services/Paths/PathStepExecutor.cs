using BOCCHI.Common.Data.Aethernet;
using BOCCHI.Common.Data.Paths;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Services.Paths;
using Dalamud.Plugin.Services;
using Ocelot.Chain;
using Ocelot.Ipc.MappingTheRealm;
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
    IMappingTheRealmIpc mtr,
    ILogger<PathStepExecutor> logger
) : IPathStepExecutor
{
    public Task<ChainResult> Execute(IPathStep step)
    {
        IChain chain = step.PathStepData switch
        {
            Pathfind travel => BuildPathfindChain(travel.destination, travel.range, travel.PartialWithin),

            Return => ReturnToBaseCamp.Append(
                chains.Create($"{PathStepSoftStop.Prefix}Return"),
                zones,
                conditions,
                gui,
                pathfinder),

            var _ => throw new ArgumentOutOfRangeException()
        };

        return manager.Manage(chain);
    }

    private IChain BuildPathfindChain(System.Numerics.Vector3 destination, float range, float? partialWithin) =>
        MappingTheRealmRoute.Build(
            chains.Create(FormattableString.Invariant($"{PathStepSoftStop.Prefix}Pathfind({destination.X:f0}, {destination.Y:f0}, {destination.Z:f0}; range {range:f1})")),
            mtr,
            logger,
            zones.GetZone().TerritoryType,
            destination,
            range,
            partialWithin: partialWithin);
}
