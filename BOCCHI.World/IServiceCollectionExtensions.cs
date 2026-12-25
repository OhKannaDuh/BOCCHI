using BOCCHI.Common;
using BOCCHI.Common.Services;
using BOCCHI.Common.UI;
using BOCCHI.CriticalEncounters;
using BOCCHI.CriticalEncounters.Data;
using BOCCHI.CriticalEncounters.Services;
using BOCCHI.Fates;
using BOCCHI.Fates.Data;
using BOCCHI.Fates.Services;
using Microsoft.Extensions.DependencyInjection;

namespace BOCCHI.World;

public static class IServiceCollectionExtensions
{
    public static void LoadWorldModule(this IServiceCollection services)
    {
        services.AddSingleton<EventDropIconRenderer>();

        services.AddSingleton<IDynamicRenderer, ZoneRenderer>();
        services.AddSingleton<IFateRepository, FateRepository>();
        services.AddSingleton<IFateFactory, FateFactory>();
        services.AddSingleton<IFateContext, FateContext>();
        services.AddSingleton<IFateScorer, FateScorer>();

        services.AddSingleton<ICriticalEncounterRepository, CriticalEncounterRepository>();
        services.AddSingleton<ICriticalEncounterFactory, CriticalEncounterFactory>();
        services.AddSingleton<ICriticalEncounterContext, CriticalEncounterContext>();
        services.AddSingleton<ForkedTowerTrapDrawer>();
    }
}
