using BOCCHI.Common.Data.Paths;
using BOCCHI.Common.Data.Zones;
using BOCCHI.Common.Data.Zones.Graph;
using Ocelot.Extensions;
using System.Numerics;

namespace BOCCHI.Automator.Services.Paths;

public static class RouteOptions
{
    public static bool ShouldReturnFirst(Vector3 from, Vector3 goal, Vector3? camp, bool preferReturn)
    {
        float toGoal = from.Distance2D(goal);
        return preferReturn
               && camp is { } at
               && toGoal > NavigationConstants.MaxDirectWalkDistance
               && from.Distance2D(at) > NavigationConstants.CampRadius
               && at.Distance2D(goal) < toGoal;
    }

    public static List<PathStep> Plan(ZoneGraph graph, Vector3 from, Node goal, bool preferReturn)
    {
        Vector3? camp = graph.GetBaseCampReturnPositionNode()?.Position;
        bool returnFirst = ShouldReturnFirst(from, goal.Position, camp, preferReturn);
        PathStep travel = PathStep.Pathfind(
            NavigationApproach.ResolveActivityApproach(goal, returnFirst ? camp!.Value : from),
            NavigationConstants.EventArrivalRadius);
        return returnFirst ? [PathStep.Return(), travel] : [travel];
    }
}
