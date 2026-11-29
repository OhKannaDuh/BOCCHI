using BOCCHI.Services.Logging;
using Ocelot.Services.Commands;
using Ocelot.Services.Translation;

namespace BOCCHI.Commands;

public class LogsCommand
(
    ILogsWindow logWindow,
    ITranslator<LogsCommand> translator
) : OcelotCommand(translator)
{
    public override string Command => "logs";

    public override List<string> Aliases => ["log"];

    public override void Execute(CommandContext context)
    {
        logWindow.Toggle();
    }
}
