using LexBoxApi.Services.ProjectLinks;
using Quartz;

namespace LexBoxApi.Jobs;

public class ProjectLinkMailJob(ProjectLinkMailer mailer) : LexJob
{
    public static JobKey Key { get; } = new(nameof(ProjectLinkMailJob), "ProjectLinks");

    protected override async Task ExecuteJob(IJobExecutionContext context)
    {
        await mailer.MailManagers(context.CancellationToken);
    }
}
