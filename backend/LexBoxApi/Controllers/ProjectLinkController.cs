using System.ComponentModel.DataAnnotations;
using LexBoxApi.Auth;
using LexBoxApi.Config;
using LexBoxApi.Services.Email;
using LexBoxApi.Services.ProjectLinks;
using LexCore.Auth;
using LexCore.Exceptions;
using LexData;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LexBoxApi.Controllers;

/// <summary>
/// Links that let people join a project. The key of a link belongs in a request or response body, never in an address.
/// </summary>
[ApiController]
[Route("/api/project-link")]
[ProjectLinksEnabled]
[ApiExplorerSettings(IgnoreApi = true)]
public class ProjectLinkController(
    ProjectLinkService projectLinks,
    LoggedInContext loggedInContext,
    LexAuthService lexAuthService) : ControllerBase
{
    public record KeyInput([Required] string Key)
    {
        public override string ToString() => nameof(KeyInput);
    }

    public record JoinResult(ProjectLinkAnswer Answer);
    public record TurnInput([property: System.Text.Json.Serialization.JsonRequired] Guid LinkId, [property: System.Text.Json.Serialization.JsonRequired] bool On);

    /// <summary>Not found when project links are switched off, like everything here.</summary>
    [HttpGet("enabled")]
    [AllowAnonymous]
    public IActionResult Enabled() => NoContent();

    [HttpPost("open")]
    [AllowAnonymous]
    public async Task<ActionResult<ProjectLinkView>> Open(KeyInput input)
    {
        var user = loggedInContext.MaybeUser;
        return await projectLinks.OpenLink(input.Key, user?.HasScope(LexboxAuthScope.LexboxApi) == true ? user.Id : null);
    }

    [HttpGet("opened")]
    public async Task<ActionResult<List<ProjectLinkView>>> Opened()
    {
        return await projectLinks.GetOpenedLinks(loggedInContext.User.Id);
    }

    [HttpPost("join")]
    public async Task<ActionResult<JoinResult>> Join(KeyInput input)
    {
        return await Joined(await projectLinks.Join(input.Key, loggedInContext.User.Id));
    }

    [HttpPost("opened/{linkId:guid}/join")]
    public async Task<ActionResult<JoinResult>> JoinOpened(Guid linkId)
    {
        return await Joined(await projectLinks.JoinOpenedLink(linkId, loggedInContext.User.Id));
    }

    [HttpGet("project/{projectId:guid}")]
    public async Task<ActionResult<ManagedProjectLink?>> Get(Guid projectId)
    {
        // Ok(null) would be a 204, which has no body to parse
        return new JsonResult(await projectLinks.GetLink(projectId, loggedInContext.User.Id));
    }

    [HttpPost("project/{projectId:guid}")]
    public async Task<ActionResult<ManagedProjectLink>> Create(Guid projectId, CreateProjectLinkInput input)
    {
        return await projectLinks.CreateLink(projectId, loggedInContext.User.Id, input);
    }

    [HttpPut("project/{projectId:guid}/on")]
    public async Task<ActionResult<ManagedProjectLink>> Turn(Guid projectId, TurnInput input)
    {
        return await projectLinks.TurnLink(projectId, loggedInContext.User.Id, input.LinkId, input.On);
    }

    [HttpGet("project/{projectId:guid}/waiting")]
    public async Task<ActionResult<List<WaitingPerson>>> GetWaiting(Guid projectId)
    {
        return await projectLinks.GetWaitingPeople(projectId, loggedInContext.User.Id);
    }

    [HttpPost("project/{projectId:guid}/{linkId:guid}/waiting/{userId:guid}/approve")]
    public async Task<ActionResult<JoinResult>> Approve(Guid projectId,
        Guid linkId,
        Guid userId,
        [FromServices] LexBoxDbContext dbContext,
        [FromServices] IEmailService emailService)
    {
        var answer = await projectLinks.Approve(projectId, loggedInContext.User.Id, linkId, userId);
        if (answer == ProjectLinkAnswer.Joined)
        {
            var user = await dbContext.Users.AsNoTracking().SingleAsync(u => u.Id == userId);
            var project = await dbContext.Projects.AsNoTracking().SingleAsync(p => p.Id == projectId);
            await emailService.SendUserAddedEmail(user, project.Name, project.Code);
        }

        return new JoinResult(answer);
    }

    [HttpPost("project/{projectId:guid}/{linkId:guid}/waiting/{userId:guid}/decline")]
    public async Task<ActionResult> Decline(Guid projectId, Guid linkId, Guid userId)
    {
        await projectLinks.Decline(projectId, loggedInContext.User.Id, linkId, userId);
        return NoContent();
    }

    private async Task<JoinResult> Joined(ProjectLinkAnswer answer)
    {
        // the login holds the list of projects
        if (answer is ProjectLinkAnswer.Joined or ProjectLinkAnswer.AlreadyMember) await lexAuthService.RefreshUser();
        return new JoinResult(answer);
    }
}

[AttributeUsage(AttributeTargets.Class)]
public class ProjectLinksEnabledAttribute : ActionFilterAttribute, IResourceFilter
{
    // runs before the request's body is read, so that a wrong body is not found either
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var config = context.HttpContext.RequestServices.GetRequiredService<IOptions<ProjectLinksConfig>>();
        if (!config.Value.Enabled)
        {
            context.Result = new NotFoundResult();
            return;
        }

        context.HttpContext.Response.Headers.CacheControl = "no-store";
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }

    public override void OnActionExecuted(ActionExecutedContext context)
    {
        IActionResult? result = context.Exception switch
        {
            NotFoundException => new NotFoundResult(),
            ValidationException e => new BadRequestObjectResult(new ProblemDetails { Title = e.Message, Status = 400 }),
            TooManyProjectLinksException => new StatusCodeResult(StatusCodes.Status429TooManyRequests),
            _ => null
        };
        if (result is null) return;
        context.Result = result;
        context.ExceptionHandled = true;
    }
}
