using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using System.Numerics;

namespace BOCCHI.Common.Data.Zones;

// Idea from WahTools (NpcSpot).
public static class StandingSpot
{
    public const float ApproachRange = 15f;
    public const float LookRange = 40f;
    // MappingTheRealm's floor can be up to 0.9 above the ground the player ends up on.
    public const float Reach = 1f;
    public const float FloorSearch = 0.5f;
    public const float Farthest = 4.5f;
    public const float Nearest = 1.5f;
    public const float Room = 1.5f;
    public const float CutOff = 1f;
    public const float LongestWalk = 60f;
    private const float MaxStep = 2f;
    private const float EyeHeight = 1.5f;
    private const int Looks = 40;

    public static float? Length(Vector3[] path, Vector3 here, Vector3 spot) =>
        path.Length > 0 && Vector3.Distance(path[^1], spot) <= Reach ? path.Prepend(here).Zip(path, Vector3.Distance).Sum() : null;

    public static Vector3[] Around(Vector3 npc, Vector3 player, IReadOnlyCollection<Vector3> others, Func<Vector3, Vector3?> floor,
        Func<Vector3, bool> sees, float farthest = Farthest, Random? random = null)
    {
        random ??= Random.Shared;
        float side = MathF.Atan2(player.X - npc.X, player.Z - npc.Z);
        List<Vector3> spots = [];
        for (int look = 0; look < Looks; look++)
        {
            float spread = MathF.PI * MathF.Min(1f, 0.4f + ((float)look / Looks));
            (float sin, float cos) = MathF.SinCos(side + (spread * ((random.NextSingle() * 2f) - 1f)));
            float away = Nearest + (random.NextSingle() * (farthest - Nearest));
            if (floor(npc + new Vector3(sin * away, MaxStep, cos * away)) is { } spot && MathF.Abs(spot.Y - npc.Y) <= MaxStep
                && Vector3.Distance(spot, npc) >= Nearest && Vector3.Distance(spot, npc) <= farthest && sees(spot))
            {
                spots.Add(spot);
            }
        }

        return [.. spots.OrderByDescending(spot => others.Select(other => Vector3.Distance(other, spot)).Append(Room).Min())];
    }

    public static Vector3[] Others(IEnumerable<IGameObject> objects, Vector3 player) =>
        [.. objects.Where(thing => thing is IPlayerCharacter || thing.ObjectKind == ObjectKind.EventNpc).Select(thing => thing.Position).Where(at => at != player)];

    public static bool Sees(Vector3 from, Vector3 to)
    {
        Vector3 line = to - from;
        return !BGCollisionModule.RaycastMaterialFilter(from + (Vector3.UnitY * EyeHeight), Vector3.Normalize(line), out _, line.Length());
    }
}
