using BOCCHI.Common.Config.Fields;
using Dalamud.Interface;
using Ocelot.Config;

namespace BOCCHI.Common.Config;

[Serializable]
[ConfigGroup("dependencies", GroupOrder = 940, Heading = "plugin", Icon = FontAwesomeIcon.PuzzlePiece)]
public class DependenciesConfig : IAutoConfig
{
    [PluginDependencyStatus]
    public bool Status { get; set; }
}
