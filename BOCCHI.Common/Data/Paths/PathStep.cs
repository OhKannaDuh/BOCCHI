using System.Numerics;

namespace BOCCHI.Common.Data.Paths;

public interface IPathStep
{
    PathStepType PathStepData { get; }

    string Describe();

}

public abstract record PathStepType;
public sealed record Pathfind(Vector3 destination, float range) : PathStepType
{
    public float? PartialWithin { get; init; }
}

public class PathStep : IPathStep
{

    public required PathStepType PathStepData { get; init; }

    public string Describe()
    {
        return PathStepData switch
        {
            Pathfind(var destination, var range) => $"Pathfind to {destination:f2} (range = {range:f2})",
            var _ => throw new ArgumentOutOfRangeException(nameof(PathStepData))
        };
    }

    public static PathStep Pathfind(Vector3 destination, float range = 0f) =>
        new()
        {
            PathStepData = new Pathfind(destination, range)
        };
}
