using BOCCHI.Common.Services.Logging;
using Ocelot.Services.Commands;
using Ocelot.Services.Translation;

namespace BOCCHI.Commands;

public class ReportCommand
(
    IBocchiReport report,
    ITranslator<ReportCommand> translator
) : OcelotCommand(translator)
{
    public override string Command => "report";

    public override void Execute(CommandContext context) => report.Save();
}
