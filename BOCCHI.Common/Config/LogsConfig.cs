using BOCCHI.Common.Config.Fields;
using Dalamud.Interface;
using Ocelot.Config;

namespace BOCCHI.Common.Config;

[Serializable]
[ConfigGroup("logs", GroupOrder = 950, Heading = "plugin", Icon = FontAwesomeIcon.List)]
public class LogsConfig : IAutoConfig
{
    [LogsViewer]
    public bool Viewer { get; set; }
}
