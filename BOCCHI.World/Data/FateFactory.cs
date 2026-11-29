using BOCCHI.Common.Data.Fates;
using Dalamud.Game.ClientState.Fates;

namespace BOCCHI.Fates.Data;

public interface IFateFactory
{
    Fate Create(IFate context);
}

public class FateFactory : IFateFactory
{
    public Fate Create(IFate context)
    {
        FateId id = new(context.FateId);

        return new(id, context);
    }
}
