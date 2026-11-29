using Dalamud.Game.ClientState.Fates;
using System.Numerics;

namespace BOCCHI.Common.Data.Fates;

public readonly record struct FateId(ushort Value)
{
    public override string ToString() => Value.ToString();
}

public class Fate(FateId id, IFate context)
{
    public readonly FateId Id = id;

    public readonly string Name = context.Name.ToString();

    public readonly float Radius = context.Radius;

    public Vector3 Position { get; private set; } = context.Position;

    public FateState State { get; private set; } = context.State;

    public byte Progress { get; private set; } = context.Progress;

    public int StartTimeEpoch { get; private set; } = context.StartTimeEpoch;

    public long TimeRemainingSeconds { get; private set; } = context.TimeRemaining;

    public void Update(IFate context)
    {
        Position = context.Position;
        State = context.State;
        Progress = context.Progress;
        StartTimeEpoch = context.StartTimeEpoch;
        TimeRemainingSeconds = context.TimeRemaining;
    }
}
