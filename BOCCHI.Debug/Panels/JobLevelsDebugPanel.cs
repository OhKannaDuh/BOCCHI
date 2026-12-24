using BOCCHI.Common.Data.SupportJobs;
using Genesis;
using Ocelot.Services.UI;

namespace BOCCHI.Debug.Panels;

public sealed class JobLevelsDebugPanel
(
    ISupportJobFactory supportJobs,
    IUIService ui
) : IDebugPanel
{
    public string Name => "Job Levels";

    public void Render()
    {
        foreach(SupportJob job in supportJobs.All())
        {
            ui.Text(job.Data.Name.ToString(), new(Theme.Colors.Accent.Heading));
            ui.LabelledValue("Level", $"{job.Level}/{job.Data.LevelMax}");
            ui.LabelledValue("Experience", job.CurrentExperience);
            ui.LabelledValue("StatusId", job.StatusId);
        }
    }
}
