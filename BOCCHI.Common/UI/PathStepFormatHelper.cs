using BOCCHI.Common.Data.Paths;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using Ocelot.Services.Translation;
using Ocelot.Windows;

namespace BOCCHI.Common.UI;

public static class PathStepFormatHelper
{
    public static string Describe(IPathStep step, ITranslator<MainWindow> translator, IDataManager data)
    {
        return step.PathStepData switch
        {
            Pathfind => translator.T(".status.path_step_walk"),
            Return => translator.T(".status.path_step_return"),
            _ => step.Describe()
        };
    }
}
